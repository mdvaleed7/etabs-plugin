using System.Data;
using ETABSv1;

namespace CSiNET8PluginExample1;

internal sealed partial class SetupReviewForm
{
    private const string SpectrumTable = "Functions - Response Spectrum - User Defined";

    private string[] ReadUserFunctions(bool requireWritable)
    {
        var db = _model.DatabaseTables;
        int n = 0, version = 0;
        string[] keys = [], labels = [], fields = [], notes = [], units = [], requested = [], data = [];
        int[] modes = [];
        bool[] empty = [], editable = [];
        if (requireWritable)
        {
            Check(db.GetAllTables(ref n, ref keys, ref labels, ref modes, ref empty), "List ETABS tables");
            int index = Array.IndexOf(keys, SpectrumTable);
            Require(keys.Length == n && modes.Length == n && index >= 0 && modes[index] == 2,
                "No supported editable user spectrum table. Use the text export.");
            Check(db.GetAllFieldsInTable(SpectrumTable, ref version, ref n, ref fields, ref labels,
                ref notes, ref units, ref editable), "Check spectrum columns");
            SetupReviewMath.CheckSpectrumLayout(version, fields, 0, []);
            Require(n == fields.Length && editable.Length == n && editable.All(x => x) && units.Length == n &&
                units[1]?.Trim().ToLowerInvariant() is "sec" or "s" &&
                (units[2] ?? "").Trim().ToLowerInvariant() is "" or "unitless" or "none" or "-",
                "The spectrum columns or units differ from the ETABS 24 layout. Use the text export.");
        }
        int rows = 0;
        fields = [];
        using var selection = new KeepSelection(_model);
        Check(db.GetTableForDisplayArray(SpectrumTable, ref requested, "All", ref version,
            ref fields, ref rows, ref data), "Read user spectra");
        if (rows == 0 && (data == null || data.All(string.IsNullOrWhiteSpace))) data = [];
        SetupReviewMath.CheckSpectrumLayout(version, fields, rows, data);
        return data;
    }

    private void CheckUnusedFunction(string name)
    {
        int n = 0;
        string[] names = [];
        Check(_model.Func.GetNameList(ref n, ref names, 0), "List ETABS functions");
        Require(n == 0 || n > 0 && names?.Length == n && !names.Contains(name, StringComparer.OrdinalIgnoreCase),
            $"The name '{name}' is already in use or the function list is incomplete.");
    }

    private static double? FunctionDamping(string[] data, string name)
    {
        for (int i = 0; i < data.Length; i += 5)
            if (name.Equals(data[i], StringComparison.OrdinalIgnoreCase))
                return double.TryParse(data[i + 3], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out double damping) && double.IsFinite(damping)
                    ? damping : throw new InvalidDataException($"Invalid damping for {name}.");
        return null;
    }

    private void CompareFunction(string name, SiteClass soil)
    {
        var curve = new LoadCaseCreator(_model).ReadSpectrum(name);
        var damping = FunctionDamping(ReadUserFunctions(false), name);
        var t = Table($"Response function • {name} vs {soil} at 5%", "Period (s)", "ETABS value", "Expected Sa/g", "Difference");
        for (int i = 0; i < curve.Periods.Length; i++)
        {
            double expected = SeismicHelper.ResponseOrdinate(soil, curve.Periods[i]);
            t.Rows.Add(curve.Periods[i], curve.Values[i], expected, curve.Values[i] - expected);
        }
        bool match = SeismicHelper.MatchesSpectrum(soil, curve.Periods, curve.Values);
        string note = damping == null ? "Check damping in the source definition." :
            $"User function damping {damping:P3}." + (Near(damping.Value, .05) ? "" : " Review the damping mismatch.");
        Present(t, (match ? "Ordinates match the selected curve within tolerance. " : "Ordinates differ or coverage is incomplete. ") + note);
    }

    private void PreviewFunction(string name, SiteClass soil)
    {
        PreviewCurve(name,soil.ToString(),SeismicHelper.GetIS1893_2016_Spectrum(soil));
    }

    private void PreviewCurve(string name,string basis,(double[] Periods,double[] SaOverG) expected)
    {
        Snapshot();
        var source=ReportSource.Read(_model);
        ModelWriteGuard.Model(_model,source);
        CheckUnusedFunction(name);
        string[] before = ReadUserFunctions(true);
        string[] proposed = SetupReviewMath.AppendSpectrum(before, name, expected);
        int added = (proposed.Length - before.Length) / 5;
        var t = Table($"New dimensionless spectrum • {basis}", "Function", "Period (s)", "Sa/g", "Damping ratio");
        for (int i = before.Length; i < proposed.Length; i += 5)
            t.Rows.Add(name, proposed[i + 1], proposed[i + 2], proposed[i + 3]);
        Present(t, $"Append {added} points for {name} at 5% damping. Keep {before.Length / 5} existing rows. " +
            "ETABS commits or cancels the shared table edit queue. Proceed only with no pending edits in any other tool.",
            ()=>{
                Require(ReportSource.Read(_model)==source,"Model changed after preview.");
                ImportFunction(name,expected,before,proposed);
            });
    }

    private void ImportFunction(string name, (double[] Periods,double[] SaOverG) expected, string[] before, string[] proposed)
    {
        CheckUnusedFunction(name);
        Require(before.SequenceEqual(ReadUserFunctions(true)), "Spectrum definitions changed since preview.");
        var db = _model.DatabaseTables;
        int version = 0, count = 0;
        string[] fields = [], data = [];
        Check(db.GetTableForEditingArray(SpectrumTable, "All", ref version, ref fields, ref count, ref data),
            "Open spectrum table for editing");
        bool applied = false;
        int fatal = 0, errors = 0, warnings = 0, details = 0;
        string log = "";
        try
        {
            if (count == 0 && (data == null || data.All(string.IsNullOrWhiteSpace))) data = [];
            SetupReviewMath.CheckSpectrumLayout(version, fields, count, data);
            Require(before.SequenceEqual(data), "The editing table differs from the preview. No import was submitted.");
            CheckSnapshot();
            Require(!_model.GetModelIsLocked(), "The model is locked.");
            var values = proposed.ToArray();
            Check(db.SetTableForEditingArray(SpectrumTable, ref version, ref fields, values.Length / 5, ref values),
                "Stage user spectrum");
            Check(db.ApplyEditedTables(true, ref fatal, ref errors, ref warnings, ref details, ref log), "Import user spectrum");
            applied = true;
        }
        finally
        {
            if (!applied) Check(db.CancelTableEditing(), "Cancel spectrum table editing");
        }
        Require(fatal == 0 && errors == 0, $"ETABS import reported {fatal} fatal and {errors} other errors. {log}");
        SetupReviewMath.CheckOriginalSpectra(before, ReadUserFunctions(false), name, (proposed.Length - before.Length) / 5);
        var actual = new LoadCaseCreator(_model).ReadSpectrum(name);
        Require(Same(actual.Periods, expected.Periods) && Same(actual.Values, expected.SaOverG),
            "The new ETABS function differs from the preview. Inspect the stored values.");
        Require(warnings == 0, $"The curve was read back but ETABS issued {warnings} import warnings. {log}");
        _status.Text = $"Verified {actual.Periods.Length} points, 5% damping and the existing user spectrum rows. Review {name} before creating cases.";
    }
}
