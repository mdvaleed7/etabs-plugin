using System.Data;

namespace CSiNET8PluginExample1;

internal static class LoadStudies
{
    internal static (string Mark, double Compression, double Moment, string Source) PierAction(DataRow row, ETABSv1.eUnits display)
    {
        string Field(string key) => AnalysisTables.Required(row, key);
        string Optional(string key) => row.Table.Columns.Contains(key) ? row[key].ToString()!.Trim() : "";
        string Unit(string key) => row.Table.Columns[key]?.ExtendedProperties["unit"]?.ToString()?.Trim() ?? "";
        var parts = display.ToString().Split('_');
        var scale = GravityUnits.From(display);
        string momentUnit = Unit("M3").Replace("·", "-").Replace(" ", "-");
        if (!Unit("P").Equals(parts[0], StringComparison.OrdinalIgnoreCase) ||
            !momentUnit.Equals($"{parts[0]}-{parts[1]}", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Cannot verify the ETABS P and M3 units. Check the display units and try again.");
        string kind = Field("CaseType"), step = Optional("StepType");
        if (kind.Contains("Spec", StringComparison.OrdinalIgnoreCase) || kind.Contains("Env", StringComparison.OrdinalIgnoreCase) ||
            step.Equals("Max", StringComparison.OrdinalIgnoreCase) || step.Equals("Min", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Select a simultaneous signed result instead of independent extremes.");
        string mark = $"{Field("Pier")} - {Field("Story")}";
        string result = $"{Field("OutputCase")} ({kind}) {Field("Location")} {step} {Optional("StepNumber")} {Optional("StepLabel")}".Trim();
        double p = AnalysisTables.Value(row, "P") * scale.Kilonewtons;
        double m3 = AnalysisTables.Value(row, "M3") * scale.Kilonewtons * scale.Metres;
        if (!double.IsFinite(p) || !double.IsFinite(m3)) throw new InvalidDataException("Invalid P or M3 value.");
        return (mark, -p, m3, $"{mark} • {result} • imported −P = {-p:G8} kN, M3 = {m3:G8} kN·m");
    }

    internal sealed record Combination(string Name, string Family, Dictionary<string, double> Terms) { internal string Basis { get; init; } = ""; }
    internal static readonly string[] Roles = ["Ignore", "Dead", "Live", "Other gravity", "Wind",
        "Static X", "Static Y", "Static Z", "Spectrum X", "Spectrum Y", "Spectrum Z"];

    internal static void RequireRoles(Dictionary<string, string> roles, string prefix, string[] allowed)
    {
        if (roles is null || roles.Keys.Any(string.IsNullOrWhiteSpace) || roles.Keys.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=roles.Count ||
            roles.Values.Any(v=>!allowed.Contains(v)) || string.IsNullOrWhiteSpace(prefix) || prefix.Length>25 ||
            prefix.Any(c=>!char.IsAsciiLetterOrDigit(c)&&c!='_'&&c!='-'))
            throw new ArgumentException("Unknown or ambiguous case roles / numbering prefix. No implicit role assignment.");
        if (roles.FirstOrDefault(r => r.Value == "Wind" && CodeCombinations.IsRoof(r.Key)).Key is { } roof)
            throw new ArgumentException($"{roof} is a roof pattern of the wind window and must not change its sign. Give it the role \"{CodeCombinations.RoofWind}\", or rename the case if it is something else.");
    }

    /// <summary>Every signed set of earthquake cases, with each direction in turn at 1.0 and the others at 0.3. Spectra stay positive.</summary>
    internal static IEnumerable<(string Case, double Factor, int Axis)[]> Directional(Dictionary<string, string> roles, bool orthogonal)
    {
        foreach (string group in new[] { "Static", "Spectrum" })
        {
            var axes = "XYZ".Select(c => roles.Where(p => p.Value == $"{group} {c}").Select(p => p.Key).ToArray()).ToArray();
            var active = Enumerable.Range(0, 3).Where(i => axes[i].Length > 0).ToArray();
            if (active.Length == 0) continue;
            foreach (int[] subset in orthogonal ? [active] : active.Select(axis => new[] { axis }))
            {
                IEnumerable<(string Case, double Factor, int Axis)[]> sets = [[]];
                foreach (int axis in subset)
                    sets = sets.SelectMany(set => axes[axis].SelectMany(name => (group == "Spectrum" ? new[] { 1.0 } : [1, -1]).Select(sign => set.Append((name, sign, axis)).ToArray())));
                // Number all primary directions for a signed case set before changing signs.
                foreach (var set in sets)
                    foreach (int primary in subset)
                        yield return [.. set.Select(t => (t.Case, t.Factor * (primary == t.Axis ? 1 : .3), t.Axis))];
            }
        }
    }

    internal static List<Combination> Generate(Dictionary<string, string> roles, bool design, bool service,
        bool orthogonal, double serviceFactor, string prefix, int uls, int sls, int special, double[]? scales)
    {
        if (roles?.Values.FirstOrDefault(CodeCombinations.MoreRoles.Contains) is { } other)
            throw new ArgumentException($"The Indian set has no factor for the role '{other}'. Choose another role or another code.");
        RequireRoles(roles!, prefix, Roles);
        if (!design && !service || serviceFactor is not (1 or .8) || Math.Min(uls, Math.Min(sls, special)) < 1 ||
            scales != null && (scales.Length != 3 || scales.Any(x => !double.IsFinite(x) || x <= 0)))
            throw new ArgumentException("Check families, numbering and directional multipliers.");
        string[] For(string role) => roles!.Where(p => p.Value == role).Select(p => p.Key).ToArray();
        var dead = For("Dead");
        var live = For("Live");
        if (dead.Length == 0) throw new ArgumentException("Assign a dead load case first.");
        var rows = new List<Combination>();
        var seen = new HashSet<string>();
        void Add(string family, double d, double l, double lateral,
            (string Case, double Factor, int Axis)[] directions, bool gravity = false)
        {
            var terms = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (string name in dead) terms.Add(name, d);
            if (l != 0) foreach (string name in live) terms.Add(name, l);
            if (gravity) foreach (string name in For("Other gravity")) terms.Add(name, d);
            foreach (var t in directions) terms.Add(t.Case, t.Factor * lateral);
            void Emit(string kind, ref int serial)
            {
                if (rows.Count >= 5000) throw new InvalidOperationException("Over 5,000 combinations. Narrow the case selection.");
                var key = kind + string.Join("|", terms.OrderBy(p => p.Key).Select(p => $"{p.Key.Length}:{p.Key}={p.Value:R}"));
                if (seen.Add(key)) rows.Add(new(prefix + serial++, kind, new(terms, StringComparer.OrdinalIgnoreCase)));
            }
            if (family == "SLS") Emit(family, ref sls);
            else
            {
                Emit(family, ref uls);
                if (scales != null && directions.Length > 0 && directions[0].Axis >= 0)
                {
                    foreach (var t in directions) terms[t.Case] *= scales[t.Axis];
                    Emit("Scaled", ref special);
                }
            }
        }
        if (design) Add("ULS", 1.5, 1.5, 0, [], true);
        if (service) Add("SLS", 1, 1, 0, [], true);
        void Lateral(params (string Case, double Factor, int Axis)[] terms)
        {
            if (design)
            {
                Add("ULS", 1.2, 1.2, 1.2, terms);
                Add("ULS", 1.5, 0, 1.5, terms);
                Add("ULS", .9, 0, 1.5, terms);
            }
            if (service)
            {
                Add("SLS", 1, 0, 1, terms);
                Add("SLS", 1, serviceFactor, serviceFactor, terms);
            }
        }
        foreach (string wind in For("Wind"))
        {
            Lateral((wind, 1, -1));
            Lateral((wind, -1, -1));
        }
        foreach (var terms in Directional(roles!, orthogonal)) Lateral(terms);
        if (rows.Select(r => r.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != rows.Count)
            throw new ArgumentException("Number ranges overlap. Increase the starting values.");
        return rows;
    }

    internal static void ValidateDraftGravityRoles(Dictionary<string,string> roles,GravityInventory.Case[] actual)
    {
        var gravity=roles.Where(x=>x.Value is "Dead" or "Live").ToArray();
        var chosen=new List<GravityInventory.Case>();
        foreach(var pair in gravity){
            var rows=actual.Where(c=>c.Name.Equals(pair.Key,StringComparison.OrdinalIgnoreCase)).ToArray();
            if(rows.Length!=1||rows[0].Kind!=pair.Value)
                throw new InvalidDataException("Verify exact "+pair.Value+" native linear gravity case "+pair.Key+"; no mixed, factored or unsupported case roles.");
            chosen.Add(rows[0]);
        }
        GravityInventory.ValidateReviewedSelection(chosen.ToArray());
    }
    internal static string GravityRoleEvidence(Dictionary<string,string> roles,GravityInventory.Case[] actual)
    {
        ValidateDraftGravityRoles(roles,actual);
        return string.Join("|",roles.Where(x=>x.Value is "Dead" or "Live").OrderBy(x=>x.Key,StringComparer.OrdinalIgnoreCase).Select(x=>{
            var c=actual.Single(a=>a.Name.Equals(x.Key,StringComparison.OrdinalIgnoreCase));
            return $"{c.Name}:{c.Kind}:"+string.Join(";",c.ReviewedTerms.Select(t=>FormattableString.Invariant($"{t.Pattern},{t.Kind},{t.Factor:R},{t.SelfWeightMultiplier:R}")));
        }));
    }

    internal static DataTable FactorMatrix(List<Combination> rows, Dictionary<string, string> roles, bool envelopes)
    {
        var table = new DataTable();
        table.Columns.Add("Use", typeof(bool));
        table.Columns.Add("Name");
        table.Columns.Add("Family");
        table.Columns.Add("Envelope", typeof(bool));
        // Keep the case identifier separate from grid headings and metadata names.
        foreach (var (name, role) in roles)
            if (role != "Ignore") table.Columns.Add("Factor • " + name).ExtendedProperties["Case"] = name;
        foreach (var combo in rows)
        {
            var row = table.Rows.Add(true, combo.Name, combo.Family, envelopes);
            foreach (var term in combo.Terms) row["Factor • " + term.Key] = term.Value.ToString("R");
        }
        return table;
    }

    internal static double Factor(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return 0;
        const System.Globalization.NumberStyles style = System.Globalization.NumberStyles.Float;
        if ((!double.TryParse(text, style, null, out double value) &&
             !double.TryParse(text, style, System.Globalization.CultureInfo.InvariantCulture, out value)) ||
            !double.IsFinite(value)) throw new ArgumentException("Enter a finite factor or leave it blank.");
        return value;
    }

    internal static void PositiveSpectra(DataTable table, Dictionary<string, string> roles)
    {
        var changes = new List<(DataRow Row, DataColumn Col, double Value)>();
        foreach (DataColumn col in table.Columns)
            if (col.ExtendedProperties["Case"] is string key && roles[key].StartsWith("Spectrum "))
                foreach (DataRow row in table.Rows)
                {
                    if (!(bool)row["Use"]) continue;
                    double value = Factor(row[col].ToString());
                    if (value < 0) changes.Add((row, col, -value));
                }
        foreach (var change in changes) change.Row[change.Col] = change.Value.ToString("R");
    }

    internal static List<Combination> ReadCombinations(DataTable table, string prefix, bool scaledInDesign)
    {
        var rows = new List<Combination>();
        var groups = new Dictionary<string, Dictionary<string, double>>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Include(string family, string name)
        {
            if (!groups.TryGetValue(family, out var members)) groups[family] = members = new();
            members.Add(name, 1);
        }
        foreach (DataRow row in table.Rows)
        {
            if (!(bool)row["Use"]) continue;
            string name = row["Name"].ToString()!.Trim(), family = (string)row["Family"];
            if(family is not ("ULS" or "SLS" or "Scaled"))throw new ArgumentException("Unsupported edited combination family: "+family);
            if (name.Length is < 1 or > 40 || name.Any(c => !char.IsLetterOrDigit(c) && c != '_' && c != '-') ||
                !names.Add(name)) throw new ArgumentException($"Use unique short names with letters, digits, underscores or hyphens. Check '{name}'.");
            var terms = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (DataColumn col in table.Columns)
            {
                if (col.ExtendedProperties["Case"] is not string key) continue;
                double value;
                try { value = Factor(row[col].ToString()); }
                catch (ArgumentException ex) { throw new ArgumentException($"{name}, {key}. {ex.Message}", ex); }
                if (value != 0) terms.Add(key, value);
            }
            if (terms.Count == 0) throw new ArgumentException($"Include a nonzero term in {name} or uncheck Use.");
            rows.Add(new(name, family, terms));
            if (!(bool)row["Envelope"]) continue;
            Include(family, name);
            if (scaledInDesign && family == "Scaled") Include("ULS", name);
        }
        if (rows.Count == 0) throw new ArgumentException("Include at least one combination.");
        foreach (var (family, members) in groups)
        {
            string name = prefix + "ENV_" + family;
            if (!names.Add(name)) throw new ArgumentException($"The envelope name {name} is already in use.");
            rows.Add(new(name, "Envelope", members));
        }
        return rows;
    }

    internal sealed record Face(string Story, double Level, double Height, double WidthX, double WidthY, double Speed);
    internal static DataTable StaticWind(Face[] faces, double kd, double ka, double kc, double cfX, double cfY)
    {
        if (faces.Length == 0 || new[] { kd, ka, kc, cfX, cfY }.Any(n => !double.IsFinite(n) || n <= 0))
            throw new ArgumentException("Enter positive pressure factors, drag coefficients and exposed storeys.");
        var result = new DataTable($"Static wind • Kd {kd}, Ka {ka}, Kc {kc}, Cf X/Y {cfX}/{cfY} • preliminary");
        result.Columns.Add("Storey");
        foreach (string s in new[] { "Level m","Vz m/s","pz kPa","pd kPa","X face m²","Y face m²",
            "Fx kN","Fy kN","Vx kN","Vy kN","Mx from Y kNm","My from X kNm" })
            result.Columns.Add(s, typeof(double));
        double aboveX = 0, aboveY = 0, vx = 0, vy = 0, mx = 0, my = 0;
        double? aboveBase = null;
        foreach (var f in faces.OrderByDescending(f => f.Level))
        {
            if (new[] { f.Level, f.Height, f.WidthX, f.WidthY, f.Speed }.Any(n => !double.IsFinite(n) || n <= 0) ||
                f.Height > f.Level + .001 || aboveBase.HasValue && Math.Abs(aboveBase.Value - f.Level) > .001)
                throw new InvalidDataException($"Check consecutive exposed heights, widths and design speed at {f.Story}.");
            aboveBase = f.Level - f.Height;
            double ax = (aboveX + f.Height * f.WidthY) / 2, ay = (aboveY + f.Height * f.WidthX) / 2;
            aboveX = f.Height * f.WidthY;
            aboveY = f.Height * f.WidthX;
            double pz = .0006 * f.Speed * f.Speed, pd = pz * Math.Max(.7, kd * ka * kc);
            double fx = ax * pd * cfX, fy = ay * pd * cfY;
            vx += fx; vy += fy; mx += fy * f.Level; my += fx * f.Level;
            if (!double.IsFinite(mx + my)) throw new InvalidDataException("Wind calculation overflow.");
            result.Rows.Add(f.Story, f.Level, f.Speed, pz, pd, ax, ay, fx, fy, vx, vy, mx, my);
        }
        return result;
    }

    internal static void WindReceivers(DataTable forces, Dictionary<string, string> receivers, string prefix)
    {
        if (prefix.Length is < 1 or > 25 || prefix.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_' && c != '-'))
            throw new ArgumentException("Enter a short pattern prefix using letters, digits, hyphens or underscores.");
        forces.Columns.Add("Joints");
        forces.Columns.Add(prefix + "X kN per joint", typeof(double));
        forces.Columns.Add(prefix + "Y kN per joint", typeof(double));
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (DataRow row in forces.Rows)
        {
            string level = (string)row["Storey"];
            string[] ids = receivers.GetValueOrDefault(level, "").Split(',', StringSplitOptions.TrimEntries);
            if (ids.Any(id => id.Length == 0 || !used.Add(id)))
                throw new ArgumentException($"Enter unique joint names on every storey. Check {level}.");
            row["Joints"] = string.Join(", ", ids);
            row[prefix + "X kN per joint"] = (double)row["Fx kN"] / ids.Length;
            row[prefix + "Y kN per joint"] = (double)row["Fy kN"] / ids.Length;
        }
    }

    internal sealed record Pour(string Story, int Vertical, int Slab, int Finish);

    internal static Pour[] PlanPours(string[] levels, int cycle, int slabLag, int finishLag, int batch)
    {
        if (levels.Length == 0 || cycle < 1 || slabLag < 0 || slabLag > cycle || finishLag < 0 || batch < 1)
            throw new ArgumentException("Check storeys, cycle, slab lag and finishes batch size.");
        return levels.Select((name, i) =>
        {
            int end = Math.Min(levels.Length - 1, checked(i - i % batch + batch - 1));
            return new Pour(name, checked(i * cycle), checked(i * cycle + slabLag),
                checked(end * cycle + slabLag + finishLag));
        }).ToArray();
    }

    internal static Pour[] ReadPours(TextReader stream, string[] levels)
    {
        using var csv = new Microsoft.VisualBasic.FileIO.TextFieldParser(stream);
        csv.SetDelimiters(",");
        if (csv.ReadFields() is not { Length: 4 } header ||
            !header.SequenceEqual(new[] { "Storey", "Verticals day", "Slab day", "Finishes day" }, StringComparer.OrdinalIgnoreCase))
            throw new InvalidDataException("Use CSV headings Storey,Verticals day,Slab day,Finishes day.");
        var rows = new Dictionary<string, Pour>(StringComparer.OrdinalIgnoreCase);
        while (!csv.EndOfData)
        {
            if (csv.ReadFields() is not { Length: 4 } cells || !int.TryParse(cells[1], out int v) ||
                !int.TryParse(cells[2], out int s) || !int.TryParse(cells[3], out int f) ||
                !rows.TryAdd(cells[0], new(cells[0], v, s, f)))
                throw new InvalidDataException("Expected one row per storey with three integer days.");
        }
        if (rows.Count != levels.Length || !levels.All(rows.ContainsKey))
            throw new InvalidDataException("The CSV must match every model storey exactly once.");
        return levels.Select(name => rows[name] with { Story = name }).ToArray();
    }

    internal static DataTable ConstructionSequence(Pour[] levels, int occupancy, int horizon, params int[] extraDays)
    {
        if (levels.Length == 0 || levels.Any(s => string.IsNullOrWhiteSpace(s.Story)) ||
            levels.DistinctBy(s => s.Story, StringComparer.OrdinalIgnoreCase).Count() != levels.Length)
            throw new InvalidDataException("Provide unique storeys in ascending elevation order.");
        int lastSlab = 0;
        var events = new SortedDictionary<int, List<string>>();
        void At(int day, string activity)
        {
            if (!events.TryGetValue(day, out var list)) events[day] = list = [];
            list.Add(activity);
        }
        foreach (var level in levels)
        {
            if (level.Vertical < lastSlab || level.Slab < level.Vertical || level.Finish < level.Slab)
                throw new InvalidDataException($"Check pour sequence at {level.Story}. Day numbers must follow construction order.");
            At(level.Vertical, $"{level.Story} • verticals");
            At(level.Slab, $"{level.Story} • slab");
            At(level.Finish, $"{level.Story} • finishes");
            lastSlab = level.Slab;
        }
        if (occupancy < levels.Max(s => s.Finish) || horizon < occupancy)
            throw new InvalidDataException("Occupancy must follow finishes and the final day must follow occupancy.");
        At(lastSlab, "Frame complete");
        At(occupancy, "Occupancy");
        foreach (int day in extraDays.Distinct())
        {
            if (day < occupancy || day > horizon)
                throw new ArgumentException("Additional reviews must fall between occupancy and the final day.");
            if (day != occupancy && day != horizon) At(day, "In-service review");
        }
        At(horizon, "Final review");
        var plan = new DataTable("Construction milestones • day 0 is the project origin • proposed stages only");
        foreach (string k in new[] { "Proposed stage", "Day", "Days to next" }) plan.Columns.Add(k, typeof(int));
        plan.Columns.Add("Work and milestones");
        var dates = events.Keys.ToArray();
        for (int i = 0; i < dates.Length; i++)
            plan.Rows.Add(i + 1, dates[i], i + 1 < dates.Length ? dates[i + 1] - dates[i] : 0,
                string.Join(" | ", events[dates[i]]));
        return plan;
    }

    internal sealed record Movement(string Point, string Case, double Stage, double UZmm);
    internal static DataTable StageReview(IEnumerable<Movement> input, string elastic, string timed,
        string pointA, string pointB, double castStage)
    {
        if (pointA == pointB || elastic == timed || !double.IsFinite(castStage))
            throw new ArgumentException("Choose two different joints and two different cases, with a common casting stage.");
        var values = new Dictionary<(string, string, double), double>();
        var stages = new SortedSet<double>();
        foreach (var r in input)
        {
            if ((r.Point != pointA && r.Point != pointB) || (r.Case != elastic && r.Case != timed)) continue;
            if (!double.IsFinite(r.Stage) || !double.IsFinite(r.UZmm) ||
                !values.TryAdd((r.Point, r.Case, r.Stage), r.UZmm))
                throw new InvalidDataException("Duplicate or invalid displacement. Use one result per case, joint and stage.");
            if (r.Stage >= castStage) stages.Add(r.Stage);
        }
        if (!stages.Contains(castStage) || stages.Count < 2) throw new InvalidDataException("Need the casting stage and a later common stage.");
        double U(string point, string name, double stage) => values.TryGetValue((point, name, stage), out var u) ? u :
            throw new InvalidDataException($"Missing {point}, {name}, stage {stage}. No interpolation applied.");
        var table = new DataTable($"Post-cast movement in mm • A {pointA}, B {pointB} • elastic {elastic}, time-dependent {timed} • cast {castStage}");
        foreach (string c in new[] { "Stage", "Elastic A", "Elastic B", "Timed A", "Timed B", "Residual A", "Residual B", "Timed A − B" })
            table.Columns.Add(c, typeof(double));
        foreach (double step in stages)
        {
            double Shortening(string point, string name) => U(point, name, castStage) - U(point, name, step);
            double ea = Shortening(pointA, elastic), eb = Shortening(pointB, elastic);
            double ta = Shortening(pointA, timed), tb = Shortening(pointB, timed);
            table.Rows.Add(step, ea, eb, ta, tb, ta - ea, tb - eb, ta - tb);
        }
        return table;
    }

    internal sealed record StackPair(string Story, string[] A, string[] B, double CastStep);

    internal static DataTable StageProfiles(IEnumerable<Movement> input, string elastic, string timed, StackPair[] pairs,
        double? target = null, int blockSize = 1, double increment = 1)
    {
        if (pairs.Length == 0 || pairs.Select(p => p.Story).Distinct(StringComparer.OrdinalIgnoreCase).Count() != pairs.Length ||
            pairs.Any(p => string.IsNullOrWhiteSpace(p.Story) || p.A.Length == 0 || p.B.Length == 0 ||
                !double.IsFinite(p.CastStep) || p.CastStep < 0 || p.CastStep >= target))
            throw new ArgumentException("Supply storey, both joint sets and a valid casting step before the target.");
        if (target.HasValue && (!double.IsFinite(target.Value) || blockSize < 1 || !double.IsFinite(increment) || increment <= 0))
            throw new ArgumentException("Check target step, positive block size and rounding increment.");
        var joints = pairs.SelectMany(p => p.A.Concat(p.B)).ToArray();
        if (joints.Any(string.IsNullOrWhiteSpace) || joints.Distinct(StringComparer.OrdinalIgnoreCase).Count() != joints.Length)
            throw new ArgumentException("Each unique joint must occur in only one stack and level.");
        var readings = input.Where(r => r.Case == elastic || r.Case == timed).ToLookup(r => r.Point);
        var table = new DataTable($"Post-cast stack means in mm • down positive • elastic {elastic}, time-dependent {timed}");
        foreach (string key in new[] { "Storey", "A joints", "B joints" }) table.Columns.Add(key);
        table.Columns.Add("Cast step", typeof(double));
        foreach (var pair in pairs)
        {
            IEnumerable<Movement> Mean(string label, string[] ids)
            {
                foreach (var group in ids.SelectMany(id => readings[id]).Where(r => r.Stage >= pair.CastStep)
                    .GroupBy(r => (r.Case, r.Stage)))
                {
                    if (group.Count() != ids.Length || group.Select(r => r.Point).Distinct().Count() != ids.Length)
                        throw new InvalidDataException($"Incomplete or duplicate stack {label} at {pair.Story}, {group.Key.Case}, step {group.Key.Stage}.");
                    yield return new(label, group.Key.Case, group.Key.Stage, group.Average(r => r.UZmm));
                }
            }
            var series = StageReview(Mean("A", pair.A).Concat(Mean("B", pair.B)), elastic, timed, "A", "B", pair.CastStep);
            if (table.Rows.Count == 0)
                foreach (DataColumn col in series.Columns) table.Columns.Add(col.ColumnName, col.DataType);
            var selected = series.Rows.Cast<DataRow>().Where(r => !target.HasValue || (double)r["Stage"] == target).ToArray();
            if (selected.Length == 0)
                throw new InvalidDataException($"No exact output for {pair.Story} at step {target}.");
            foreach (var row in selected)
                table.Rows.Add([pair.Story, string.Join(", ", pair.A), string.Join(", ", pair.B), pair.CastStep, .. row.ItemArray]);
        }
        if (!target.HasValue) return table;
        table.TableName += $" • trial offsets up positive, blocks of {blockSize}, rounded to {increment} mm • review only";
        table.Columns.Add("Block", typeof(int));
        foreach (var key in new[] { "Up A mm", "Up B mm", "Remaining A mm", "Remaining B mm", "Remaining A − B mm" })
            table.Columns.Add(key, typeof(double));
        int number = 0;
        foreach (var block in table.Rows.Cast<DataRow>().Chunk(blockSize))
        {
            number++;
            double Offset(string key) => increment * Math.Round(block.Average(r => (double)r[key]) / increment,
                MidpointRounding.AwayFromZero);
            double a = Offset("Timed A"), b = Offset("Timed B");
            if (!double.IsFinite(a) || !double.IsFinite(b)) throw new InvalidDataException("Check movement magnitudes.");
            foreach (var row in block)
            {
                row["Block"] = number;
                row["Up A mm"] = a;
                row["Up B mm"] = b;
                row["Remaining A mm"] = (double)row["Timed A"] - a;
                row["Remaining B mm"] = (double)row["Timed B"] - b;
                row["Remaining A − B mm"] = (double)row["Remaining A mm"] - (double)row["Remaining B mm"];
            }
        }
        return table;
    }
}
