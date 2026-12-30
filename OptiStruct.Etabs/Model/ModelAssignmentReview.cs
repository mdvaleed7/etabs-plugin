using ETABSv1;
using System.Data;

namespace CSiNET8PluginExample1;

internal static class ModelAssignmentReview
{
    internal static DataTable NamedMassEvidence(cSapModel model)
    {
        var t=EccentricityWriteForm.ReadTable(model,"Mass Source Definition");int p=Array.IndexOf(t.Fields,"LoadPattern");
        if(p<0)throw new InvalidDataException("Missing mass pattern field.");
        var weights=new Dictionary<string,double>(StringComparer.OrdinalIgnoreCase);
        foreach(string name in t.Rows.Select(r=>r[p]).Where(s=>s.Length>0).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            double self=double.NaN;ModelWriteGuard.Check(model.LoadPatterns.GetSelfWTMultiplier(name,ref self),"Read self weight "+name);
            weights.Add(name,self);
        }
        return NamedMassReview.Review(t.Fields,t.Rows,weights);
    }
    private static readonly string[] frame = ["A","As2","As3","J","I22","I33","Mass","Weight"];
    private static readonly string[] shell = ["F11","F22","F12","M11","M22","M12","V13","V23","Mass","Weight"];
    /// <summary>Section times object factors for every frame and shell, in ETABS order.</summary>
    internal static IReadOnlyList<TallAuditMath.ModReview> EffectiveFactors(cSapModel model)
    {
        var raw = Modifiers(model);
        var rows = raw.AsEnumerable().Select(r => {
            string Text(string field) => Convert.ToString(r[field]) ?? "";
            string scope = Text("Scope");
            return new TallAuditMath.ModRow(scope,Text("Name"),Text("Section"),Text("Auto select"),Text("Read notes"),
                (scope.StartsWith("Frame",StringComparison.Ordinal) ? frame : shell).Select(f=>TallLiveEvidence.Parse(r[f])).ToArray());
        });
        return TallAuditMath.Effective(rows);
    }
    internal static DataTable EffectiveModifiers(cSapModel model)
    {
        var result = new DataTable("Effective modifier review");
        foreach (string name in new[] {"Scope","Object","Status","Section x object factors","Review"}) result.Columns.Add(name);
        foreach (var row in EffectiveFactors(model))
            result.Rows.Add(row.Scope,row.Name,row.Status,row.Effective == null ? "" :
                string.Join("; ",(row.Scope=="Frame object"?frame:shell).Zip(row.Effective,(k,v)=>$"{k}={v:G8}")),row.Note);
        return result;
    }

    internal static (bool Elements, bool Added, bool Loads, List<TallAuditMath.MassTerm> Terms) ReadMassInputs(cSapModel model)
    {
        bool elements = false, added = false, loads = false;
        int count = 0;
        string[] names = [];
        double[] factors = [];
        if (model.PropMaterial.GetMassSource_1(ref elements, ref added, ref loads, ref count, ref names, ref factors) != 0)
            throw new InvalidDataException("NOT CHECKED: mass-source flags or terms unavailable.");
        SetupReviewMath.NormalizeMassRoster(count, ref names, ref factors);
        List<TallAuditMath.MassTerm> terms = [];
        for (int i = 0; i < count; i++)
        {
            double selfWeight = double.NaN;
            if (model.LoadPatterns.GetSelfWTMultiplier(names[i], ref selfWeight) != 0)
                throw new InvalidDataException($"NOT CHECKED: cannot read self-weight of {names[i]}.");
            terms.Add(new(names[i], factors[i], selfWeight));
        }
        return (elements, added, loads, terms);
    }

    internal static DataTable MassEvidence(cSapModel model)
    {
        var table = Review(model, "Mass-source self-weight review");
        foreach (string c in new[] { "Pattern", "Mass factor", "Self-weight multiplier", "Evidence" }) table.Columns.Add(c);
        var (elements, added, loads, terms) = ReadMassInputs(model);
        var review = TallAuditMath.ReviewMass(elements, added, loads, terms);
        table.Rows.Add("(unnamed API source)", "", "", review.Valid
            ? $"Elements={elements}; added={added}; loads={loads}. {review.Message}"
            : "NOT CHECKED: " + review.Message);
        foreach (var term in terms)
            table.Rows.Add(term.Pattern, term.Factor, term.SelfWeightMultiplier,
                !review.Valid ? "NOT CHECKED: invalid source" :
                review.PossibleDoubleCount && term.Factor > 0 && term.SelfWeightMultiplier > 0
                    ? "REVIEW: possible overlap" : "Observed term only");
        table.Rows.Add("(scope)", "", "", "Named source and case association, total mass and joint mass distribution require separate verification.");
        return table;
    }

    private static DataTable Review(cSapModel model, string title)
    {
        var table = new DataTable(title);
        table.ExtendedProperties["model"] = Path.GetFileName(model.GetModelFilename());
        table.ExtendedProperties["units"] = model.GetPresentUnits().ToString();
        return table;
    }

