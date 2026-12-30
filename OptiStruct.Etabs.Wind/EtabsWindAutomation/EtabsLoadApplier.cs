using System.Globalization;
using System.Text;
using ETABSv1;

namespace EtabsWindAutomation;

public sealed class EtabsLoadApplier
{
    private readonly cSapModel _sapModel;
    private readonly StringBuilder _log;

    public EtabsLoadApplier(cSapModel sapModel, StringBuilder log)
    {
        _sapModel = sapModel;
        _log = log;
    }

    internal static bool CanTarget(cSapModel model, string file) =>
        Path.IsPathFullyQualified(file) && file == model.GetModelFilename(true) &&
        !model.GetModelIsLocked() && model.GetPresentUnits() == eUnits.kN_m_C;

    private void CheckTarget(string file)
    {
        if (!CanTarget(_sapModel, file))
            throw new InvalidOperationException("Use the same saved, unlocked model in kN_m_C units.");
    }

    internal void ReserveNames(IEnumerable<string> requested)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int n = 0;
        string[] names = [];
        void Check(int status)
        {
            if (status != 0 || n < 0 || n > 0 && (names?.Length != n || names.Any(string.IsNullOrWhiteSpace)))
                throw new InvalidOperationException("Could not check ETABS pattern, case and combination names.");
            if (n > 0) used.UnionWith(names!);
        }
        Check(_sapModel.LoadPatterns.GetNameList(ref n, ref names));
        Check(_sapModel.LoadCases.GetNameList(ref n, ref names));
        Check(_sapModel.RespCombo.GetNameList(ref n, ref names));
        foreach (string name in requested)
            if (string.IsNullOrWhiteSpace(name) || !used.Add(name))
                throw new InvalidOperationException($"Name '{name}' is unavailable. Use fresh names.");
    }

    private void CreateWindCase(string name)
    {
        EtabsApi.Check(_sapModel.LoadPatterns.Add(name, eLoadPatternType.Wind, 0, true), $"Add wind pattern {name}");
        int count = 0;
        string[] types = [], names = [];
        double[] factors = [];
        double weight = double.NaN;
        eLoadPatternType kind = default;
        if (_sapModel.LoadPatterns.GetLoadType(name, ref kind) != 0 || kind != eLoadPatternType.Wind ||
            _sapModel.LoadPatterns.GetSelfWTMultiplier(name, ref weight) != 0 || weight != 0 ||
            _sapModel.LoadCases.StaticLinear.GetLoads(name, ref count, ref types, ref names, ref factors) != 0 ||
            count != 1 || types[0] != "Load" || names[0] != name || factors[0] != 1)
            throw new InvalidOperationException($"Cannot verify the pattern and linear case for {name}.");
        _log.AppendLine($"Created {name} with zero self weight and case factor 1.");
    }

    internal void ApplyStudio(
        string file,
        double windBase,
        WindReturnPeriodResult.Pattern[] patterns,
        LoadCombinationRule[] combinations,
        WindLoadApplicationMode mode = WindLoadApplicationMode.EqualJointLoads)
    {
        CheckTarget(file);
        ReserveNames(patterns.Select(p => p.Name).Concat(combinations.Select(c => c.Name)));

        if (mode == WindLoadApplicationMode.DiaphragmUserLoads)
        {
            ApplyStudioDiaphragmUserLoads(file, windBase, patterns, combinations);
            return;
        }

        ApplyStudioEqualJointLoads(file, windBase, patterns, combinations);
    }

    private void ApplyStudioEqualJointLoads(
        string file,
        double windBase,
        WindReturnPeriodResult.Pattern[] patterns,
        LoadCombinationRule[] combinations)
    {
        var joints = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        var assigned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pattern in patterns)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in pattern.Source.Stories)
            {
                if (!seen.Add(row.StoryName) || !double.IsFinite(pattern.Force(row)))
                    throw new InvalidOperationException($"Check the force and storey name for {row.StoryName}.");
                if (pattern.Force(row) == 0 || joints.ContainsKey(row.StoryName)) continue;
                int count = 0;
                string[] ids = [];
                double elevation = 0;
                if (_sapModel.Story.GetElevation(row.StoryName, ref elevation) != 0 ||
                    !double.IsFinite(elevation) || Math.Abs(elevation - windBase - row.ElevationAboveBaseM) > .001 ||
                    _sapModel.PointObj.GetNameListOnStory(row.StoryName, ref count, ref ids) != 0 ||
                    count <= 0 || ids?.Length != count || ids.Any(id => string.IsNullOrWhiteSpace(id) || !assigned.Add(id)))
                    throw new InvalidOperationException($"Check the level and receiving joints on {row.StoryName}. Read ETABS again.");
                joints.Add(row.StoryName, ids);
            }
        }
        if (joints.Count == 0) throw new InvalidOperationException("No active wind loads.");
        try
        {
            foreach (var pattern in patterns)
            {
                CheckTarget(file);
                CreateWindCase(pattern.Name);
                foreach (var row in pattern.Source.Stories)
                {
                    if (pattern.Force(row) == 0) continue;
                    CheckTarget(file);
                    var ids = joints[row.StoryName];
                    double force = pattern.Force(row) / ids.Length;
                    foreach (string id in ids)
                        SetAndVerifyPointWindForce(id, pattern.Name, pattern.GlobalX ? force : 0.0, pattern.GlobalX ? 0.0 : force, row.StoryName);
                    _log.AppendLine($"Verified {ids.Length} joint force(s) for {pattern.Name} on {row.StoryName} (total {pattern.Force(row):F2} kN).");
                }
            }
            CheckTarget(file);
            CreateConfiguredCombinations(new WindSettings { CombinationRules = combinations }, requireNew: true);
            CheckTarget(file);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Check partial wind writes before retrying. {ex.Message}", ex);
        }
    }

    private void ApplyStudioDiaphragmUserLoads(
        string file,
        double windBase,
        WindReturnPeriodResult.Pattern[] patterns,
        LoadCombinationRule[] combinations)
    {
        // Validate levels and find each storey diaphragm
        var storyDiaphragms = new Dictionary<string, (string Diaphragm, double Cx, double Cy)>(StringComparer.OrdinalIgnoreCase);
        var activeStories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pattern in patterns)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in pattern.Source.Stories)
            {
                if (!seen.Add(row.StoryName) || !double.IsFinite(pattern.Force(row)))
                    throw new InvalidOperationException($"Check the force and storey name for {row.StoryName}.");
                if (pattern.Force(row) == 0) continue;
                activeStories.Add(row.StoryName);
                if (storyDiaphragms.ContainsKey(row.StoryName)) continue;

                double elevation = 0;
                if (_sapModel.Story.GetElevation(row.StoryName, ref elevation) != 0 ||
                    !double.IsFinite(elevation) || Math.Abs(elevation - windBase - row.ElevationAboveBaseM) > .001)
                    throw new InvalidOperationException($"Story elevation mismatch on {row.StoryName}. Read ETABS again.");

                storyDiaphragms[row.StoryName] = ResolveStoryDiaphragm(row.StoryName, row.DiaphragmName);
            }
        }
        if (activeStories.Count == 0) throw new InvalidOperationException("No active wind loads.");
        var missing = storyDiaphragms.Where(kv => string.IsNullOrWhiteSpace(kv.Value.Diaphragm)).Select(kv => kv.Key).ToArray();
        if (missing.Length > 0)
            throw new InvalidOperationException($"No diaphragm on {string.Join(", ", missing.Take(6))}. Nothing was written. Assign a diaphragm in ETABS or choose equal joint loads.");

        try
        {
            foreach (var pattern in patterns)
            {
                CheckTarget(file);
                CreateWindCase(pattern.Name);
            }

            CheckTarget(file);
            if (!TryWriteAndVerifyUserWindTable(UserRows(patterns, storyDiaphragms)))
                throw new InvalidOperationException("ETABS did not accept the diaphragm User Loads. The new patterns are empty. Delete them, or use equal joint loads with a new prefix.");

            CheckTarget(file);
            CreateConfiguredCombinations(new WindSettings { CombinationRules = combinations }, requireNew: true);
            CheckTarget(file);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Check partial wind writes before retrying. {ex.Message}", ex);
        }
    }

    private (string Diaphragm, double Cx, double Cy) ResolveStoryDiaphragm(string storyName, string? preferredDiaphragm)
    {
        int ptCount = 0;
        string[] ptNames = [];
        if (_sapModel.PointObj.GetNameListOnStory(storyName, ref ptCount, ref ptNames) != 0 || ptCount <= 0 || ptNames?.Length != ptCount)
            throw new InvalidOperationException($"Cannot read joints on {storyName}.");

        var coords = new List<(string Id, double X, double Y, string Diaph)>(ptCount);
        var diaphCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (string id in ptNames)
        {
            double x = 0, y = 0, z = 0;
            if (_sapModel.PointObj.GetCoordCartesian(id, ref x, ref y, ref z, "Global") != 0 || !double.IsFinite(x) || !double.IsFinite(y))
                continue;
            eDiaphragmOption opt = default;
            string dName = "";
            if (_sapModel.PointObj.GetDiaphragm(id, ref opt, ref dName) == 0 &&
                !string.IsNullOrWhiteSpace(dName) && !dName.Equals("None", StringComparison.OrdinalIgnoreCase))
            {
                diaphCounts[dName] = diaphCounts.GetValueOrDefault(dName) + 1;
            }
            else
            {
                dName = "";
            }
            coords.Add((id, x, y, dName));
        }

        // Also check area diaphragm assignments if points inherit diaphragm from slabs
        if (diaphCounts.Count == 0 && string.IsNullOrWhiteSpace(preferredDiaphragm))
        {
            int aCount = 0;
            string[] aNames = [];
            if (_sapModel.AreaObj.GetNameListOnStory(storyName, ref aCount, ref aNames) == 0 && aNames != null)
            {
                foreach (string aid in aNames)
                {
                    string ad = "";
                    if (_sapModel.AreaObj.GetDiaphragm(aid, ref ad) == 0 &&
                        !string.IsNullOrWhiteSpace(ad) && !ad.Equals("None", StringComparison.OrdinalIgnoreCase))
                        diaphCounts[ad] = diaphCounts.GetValueOrDefault(ad) + 1;
                }
            }
        }

        string resolvedDiaph = !string.IsNullOrWhiteSpace(preferredDiaphragm)
            ? preferredDiaphragm.Trim()
            : diaphCounts.OrderByDescending(kv => kv.Value).Select(kv => kv.Key).FirstOrDefault() ?? "";

        if (coords.Count == 0)
            throw new InvalidOperationException($"Cannot read joint coordinates on {storyName}.");

        double cx = 0.5 * (coords.Min(c => c.X) + coords.Max(c => c.X));
        double cy = 0.5 * (coords.Min(c => c.Y) + coords.Max(c => c.Y));

        return (resolvedDiaph, cx, cy);
    }

    private sealed record UserWindRow(string Pattern, string Story, string Diaphragm, double X, double Y, double Fx, double Fy, double Mz);

    private static UserWindRow[] UserRows(WindReturnPeriodResult.Pattern[] patterns, Dictionary<string, (string Diaphragm, double Cx, double Cy)> storyDiaphragms)
    {
        var rows = new List<UserWindRow>();
        foreach (var pattern in patterns)
            foreach (var st in pattern.Source.Stories)
            {
                double totalForce = pattern.Force(st);
                if (Math.Abs(totalForce) <= 1e-9) continue;
                void Add(string diaphragm, double x, double y, double force) =>
                    rows.Add(new(pattern.Name, st.StoryName, diaphragm, x, y, pattern.GlobalX ? force : 0, pattern.GlobalX ? 0 : force, 0));
                if (st.DiaphragmShares is { Count: >= 2 })
                {
                    foreach (var sh in st.DiaphragmShares)
                    {
                        double share = pattern.Across ? sh.AcrossShare : sh.AlongShare;
                        if (Math.Abs(share) > 1e-9) Add(sh.DiaphragmName, sh.CentroidXM, sh.CentroidYM, totalForce * share);
                    }
                }
                else
                {
                    var info = storyDiaphragms[st.StoryName];
                    Add(info.Diaphragm, info.Cx, info.Cy, totalForce);
                }
            }
        return [.. rows];
    }

    /// <summary>Writes storey forces with their torsion as User Loads at the middle of each floor's plan. One diaphragm on each loaded storey.</summary>
    internal void ApplyStoreyLoads(string file, double groundLevel, (string Name, (string Storey, double Level, double Fx, double Fy, double Mz)[] Loads)[] patterns)
    {
        CheckTarget(file);
        if (patterns.Length == 0 || patterns.Any(p => p.Loads.Length == 0 || p.Loads.Any(l => !double.IsFinite(l.Fx + l.Fy + l.Mz))))
            throw new InvalidOperationException("No active wind loads.");
        ReserveNames(patterns.Select(p => p.Name));
        var floors = new Dictionary<string, (string Diaphragm, double Cx, double Cy)>(StringComparer.OrdinalIgnoreCase);
        foreach (var load in patterns[0].Loads)
        {
            double elevation = 0;
            if (_sapModel.Story.GetElevation(load.Storey, ref elevation) != 0 || !double.IsFinite(elevation) || Math.Abs(elevation - groundLevel - load.Level) > .001)
                throw new InvalidOperationException($"Story elevation mismatch on {load.Storey}. Read ETABS again.");
            if (DiaphragmsOn(load.Storey) is var names && names.Length != 1)
                throw new InvalidOperationException($"{load.Storey} has {names.Length} diaphragms. Nothing was written. This load needs one diaphragm on each storey.");
            floors.Add(load.Storey, ResolveStoryDiaphragm(load.Storey, null));
        }
        try
        {
            foreach (var pattern in patterns) { CheckTarget(file); CreateWindCase(pattern.Name); }
            CheckTarget(file);
            if (!TryWriteAndVerifyUserWindTable([.. patterns.SelectMany(p => p.Loads.Where(l => l.Fx != 0 || l.Fy != 0 || l.Mz != 0)
                    .Select(l => new UserWindRow(p.Name, l.Storey, floors[l.Storey].Diaphragm, floors[l.Storey].Cx, floors[l.Storey].Cy, l.Fx, l.Fy, l.Mz)))]))
                throw new InvalidOperationException("ETABS did not accept the diaphragm User Loads. The new patterns are empty. Delete them before trying again.");
        }
        catch (Exception ex) { throw new InvalidOperationException($"Check partial wind writes before retrying. {ex.Message}", ex); }
    }

    /// <summary>Flat floor objects of a storey without openings: name and corners, metres.</summary>
    internal static (string Name, (double X, double Y)[] Corners)[] FloorsOn(cSapModel m, string storey)
    {
        int n = 0; string[] ids = []; double level = 0; if (m.Story.GetElevation(storey, ref level) != 0 || m.AreaObj.GetNameListOnStory(storey, ref n, ref ids) != 0) throw new InvalidOperationException($"Cannot read the floors on {storey}.");
        var floors = new List<(string, (double, double)[])>();
        foreach (string id in ids ?? [])
        {
            eAreaDesignOrientation kind = default; bool hole = false; int k = 0; string[] joints = [];
            if (m.AreaObj.GetDesignOrientation(id, ref kind) != 0 || m.AreaObj.GetOpening(id, ref hole) != 0 || m.AreaObj.GetPoints(id, ref k, ref joints) != 0) throw new InvalidOperationException($"Cannot read area {id} on {storey}.");
            if (kind != eAreaDesignOrientation.Floor || hole) continue; var corners = new List<(double, double)>();
            foreach (string j in joints)
            {
                double x = 0, y = 0, z = 0; if (m.PointObj.GetCoordCartesian(j, ref x, ref y, ref z, "Global") != 0) throw new InvalidOperationException($"Cannot read joint {j}.");
                if (Math.Abs(z - level) > .05) throw new InvalidOperationException($"Area {id} on {storey} is not flat. Nothing was written."); corners.Add((x, y));
            }
            floors.Add((id, [.. corners]));
        }
        return [.. floors];
    }

    /// <summary>Writes roof pressures as uniform loads along global Z, one value for each floor object, and reads them back. Positive is upwards.</summary>
    internal void ApplyRoofLoads(string file, (string Name, (string Area, double Up)[] Loads)[] patterns)
    {
        CheckTarget(file); if (patterns.Length == 0 || patterns.Any(p => p.Loads.Length == 0 || p.Loads.Any(l => !double.IsFinite(l.Up)))) throw new InvalidOperationException("No roof loads."); ReserveNames(patterns.Select(p => p.Name));
        try
        {
            foreach (var p in patterns)
            {
                CheckTarget(file); CreateWindCase(p.Name);
                foreach (var (area, up) in p.Loads)
                {
                    EtabsApi.Check(_sapModel.AreaObj.SetLoadUniform(area, p.Name, up, 6, true, "Global", eItemType.Objects), $"Roof load on {area}");
                    int n = 0; string[] names = [], pats = [], systems = []; int[] dirs = []; double[] values = []; EtabsApi.Check(_sapModel.AreaObj.GetLoadUniform(area, ref n, ref names, ref pats, ref systems, ref dirs, ref values, eItemType.Objects), $"Read roof load on {area}");
                    if (Enumerable.Range(0, n).Count(i => pats[i] == p.Name && dirs[i] == 6 && Math.Abs(values[i] - up) < 1e-6) != 1) throw new InvalidOperationException($"The roof load on {area} was not read back.");
                }
            }
        }
        catch (Exception ex) { throw new InvalidOperationException($"Check partial wind writes before retrying. {ex.Message}", ex); }
    }

    private string[] DiaphragmsOn(string storey)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase); int n = 0; string[] ids = [];
        void Add(int status, string name) { if (status == 0 && !string.IsNullOrWhiteSpace(name) && !name.Equals("None", StringComparison.OrdinalIgnoreCase)) names.Add(name); }
        if (_sapModel.PointObj.GetNameListOnStory(storey, ref n, ref ids) != 0) throw new InvalidOperationException($"Cannot read joints on {storey}.");
        foreach (string id in ids ?? []) { eDiaphragmOption option = default; string d = ""; Add(_sapModel.PointObj.GetDiaphragm(id, ref option, ref d), d); }
        n = 0; ids = [];
        if (_sapModel.AreaObj.GetNameListOnStory(storey, ref n, ref ids) == 0) foreach (string id in ids ?? []) { string d = ""; Add(_sapModel.AreaObj.GetDiaphragm(id, ref d), d); }
        return [.. names];
    }

    private bool TryWriteAndVerifyUserWindTable(UserWindRow[] loads)
    {
        try
        {
            var db = _sapModel.DatabaseTables;
            int nTables = 0;
            string[] keys = [], names = [];
            int[] importTypes = [];
            if (db.GetAvailableTables(ref nTables, ref keys, ref names, ref importTypes) != 0 || keys == null)
                return false;

            // Importing a pattern into this table also sets its Auto Load to "User Loads" (checked on ETABS 24).
            string tableKey = keys.FirstOrDefault(k => k.Equals("Load Pattern Definitions - Auto Wind - User Loads", StringComparison.OrdinalIgnoreCase))
                ?? keys.FirstOrDefault(k => k.Contains("Wind", StringComparison.OrdinalIgnoreCase) && k.Contains("User", StringComparison.OrdinalIgnoreCase))
                ?? "Load Pattern Definitions - Auto Wind - User Loads";

            int version = 0, nRecs = 0;
            string[] fields = [], data = [];
            int rc = db.GetTableForEditingArray(tableKey, "", ref version, ref fields, ref nRecs, ref data);
            if (rc != 0 || fields == null || fields.Length == 0)
            {
                int vAll = 0, nFields = 0;
                string[] fKeys = [], fNames = [], fDesc = [], fUnits = [];
                bool[] isImp = [];
                if (db.GetAllFieldsInTable(tableKey, ref vAll, ref nFields, ref fKeys, ref fNames, ref fDesc, ref fUnits, ref isImp) != 0 || fKeys == null || fKeys.Length == 0)
                    return false;
                fields = isImp != null && isImp.Length == fKeys.Length
                    ? fKeys.Where((_, idx) => isImp[idx]).ToArray()
                    : fKeys;
                if (fields.Length == 0) fields = fKeys;
                version = vAll;
                nRecs = 0;
                data = [];
            }

            static string NormKey(string s) => new string((s ?? "").ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
            int FindCol(params string[] aliases)
            {
                foreach (string a in aliases)
                    for (int i = 0; i < fields.Length; i++)
                        if (NormKey(fields[i]) == a) return i;
                return -1;
            }

            int cName = FindCol("name", "loadpattern", "pattern");
            int cStory = FindCol("story", "storey");
            int cDiaph = FindCol("diaphragm", "diaph");
            int cFx = FindCol("fx", "forcex");
            int cFy = FindCol("fy", "forcey");
            int cMz = FindCol("mz", "momentz");
            int cX = FindCol("x", "xordinate", "xcoord", "xord", "xapp", "pointx");
            int cY = FindCol("y", "yordinate", "ycoord", "yord", "yapp", "pointy");
            int cSet = FindCol("setnumber", "loadsetnumber", "loadset", "set");
            int cNumSets = FindCol("numbersets", "numberofsets", "numsets", "nsets");
            int cRev = FindCol("reversible", "isreversible", "loadsarereversible");
            int cGuid = Array.FindIndex(fields, f => NormKey(f).Contains("guid"));

            if (cName < 0 || cStory < 0 || cFx < 0 || cFy < 0)
                return false;

            var existingRows = new List<string[]>();
            for (int r = 0; r < nRecs; r++)
            {
                var row = new string[fields.Length];
                for (int c = 0; c < fields.Length; c++)
                    row[c] = (r * fields.Length + c < data.Length) ? (data[r * fields.Length + c] ?? "") : "";
                existingRows.Add(row);
            }

            string[]? templateRow = existingRows.FirstOrDefault();
            int addedRows = 0;
            if (loads.Any(l => l.Mz != 0) && cMz < 0) return false;
            string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
            var patterns = loads.GroupBy(l => l.Pattern, StringComparer.OrdinalIgnoreCase).ToArray();
            foreach (var pattern in patterns)
            {
                bool first = true;
                foreach (var l in pattern)
                {
                    var rw = templateRow != null ? (string[])templateRow.Clone() : Enumerable.Repeat("", fields.Length).ToArray();
                    rw[cName] = l.Pattern;
                    rw[cStory] = l.Story;
                    if (cGuid >= 0) rw[cGuid] = "";
                    if (cDiaph >= 0) rw[cDiaph] = l.Diaphragm;
                    if (cNumSets >= 0) rw[cNumSets] = first ? "1" : "";
                    if (cSet >= 0) rw[cSet] = "1";
                    if (cRev >= 0) rw[cRev] = first ? "No" : ""; // + and - are separate patterns
                    first = false;
                    if (cX >= 0) rw[cX] = N(l.X);
                    if (cY >= 0) rw[cY] = N(l.Y);
                    rw[cFx] = N(l.Fx);
                    rw[cFy] = N(l.Fy);
                    if (cMz >= 0) rw[cMz] = N(l.Mz);
                    existingRows.Add(rw);
                    addedRows++;
                }
            }

            string[] flat = existingRows.SelectMany(r => r).ToArray();
            if (db.SetTableForEditingArray(tableKey, ref version, ref fields, existingRows.Count, ref flat) != 0)
            {
                db.CancelTableEditing();
                return false;
            }

            int fatal = 0, errors = 0, warnings = 0, infoCount = 0;
            string importLog = "";
            int applyRc = db.ApplyEditedTables(true, ref fatal, ref errors, ref warnings, ref infoCount, ref importLog);
            if (applyRc != 0 || fatal != 0 || errors != 0)
            {
                db.CancelTableEditing();
                _log.AppendLine($"ETABS User Loads table apply rejected (rc={applyRc}, fatal={fatal}, err={errors}): {importLog}");
                return false;
            }

            // Independent readback verification of every written pattern's total FX/FY
            int vRead = 0, nRead = 0;
            string[] fRead = [], dRead = [];
            if (db.GetTableForEditingArray(tableKey, "", ref vRead, ref fRead, ref nRead, ref dRead) != 0 || fRead == null || nRead <= 0)
                throw new InvalidOperationException($"Written '{tableKey}' could not be read back for verification.");

            int rName = Array.FindIndex(fRead, f => NormKey(f) is "name" or "loadpattern" or "pattern");
            int rFx = Array.FindIndex(fRead, f => NormKey(f) is "fx" or "forcex");
            int rFy = Array.FindIndex(fRead, f => NormKey(f) is "fy" or "forcey");
            int rMz = Array.FindIndex(fRead, f => NormKey(f) is "mz" or "momentz");
            if (rName < 0 || rFx < 0 || rFy < 0 || rMz < 0 && loads.Any(l => l.Mz != 0))
                throw new InvalidOperationException($"Unexpected readback schema in '{tableKey}'.");

            foreach (var pattern in patterns)
            {
                double Read(int column)
                {
                    double sum = 0;
                    for (int r = 0; r < nRead; r++)
                        if ((dRead[r * fRead.Length + rName] ?? "").Equals(pattern.Key, StringComparison.OrdinalIgnoreCase) &&
                            double.TryParse(dRead[r * fRead.Length + column] ?? "0", NumberStyles.Float, CultureInfo.InvariantCulture, out double v)) sum += v;
                    return sum;
                }
                void Same(string what, int column, double expected)
                {
                    double actual = column < 0 ? 0 : Read(column);
                    if (Math.Abs(actual - expected) > Math.Max(0.5, 0.001 * Math.Abs(expected)))
                        throw new InvalidOperationException($"Diaphragm User Loads readback mismatch for '{pattern.Key}' {what}: expected {expected:F2}, read back {actual:F2}.");
                }
                Same("FX", rFx, pattern.Sum(l => l.Fx)); Same("FY", rFy, pattern.Sum(l => l.Fy)); Same("MZ", rMz, pattern.Sum(l => l.Mz));
                string code = "";
                if (_sapModel.LoadPatterns.GetAutoWindCode(pattern.Key, ref code) != 0 || code != "User Loads")
                    throw new InvalidOperationException($"ETABS did not mark '{pattern.Key}' as User Loads (reports '{code}').");
            }

            _log.AppendLine($"Verified native ETABS Diaphragm User Loads in '{tableKey}' ({addedRows} row(s) across {patterns.Length} pattern(s)).");
            return true;
        }
        catch (InvalidOperationException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log.AppendLine($"Diaphragm User Loads table write skipped ({ex.Message})");
            return false;
        }
    }

    private void SetAndVerifyPointWindForce(string id, string patternName, double fx, double fy, string storyName)
    {
        double[] values = [fx, fy, 0, 0, 0, 0];
        EtabsApi.Check(_sapModel.PointObj.SetLoadForce(id, patternName, ref values, false, "Global", eItemType.Objects),
            $"Assign {patternName} on {storyName}, joint {id}");
        int nRead = 0;
        string[] pts = [], pats = [], csys = [];
        int[] steps = [];
        double[] f1 = [], f2 = [], f3 = [], m1 = [], m2 = [], m3 = [];
        EtabsApi.Check(_sapModel.PointObj.GetLoadForce(id, ref nRead, ref pts, ref pats, ref steps, ref csys,
            ref f1, ref f2, ref f3, ref m1, ref m2, ref m3, eItemType.Objects),
            $"Read back {patternName} on {storyName}, joint {id}");
        int idx = Array.FindIndex(pats ?? [], p => string.Equals(p, patternName, StringComparison.OrdinalIgnoreCase));
        if (idx < 0 || idx >= nRead || !string.Equals(csys[idx], "Global", StringComparison.OrdinalIgnoreCase) ||
            Math.Abs(f1[idx] - values[0]) > 1e-6 * Math.Max(1.0, Math.Abs(values[0])) ||
            Math.Abs(f2[idx] - values[1]) > 1e-6 * Math.Max(1.0, Math.Abs(values[1])))
            throw new InvalidOperationException($"Wind force readback mismatch on {storyName}, joint {id}, pattern {patternName}.");
    }

    public void EnsureWindPatternsAndCases(WindSettings settings)
    {
        var names = WindPatternNames(settings.LoadNaming).ToArray();
        if (names.Any(string.IsNullOrWhiteSpace) ||
            names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Length ||
            !string.Equals(settings.LoadApplication.CoordinateSystem, "Global", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Use distinct wind patterns and global coordinates.");
        string file = _sapModel.GetModelFilename(true);
        CheckTarget(file);
        ReserveNames(names);
        foreach (var name in names)
        {
            CheckTarget(file);
            CreateWindCase(name);
        }
    }

    public void ApplyWindStoryForces(WindSettings settings, WindCalculationResult result)
    {
        if (_sapModel.GetPresentUnits() != eUnits.kN_m_C)
            throw new InvalidOperationException("ApplyWindStoryForces requires ETABS present units to be kN_m_C to prevent unit scaling errors.");
        ApplyDirection(result.X.Stories, settings.LoadNaming.WindXPlus, globalXSign: 1.0, globalYSign: 0.0, settings);
        ApplyDirection(result.X.Stories, settings.LoadNaming.WindXMinus, globalXSign: -1.0, globalYSign: 0.0, settings);
        ApplyCrossDirection(result.X.Stories, settings.LoadNaming.CrossWindXPlus, globalXSign: 0.0, globalYSign: 1.0, settings);
        ApplyCrossDirection(result.X.Stories, settings.LoadNaming.CrossWindXMinus, globalXSign: 0.0, globalYSign: -1.0, settings);

        ApplyDirection(result.Y.Stories, settings.LoadNaming.WindYPlus, globalXSign: 0.0, globalYSign: 1.0, settings);
        ApplyDirection(result.Y.Stories, settings.LoadNaming.WindYMinus, globalXSign: 0.0, globalYSign: -1.0, settings);
        ApplyCrossDirection(result.Y.Stories, settings.LoadNaming.CrossWindYPlus, globalXSign: 1.0, globalYSign: 0.0, settings);
        ApplyCrossDirection(result.Y.Stories, settings.LoadNaming.CrossWindYMinus, globalXSign: -1.0, globalYSign: 0.0, settings);
    }

    public void ApplyConfiguredBeamAndSlabLoads(WindSettings settings)
    {
        foreach (var rule in settings.BeamDistributedLoadRules.Where(r => !string.IsNullOrWhiteSpace(r.GroupName)))
        {
            EnsureLoadPattern(rule.LoadPattern, eLoadPatternType.Other);
            var ret = _sapModel.FrameObj.SetLoadDistributed(
                rule.GroupName,
                rule.LoadPattern,
                rule.LoadType,
                rule.Direction,
                rule.RelativeStart,
                rule.RelativeEnd,
                rule.ValueStart,
                rule.ValueEnd,
                rule.CoordinateSystem,
                RelDist: true,
                Replace: rule.ReplaceExisting,
                ItemType: eItemType.Group);
            EtabsApi.WarnOnFailure(_log, ret, $"FrameObj.SetLoadDistributed group={rule.GroupName} pattern={rule.LoadPattern}");
        }

        foreach (var rule in settings.SlabUniformLoadRules.Where(r => !string.IsNullOrWhiteSpace(r.GroupName)))
        {
            EnsureLoadPattern(rule.LoadPattern, eLoadPatternType.Other);
            var ret = _sapModel.AreaObj.SetLoadUniform(
                rule.GroupName,
                rule.LoadPattern,
                rule.Value,
                rule.Direction,
                rule.ReplaceExisting,
                rule.CoordinateSystem,
                eItemType.Group);
            EtabsApi.WarnOnFailure(_log, ret, $"AreaObj.SetLoadUniform group={rule.GroupName} pattern={rule.LoadPattern}");
        }
    }

    public void ApplyConfiguredModifiers(WindSettings settings)
    {
        foreach (var rule in settings.FrameModifierRules.Where(r => !string.IsNullOrWhiteSpace(r.Target)))
        {
            var values = rule.Values.ToArray();
            var ret = rule.TargetKind.Equals("Property", StringComparison.OrdinalIgnoreCase)
                ? _sapModel.PropFrame.SetModifiers(rule.Target, ref values)
                : _sapModel.FrameObj.SetModifiers(rule.Target, ref values, ToItemType(rule.TargetKind));
            EtabsApi.WarnOnFailure(_log, ret, $"Frame modifier target={rule.Target} kind={rule.TargetKind}");
        }

        foreach (var rule in settings.AreaModifierRules.Where(r => !string.IsNullOrWhiteSpace(r.Target)))
        {
            var values = rule.Values.ToArray();
            var ret = rule.TargetKind.Equals("Property", StringComparison.OrdinalIgnoreCase)
                ? _sapModel.PropArea.SetModifiers(rule.Target, ref values)
                : _sapModel.AreaObj.SetModifiers(rule.Target, ref values, ToItemType(rule.TargetKind));
            EtabsApi.WarnOnFailure(_log, ret, $"Area modifier target={rule.Target} kind={rule.TargetKind}");
        }
    }

    public void CreateConfiguredCombinations(WindSettings settings) => CreateConfiguredCombinations(settings, false);

    private void CreateConfiguredCombinations(WindSettings settings, bool requireNew)
    {
        int existingCount = 0;
        string[] existingNames = Array.Empty<string>();
        EtabsApi.Check(_sapModel.RespCombo.GetNameList(ref existingCount, ref existingNames), "RespCombo.GetNameList");
        if (existingCount < 0 || existingCount > 0 && existingNames?.Length != existingCount)
            throw new InvalidOperationException("Incomplete combination inventory.");
        var existing = new HashSet<string>(existingCount == 0 ? [] : existingNames!, StringComparer.OrdinalIgnoreCase);

        foreach (var combo in settings.CombinationRules.Where(c => !string.IsNullOrWhiteSpace(c.Name)))
        {
            if (existing.Contains(combo.Name))
            {
                if (requireNew) throw new InvalidOperationException($"Combination {combo.Name} already exists.");
                if (!combo.ReplaceExisting)
                {
                    _log.AppendLine($"SKIP existing combination '{combo.Name}' (set ReplaceExisting=true to overwrite).");
                    continue;
                }
                EtabsApi.Check(_sapModel.RespCombo.Delete(combo.Name), $"RespCombo.Delete {combo.Name}");
            }
            var ret = _sapModel.RespCombo.Add(combo.Name, ComboType: 0);
            EtabsApi.Check(ret, $"RespCombo.Add {combo.Name}");
            existing.Add(combo.Name);

            foreach (var term in combo.Terms)
            {
                var nameType = eCNameType.LoadCase;
                ret = _sapModel.RespCombo.SetCaseList(combo.Name, ref nameType, term.CaseName, term.ScaleFactor);
                EtabsApi.Check(ret, $"RespCombo.SetCaseList combo={combo.Name} case={term.CaseName}");
            }
            if (requireNew)
            {
                int n = 0, kind = -1;
                eCNameType[] kinds = [];
                string[] cases = [];
                double[] factors = [];
                if (_sapModel.RespCombo.GetTypeCombo(combo.Name, ref kind) != 0 || kind != 0 ||
                    _sapModel.RespCombo.GetCaseList(combo.Name, ref n, ref kinds, ref cases, ref factors) != 0 ||
                    n != combo.Terms.Count || combo.Terms.Any(t => !Enumerable.Range(0, n).Any(i =>
                        kinds[i] == eCNameType.LoadCase && cases[i] == t.CaseName && Math.Abs(factors[i] - t.ScaleFactor) < 1e-9)))
                    throw new InvalidOperationException($"Combination readback failed for {combo.Name}.");
                _log.AppendLine($"Verified {combo.Name}.");
            }
        }
    }

    private static IEnumerable<string> WindPatternNames(LoadNamingSettings names)
    {
        yield return names.WindXPlus;
        yield return names.WindXMinus;
        yield return names.WindYPlus;
        yield return names.WindYMinus;
        yield return names.CrossWindXPlus;
        yield return names.CrossWindXMinus;
        yield return names.CrossWindYPlus;
        yield return names.CrossWindYMinus;
    }

    private void ApplyDirection(
        IReadOnlyList<WindStoryResult> rows,
        string loadPattern,
        double globalXSign,
        double globalYSign,
        WindSettings settings)
    {
        ApplyPointLoadsByStory(rows, loadPattern, row => row.AlongStoryForceKn, globalXSign, globalYSign, settings);
    }

    private void ApplyCrossDirection(
        IReadOnlyList<WindStoryResult> rows,
        string loadPattern,
        double globalXSign,
        double globalYSign,
        WindSettings settings)
    {
        ApplyPointLoadsByStory(rows, loadPattern, row => row.CrossWindStoryForceKn, globalXSign, globalYSign, settings);
    }

    private void ApplyPointLoadsByStory(
        IReadOnlyList<WindStoryResult> rows,
        string loadPattern,
        Func<WindStoryResult, double> forceSelector,
        double globalXSign,
        double globalYSign,
        WindSettings settings)
    {
        foreach (var row in rows)
        {
            var pointCount = 0;
            string[] pointNames = Array.Empty<string>();
            var ret = _sapModel.PointObj.GetNameListOnStory(row.StoryName, ref pointCount, ref pointNames);
            if (ret != 0 || pointCount < 1 || pointNames?.Length != pointCount ||
                pointNames.Distinct().Count() != pointCount)
                throw new InvalidOperationException($"Cannot distribute {loadPattern} on {row.StoryName}; check partial writes.");
            var forcePerPoint = forceSelector(row) / pointCount;
            if (!double.IsFinite(forcePerPoint))
                throw new InvalidOperationException($"Invalid force on {row.StoryName}.");
            foreach (var pointName in pointNames)
            {
                var values = new[]
                {
                    globalXSign * forcePerPoint,
                    globalYSign * forcePerPoint,
                    0.0,
                    0.0,
                    0.0,
                    0.0
                };

                ret = _sapModel.PointObj.SetLoadForce(
                    pointName,
                    loadPattern,
                    ref values,
                    Replace: settings.LoadApplication.ReplaceExistingWindPointLoads,
                    CSys: settings.LoadApplication.CoordinateSystem,
                    ItemType: eItemType.Objects);
                EtabsApi.Check(ret, $"PointObj.SetLoadForce point={pointName} pattern={loadPattern}");
            }
        }
    }

    private void EnsureLoadPattern(string name, eLoadPatternType type)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        var count = 0;
        string[] names = Array.Empty<string>();
        EtabsApi.Check(_sapModel.LoadPatterns.GetNameList(ref count, ref names), "LoadPatterns.GetNameList");
        if (names.Any(existing => existing.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        EtabsApi.Check(_sapModel.LoadPatterns.Add(name, type, SelfWTMultiplier: 0.0, AddAnalysisCase: false), $"LoadPatterns.Add {name}");
        _log.AppendLine($"Created load pattern {name}.");
    }

    private static eItemType ToItemType(string targetKind)
    {
        return targetKind.Equals("SelectedObjects", StringComparison.OrdinalIgnoreCase)
            ? eItemType.SelectedObjects
            : targetKind.Equals("Object", StringComparison.OrdinalIgnoreCase)
                ? eItemType.Objects
                : eItemType.Group;
    }
}

