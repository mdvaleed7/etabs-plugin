using System.Data;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using static CSiNET8PluginExample1.GroupedConfinementReview;
namespace CSiNET8PluginExample1;
internal static class GroupCageOptions
{
    internal sealed record Option(string Name,MixedPerimeterReview.Geometry Geometry,int[] Bars,MixedPerimeterReview.Settings Settings);
    internal sealed record Evaluated(Option Option,Member[] Updated);
    internal sealed record Comparison(Evaluated[] Options,DataTable Summary,DataTable Basis,string Html);
    internal static Comparison Build(Member[] members,Group group,Option[] options,DataTable originalActions)
    {
        if(group.Members.Length<2||options.Length is <1 or >12||options.Select(o=>o.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=options.Length||
            options.Any(o=>string.IsNullOrWhiteSpace(o.Name)||o.Name.Any(char.IsControl)||o.Name=="BASELINE"))
            throw new InvalidDataException("Options require unique named reviewed candidates, exact group and maximum twelve alternatives.");
        string[] ids=group.Members.Select(m=>m.Id).ToArray();
        var evaluation=options.Select(o=>new Evaluated(o,ApplyCommonCage(members,ids,group.Signature,o.Geometry,o.Bars,o.Settings,o.Name+" | "+o.Settings.Source,true))).ToArray();
        var table=new DataTable("Common cage geometric option comparison — NOT FOR CONSTRUCTION");
        foreach(string h in new[]{"Option","Member count","Main bars each","Main area mm²","Actual min clear mm","Main cover mm","Hoop dia mm","Hoop planes each","Tie mode","Tie dia mm","Ties per plane each","Total hoops","Total schematic ties","Nominal main length m","Nominal tie centreline m","End max pitch mm","Mid max pitch mm","Reviewed cut mass","Status"})
            table.Columns.Add(h,typeof(object));
        var basis=new DataTable("Common cage option basis and retained actions");basis.Columns.Add("Item");basis.Columns.Add("Review");
        var html=new StringBuilder("<!doctype html><html><meta charset='utf-8'><h1>Independent common cage options — NOT FOR CONSTRUCTION</h1><style>svg{height:450px;max-width:100%}table{border-collapse:collapse}td,th{border:1px solid #aab;padding:3px}</style>");
        void Add(string name,Member[] list)
        {
            var selected=list.Where(m=>ids.Contains(m.Id,StringComparer.Ordinal)).ToArray();var c=selected[0].Cage;
            if(selected.Length!=ids.Length||selected.Select(Signature).Distinct().Count()!=1)throw new InvalidDataException("Common geometry changed during option review.");
            double tieLength=c.Ties.Sum(t=>double.Hypot(c.Points[t.A].X-c.Points[t.B].X,c.Points[t.A].Y-c.Points[t.B].Y));
            table.Rows.Add(name,selected.Length,c.Points.Length,c.Area,c.MinClear,c.MinMainCover,c.Geometry.Hoop,c.Levels.Length,c.TieMode,c.CrossTieDia,c.Ties.Length,selected.Length*c.Levels.Length,
                selected.Length*c.Levels.Length*c.Ties.Length,selected.Length*c.Points.Length*c.Geometry.Height/1000d,selected.Length*c.Levels.Length*tieLength/1000,c.EndSpacing,c.MidSpacing,
                "NOT CHECKED — option comparison not a cut schedule","Geometry only; tie restraint and code/fabrication NOT CHECKED");
            html.Append("<h2>"+WebUtility.HtmlEncode(name)+"</h2>"+MixedPerimeterReview.Svg(c));
            foreach(var m in selected)basis.Rows.Add(name+" | "+m.Id,JsonSerializer.Serialize(new{m.Source,m.Story,m.Material,m.Axes,Cage=m.Cage.Geometry,m.Cage.CrossTieDia,m.Cage.TieMode,Signature=Signature(m)}));
        }
        Add("BASELINE",group.Members);
        foreach(var e in evaluation)Add(e.Option.Name,e.Updated);
        basis.Rows.Add("Source group",group.Id+" | "+group.Signature+" | "+string.Join(", ",ids));
        foreach(var o in options)basis.Rows.Add("Reviewed option "+o.Name,JsonSerializer.Serialize(o));
        foreach(DataRow a in originalActions.Rows)
            if(ids.Contains(Convert.ToString(a["Member"])??"",StringComparer.Ordinal))basis.Rows.Add("Original concurrent action (unchanged)",string.Join(" | ",a.ItemArray.Select(x=>Convert.ToString(x,CultureInfo.InvariantCulture))));
        basis.Rows.Add("Scope","Baseline retained. Candidates independently rebuilt from same original compatible group; selecting one option does not apply others. Nominal tie straight centreline/quantity only; no hook geometry, lateral restraint, confinement/code capacity or fabrication approval. Re-review member-specific actions and all cut lengths after adoption.");
        using var writer=new StringWriter(html,CultureInfo.InvariantCulture);
        foreach(var t in new[]{table,basis})ScheduleExport.WriteReportTable(writer,t.TableName,ScheduleExport.Rows(t),"Geometry and source evidence only.");
        return new(evaluation,table,basis,html.Append("</html>").ToString());
    }
}