    internal static DataTable Mass(cSapModel model)
    {
        // GetMassSource_1 has no source name. Prefer the named source tables when available.
        int count = 0;
        string[] keys = [], names = [];
        int[] types = [];
        int code = model.DatabaseTables.GetAvailableTables(ref count, ref keys, ref names, ref types);
        if (code != 0 || count < 0 || (keys?.Length ?? 0) < count || (names?.Length ?? 0) < count)
            throw new InvalidOperationException($"Cannot list mass source tables (ETABS code {code}).");

        var data = Review(model, "Mass sources");
        data.Columns.Add("ETABS table");
        for (int i = 0; i < count; i++)
        {
            string title = $"{keys[i]} {names[i]}".Replace(" ", "");
            if (!title.Contains("MassSource", StringComparison.OrdinalIgnoreCase)) continue;
            var source = ModelTablesTab.Read(model, keys[i]);
            foreach (DataColumn field in source.Columns)
                if (!data.Columns.Contains(field.ColumnName)) data.Columns.Add(field.ColumnName);
            foreach (DataRow item in source.Rows)
            {
                var row = data.NewRow();
                row["ETABS table"] = keys[i];
                foreach (DataColumn field in source.Columns) row[field.ColumnName] = item[field];
                data.Rows.Add(row);
            }
        }
        if (data.Rows.Count > 0) return data;

        var (elements, added, loads, terms) = ReadMassInputs(model);
        var review = TallAuditMath.ReviewMass(elements, added, loads, terms);
        if (!review.Valid) throw new InvalidDataException("NOT CHECKED: " + review.Message);
        data = Review(model, "Mass source (single API result, name unavailable)");
        foreach (string column in new[] { "Scope", "Elements", "Added mass", "Include loads", "Pattern" })
            data.Columns.Add(column);
        data.Columns.Add("Factor", typeof(double));
        const string scope = "Single unnamed API result";
        if (terms.Count == 0) data.Rows.Add(scope, elements, added, loads, "");
        foreach (var term in terms)
            data.Rows.Add(scope, elements, added, loads, term.Pattern, term.Factor);
        return data;
    }

    private delegate int ReadModifiers(string name, ref double[] values);

    internal static DataTable Modifiers(cSapModel model)
    {
        var data = Review(model, "Object and section modifiers (unitless, shown separately)");
        string[] frame = ["A", "As2", "As3", "J", "I22", "I33", "Mass", "Weight"];
        string[] shell = ["F11", "F22", "F12", "M11", "M22", "M12", "V13", "V23", "Mass", "Weight"];
        foreach (string column in new[] { "Scope", "Name", "Story", "Label", "Section", "Auto select", "Read notes" })
            data.Columns.Add(column);
        foreach (string field in frame.Union(shell)) data.Columns.Add(field, typeof(double));

        var frames = model.FrameObj;
        var areas = model.AreaObj;
        var frameSections = model.PropFrame;
        var areaSections = model.PropArea;
        AddGroup(true, false, frames.GetModifiers);
        AddGroup(false, false, areas.GetModifiers);
        AddGroup(true, true, frameSections.GetModifiers);
        AddGroup(false, true, areaSections.GetModifiers);
        return data;

        void AddGroup(bool isFrame, bool isSection, ReadModifiers read)
        {
            string scope = (isFrame ? "Frame" : "Shell") + (isSection ? " section" : " object");
            string[] fields = isFrame ? frame : shell;
            int count = 0;
            string[] names = [];
            int code = (isFrame, isSection) switch
            {
                (true, false) => frames.GetNameList(ref count, ref names),
                (false, false) => areas.GetNameList(ref count, ref names),
                (true, true) => frameSections.GetNameList(ref count, ref names),
                (false, true) => areaSections.GetNameList(ref count, ref names)
            };
            if (code != 0 || count < 0 || (count > 0 && names?.Length != count))
                throw new InvalidOperationException($"Cannot list {scope} names (ETABS code {code}).");
            var knownFrames = isFrame && !isSection ? BulkRead.Frames(model) : null; var knownAreas = !isFrame && !isSection ? BulkRead.Areas(model) : null;
            for (int i = 0; i < count; i++)
            {
                string name = names[i], label = "", story = "", section = "", auto = "", notes = "";
                if (string.IsNullOrWhiteSpace(name)) throw new InvalidOperationException($"Missing {scope} name.");
                if (!isSection)
                {
                    var f = knownFrames?.GetValueOrDefault(name); var a = knownAreas?.GetValueOrDefault(name);
                    if (f != null || a != null) (code, label, story) = (0, f?.Label ?? a!.Label, f?.Story ?? a!.Story);
                    else code = isFrame ? frames.GetLabelFromName(name, ref label, ref story)
                                   : areas.GetLabelFromName(name, ref label, ref story);
                    if (code != 0) { label = story = ""; notes += $"Label/story unavailable ({code}). "; }
                    if (f?.Section != null) (code, section) = (0, f.Section);
                    else code = isFrame ? frames.GetSection(name, ref section, ref auto)
                                   : areas.GetProperty(name, ref section);
                    if (code != 0) { section = auto = ""; notes += $"Section unavailable ({code}). "; }
                }
                var row = data.Rows.Add(scope, name, story, label, section, auto, notes);
                double[] values = [];
                code = read(name, ref values);
                if (code != 0 || values?.Length != fields.Length || !values.All(double.IsFinite))
                {
                    row["Read notes"] = notes + $"Modifiers unavailable (ETABS code {code}, expected {fields.Length} finite values).";
                    continue;
                }
                for (int j = 0; j < fields.Length; j++) row[fields[j]] = values[j];
            }
        }
    }
}
