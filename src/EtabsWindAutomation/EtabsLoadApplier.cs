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

    private void CheckTarget(string file)
    {
        if (!Path.IsPathFullyQualified(file) || file != _sapModel.GetModelFilename(true) ||
            _sapModel.GetModelIsLocked() || _sapModel.GetPresentUnits() != eUnits.kN_m_C)
            throw new InvalidOperationException("Use the same saved, unlocked model in kN_m_C units.");
    }

    private void ReserveNames(IEnumerable<string> requested)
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

    internal void ApplyStudio(string file, double windBase, WindReturnPeriodResult.Pattern[] patterns, LoadCombinationRule[] combinations)
    {
        CheckTarget(file);
        ReserveNames(patterns.Select(p => p.Name).Concat(combinations.Select(c => c.Name)));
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
                    {
                        double[] values = [pattern.GlobalX ? force : 0, pattern.GlobalX ? 0 : force, 0, 0, 0, 0];
                        EtabsApi.Check(_sapModel.PointObj.SetLoadForce(id, pattern.Name, ref values, false, "Global", eItemType.Objects),
                            $"Assign {pattern.Name} on {row.StoryName}, joint {id}");
                        int nRead = 0;
                        string[] pts = [], pats = [], csys = [];
                        int[] steps = [];
                        double[] f1 = [], f2 = [], f3 = [], m1 = [], m2 = [], m3 = [];
                        EtabsApi.Check(_sapModel.PointObj.GetLoadForce(id, ref nRead, ref pts, ref pats, ref steps, ref csys,
                            ref f1, ref f2, ref f3, ref m1, ref m2, ref m3, eItemType.Objects),
                            $"Read back {pattern.Name} on {row.StoryName}, joint {id}");
                        int idx = Array.FindIndex(pats ?? [], p => string.Equals(p, pattern.Name, StringComparison.OrdinalIgnoreCase));
                        if (idx < 0 || idx >= nRead || !string.Equals(csys[idx], "Global", StringComparison.OrdinalIgnoreCase) ||
                            Math.Abs(f1[idx] - values[0]) > 1e-6 * Math.Max(1.0, Math.Abs(values[0])) ||
                            Math.Abs(f2[idx] - values[1]) > 1e-6 * Math.Max(1.0, Math.Abs(values[1])))
                            throw new InvalidOperationException($"Wind force readback mismatch on {row.StoryName}, joint {id}, pattern {pattern.Name}.");
                    }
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

