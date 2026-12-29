using System.Data;
using System.Globalization;
using ETABSv1;
namespace CSiNET8PluginExample1;
internal sealed partial class SetupReviewForm
{
    private Dictionary<string,double> ReadMassPatterns()
    {
        int n=0;string[] names=[];
        Check(_model.LoadPatterns.GetNameList(ref n,ref names),"List exact load patterns");
        Require(n>0&&names?.Length==n&&names.All(p=>!string.IsNullOrWhiteSpace(p))&&names.Distinct(StringComparer.OrdinalIgnoreCase).Count()==n,"Incomplete pattern roster.");
        var result=new Dictionary<string,double>(StringComparer.Ordinal);
        foreach(string p in names??[])
        {
            double sw=double.NaN;Check(_model.LoadPatterns.GetSelfWTMultiplier(p,ref sw),"Self-weight multiplier "+p);
            Require(double.IsFinite(sw),"Unknown self-weight for "+p);
            result.Add(p,sw);
        }
        return result;
    }
    private (NamedMassPlanning.Definition[] Definitions,Dictionary<string,double> Patterns) ReadNamedMass()
    {
        var patterns=ReadMassPatterns();
        // The display table can omit both ratio columns. Use the complete editable schema
        // and validate the original flags and terms before constructing a plan.
        const string key="Mass Source Definition";
        var native=EccentricityWriteForm.ReadTable(_model,key);
        NamedMassReview.Review(native.Fields,native.Rows,patterns);
        var data=new DataTable();
        data.Columns.Add("ETABS table");
        foreach(string field in native.Fields)data.Columns.Add(field);
        foreach(var row in NamedMassReview.ExpandOptions(native.Fields,native.Rows))
            data.Rows.Add(new[]{key}.Concat(row).ToArray());
        var defs=NamedMassPlanning.Read(data,patterns);
        return (defs,patterns);
    }
    private DataTable NamedMassRegister(string title,IEnumerable<(string Phase,NamedMassPlanning.Definition Definition)> rows)
    {
        var t=Table(title,"Phase","Name","Default","Element mass","Added mass","Load mass","Pattern","Factor","Pattern self weight","Native options (observed; preserved)","Source digest","Source","Review");
        foreach(var (phase,d) in rows)
        {
            string note=NamedMassPlanning.Review(d,false),hash=NamedMassPlanning.Digest(d);
            if(d.Terms.Length==0)t.Rows.Add(phase,d.Name,d.Default,d.Elements,d.Added,d.Loads,null,null,null,d.NativeOptions,hash,d.Evidence,note);
            foreach(var term in d.Terms)t.Rows.Add(phase,d.Name,d.Default,d.Elements,d.Added,d.Loads,term.Pattern,term.Factor,term.SelfWeight,d.NativeOptions,hash,d.Evidence,note);
        }
        return t;
    }
    private void NamedMassPlans()
    {
        _note.Text="Multiple named mass-source definitions: review existing default, flags and load factors; plan an edit or new named copy. Source tables must resolve explicitly. Plans export only; no named setter or native write.";
        var source=Choice("Original source",[],-1);var proposed=Field("Proposed name",new TextBox{Width=130});
        var mode=Choice("Action",["Edit existing","Create named copy"]);
        NextLine();
        var element=Toggle("Element mass");var added=Toggle("Added mass");var loads=Toggle("Load mass");var makeDefault=Toggle("Default");
        var terms=Field("Exact pattern=factor; …",new TextBox{Width=370});var reason=Field("Review basis",new TextBox{Width=240});
        NamedMassPlanning.Definition[]? baseline=null;
        void Fill()
        {
            var d=baseline?.SingleOrDefault(v=>v.Name==source.Text);
            if(d==null)return;proposed.Text=d.Name;element.Checked=d.Elements;added.Checked=d.Added;loads.Checked=d.Loads;makeDefault.Checked=d.Default;
            terms.Text=string.Join("; ",d.Terms.Select(t=>$"{t.Pattern}={t.Factor.ToString("R",CultureInfo.InvariantCulture)}"));
        }
        source.SelectionChangeCommitted+=(_,_)=>Fill();
        NextLine();
        Command("View raw named mass tables",()=>Present(ModelAssignmentReview.Mass(_model),"Raw native tables only; unavailable source identity is NOT CHECKED."));
        Command("Read named source roster",()=>{
            baseline=null;Snapshot();
            var capture=ReadNamedMass();CheckSnapshot();
            baseline=capture.Definitions;
            source.Items.Clear();source.Items.AddRange(baseline.Select(d=>d.Name).ToArray());source.SelectedIndex=0;
            Fill();Present(NamedMassRegister("Named source roster",baseline.Select(d=>("CURRENT",d))),$"{baseline.Length} exact named source definitions. Review default and self-weight overlap.");
        });
        Command("Preview named edit/copy",()=>{
            Require(baseline!=null,"Read exact named definitions first.");CheckSnapshot();
            var current=ReadNamedMass();CheckSnapshot();
            Require(baseline!.Select(NamedMassPlanning.Digest).Order().SequenceEqual(current.Definitions.Select(NamedMassPlanning.Digest).Order()),"Named source roster changed; reload.");
            Require(!string.IsNullOrWhiteSpace(reason.Text),"Enter review basis.");
            var definition=new NamedMassPlanning.Definition(NameOf(proposed),makeDefault.Checked,element.Checked,added.Checked,loads.Checked,
                NamedMassPlanning.ParseTerms(terms.Text,current.Patterns),reason.Text.Trim()+" | "+_file+" | "+_units);
            var plan=NamedMassPlanning.Plan(current.Definitions,source.Text,definition,mode.SelectedIndex==1);
            var rows=plan.Before.Select(d=>("CURRENT",d)).Concat(plan.After.Select(d=>("PROPOSED",d)));
            Present(NamedMassRegister(plan.Action,rows),"Export reviewed plan and implement manually in ETABS; assembled mass and modal source assignment remain NOT CHECKED.");
        });
    }
}
