using ETABSv1;

namespace CSiNET8PluginExample1;

/// <summary>Checks the analysis results of the open model with <see cref="OutputChecklist"/>. Reads only.</summary>
internal sealed class OutputChecklistForm : ChecklistForm
{
    private readonly Dictionary<string, ComboBox> picks = [];

    internal OutputChecklistForm(cSapModel model) : base(model, "Output checklist",
        "IS 1893 (Part 1):2016 with Amendments 1 and 2, the limits of IS 16700:2023 on periods, drift and least base shear, and those agreed in the project setup. It does not replace member design or the tall building checks.",
        "Limits are from IS 1893:2016, IS 16700:2023 or the project setup; this does not replace member design.")
    {
        string[] cases = [], combos = [], storeys = [];
        if (model != null) try { (cases, combos, storeys) = OutputChecklist.Lists(model); } catch (Exception ex) { Clear(ex.Message); }
        // A case is picked only when its name is one of the usual ones; otherwise the engineer chooses.
        void Pick(string label, string[] names, params string[] usual)
        {
            var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 100, AccessibleName = label };
            box.Items.Add(""); box.Items.AddRange(names);
            box.SelectedItem = usual.Select(u => names.FirstOrDefault(n => n.Equals(u, StringComparison.OrdinalIgnoreCase))).FirstOrDefault(n => n != null) ?? "";
            box.SelectedIndexChanged += (_, _) => Clear("Press Check model.");
            picks.Add(label, box);
            Bar.Controls.AddRange([Caption(label), box]);
        }
        Bar.SetFlowBreak(Bar.Controls[^1], true);
        Pick("Gravity", combos, "101", "101-SLS"); Pick("Modal", cases, "Modal");
        Pick("Spectrum X", cases, "SPECX", "SPEC X", "SPEC-X", "RSX"); Pick("Spectrum Y", cases, "SPECY", "SPEC Y", "SPEC-Y", "RSY"); Pick("Terrace", storeys);
        if (storeys.Length > 0) picks["Terrace"].SelectedItem = storeys.FirstOrDefault(s => s.Equals("Terrace", StringComparison.OrdinalIgnoreCase)) ?? storeys[0];
        Bar.SetFlowBreak(Bar.Controls[^1], true);
        Pick("Static EQ X", cases, "EQX"); Pick("Static EQ Y", cases, "EQY"); Pick("Wind X", cases, "WX", "WLX"); Pick("Wind Y", cases, "WY", "WLY");
        UiTheme.Apply(this);
    }

    protected override string Chosen => string.Join("; ", picks.Select(p => $"{p.Key}: {(p.Value.Text == "" ? "none" : p.Value.Text)}"));

    protected override InputChecklist.Row[] Check(ProjectSetup setup, bool uls)
    {
        string P(string label) => picks[label].Text;
        return OutputChecklist.Compare(setup, OutputChecklist.Read(Model, new(P("Gravity"), P("Modal"), P("Spectrum X"), P("Spectrum Y"), P("Static EQ X"), P("Static EQ Y"), P("Wind X"), P("Wind Y"), P("Terrace"))), uls);
    }
}
