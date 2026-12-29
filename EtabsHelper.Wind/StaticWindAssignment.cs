using System.Data;
using ETABSv1;

namespace CSiNET8PluginExample1;

internal static class StaticWindAssignment
{
    internal static int Apply(cSapModel model, string file, eUnits units, DataTable preview, string prefix)
    {
        var scale = GravityUnits.From(units);
        void CheckModel()
        {
            if (string.IsNullOrWhiteSpace(file) || !Path.IsPathFullyQualified(file) || file != model.GetModelFilename(true)
                || model.GetModelIsLocked() || units != model.GetPresentUnits())
                throw new InvalidOperationException("Use the same saved, unlocked model and units as the preview.");
        }
        CheckModel();
        var joints = new Dictionary<string, (double X, double Y)>(StringComparer.OrdinalIgnoreCase);
        int n = 0;
        string[] names = [];
        foreach (DataRow row in preview.Rows)
        {
            string level = (string)row["Storey"];
            if (model.PointObj.GetNameListOnStory(level, ref n, ref names) != 0 || n < 1 || names.Length != n)
                throw new InvalidOperationException($"Cannot verify the joints on {level}.");
            double x = (double)row[prefix + "X kN per joint"] / scale.Kilonewtons;
            double y = (double)row[prefix + "Y kN per joint"] / scale.Kilonewtons;
            if (!double.IsFinite(x + y) || x <= 0 || y <= 0)
                throw new InvalidDataException($"Check wind forces on {level}.");
            foreach (string id in ((string)row["Joints"]).Split(',', StringSplitOptions.TrimEntries))
            {
                double a = 0, b = 0, z = 0;
                if (!names.Contains(id) || !joints.TryAdd(id, (x, y)) ||
                    model.PointObj.GetCoordCartesian(id, ref a, ref b, ref z, "Global") != 0 ||
                    !double.IsFinite(z) || Math.Abs(z * scale.Metres - (double)row["Level m"]) > .001)
                    throw new InvalidOperationException($"Check joint {id} and the level of {level}. No changes made.");
            }
        }
        var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Reserve(int code)
        {
            if (code != 0 || n < 0 || n > 0 && names?.Length != n)
                throw new InvalidOperationException("Unable to verify ETABS names.");
            if (n > 0) reserved.UnionWith(names);
        }
        Reserve(model.LoadPatterns.GetNameList(ref n, ref names));
        Reserve(model.LoadCases.GetNameList(ref n, ref names));
        Reserve(model.RespCombo.GetNameList(ref n, ref names));
        string[] patterns = [prefix + "X", prefix + "Y"];
        if (joints.Count == 0 || patterns.Any(reserved.Contains))
            throw new InvalidOperationException("Use fresh names and at least one receiving joint. No changes made.");

        int verified = 0;
        foreach (string pattern in patterns)
        {
            void Require(bool ok, string what)
            {
                if (!ok) throw new InvalidOperationException($"{pattern} failed at {what}. {verified} joint loads verified. Inspect partial assignments before retrying.");
            }
            CheckModel();
            Require(model.LoadPatterns.Add(pattern, eLoadPatternType.Wind, 0, true) == 0, "creation");
            eLoadPatternType kind = default;
            double weight = double.NaN;
            string[] types = [];
            double[] factors = [];
            Require(model.LoadPatterns.GetLoadType(pattern, ref kind) == 0 && kind == eLoadPatternType.Wind &&
                model.LoadPatterns.GetSelfWTMultiplier(pattern, ref weight) == 0 && weight == 0 &&
                model.LoadCases.StaticLinear.GetLoads(pattern, ref n, ref types, ref names, ref factors) == 0 &&
                n == 1 && types[0] == "Load" && names[0] == pattern && factors[0] == 1, "case readback");
            foreach (var (id, f) in joints)
            {
                CheckModel();
                double fx = pattern == patterns[0] ? f.X : 0, fy = pattern == patterns[1] ? f.Y : 0;
                double[] vector = [fx, fy, 0, 0, 0, 0];
                Require(model.PointObj.SetLoadForce(id, pattern, ref vector, false, "Global", eItemType.Objects) == 0, id);
                string[] points = [], systems = [];
                int[] steps = [];
                double[] x = [], y = [], z = [], mx = [], my = [], mz = [];
                Require(model.PointObj.GetLoadForce(id, ref n, ref points, ref names, ref steps, ref systems,
                    ref x, ref y, ref z, ref mx, ref my, ref mz, eItemType.Objects) == 0 &&
                    n > 0 && new Array[] { points, names, systems, x, y, z, mx, my, mz }.All(v => v.Length == n) &&
                    names.Count(s => s == pattern) == 1, id);
                int i = Array.IndexOf(names, pattern);
                Require(points[i] == id && systems[i].Equals("Global", StringComparison.OrdinalIgnoreCase) &&
                    Math.Abs(x[i] - fx) <= 1e-8 * Math.Max(1, fx) && Math.Abs(y[i] - fy) <= 1e-8 * Math.Max(1, fy) &&
                    z[i] == 0 && mx[i] == 0 && my[i] == 0 && mz[i] == 0, id);
                verified++;
            }
        }
        CheckModel();
        return verified;
    }
}
