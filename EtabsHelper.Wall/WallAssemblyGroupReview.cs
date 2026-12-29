using System.Data;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using static CSiNET8PluginExample1.GroupedConfinementReview;
namespace CSiNET8PluginExample1;
internal static class WallAssemblyGroupReview
{
    internal sealed record WallMember(string Id,string Story,string Material,string Axes,string Revision,WallWebReview.Result Wall);
    internal sealed record Assembly(string Id,string Signature,WallMember[] Members);
    internal sealed record Result(Assembly[] Groups,DataTable Register,DataTable Actions,DataTable Envelope,DataTable Quantities,DataTable Basis);
    private static InvalidDataException Bad(string s)=>new("Wall assembly grouping NOT CHECKED: "+s);
    private static bool V(string s)=>!string.IsNullOrWhiteSpace(s)&&!s.Any(char.IsControl);
    internal static string Signature(WallMember m)
    {
        var w=m.Wall;var input=w.Inputs with{VerticalCut=new(null,""),HorizontalCut=new(null,""),Source=""};
        string Cage(MixedPerimeterReview.Result c)=>GroupedConfinementReview.Signature(new(c.Geometry.Mark,m.Story,m.Material,m.Axes,m.Revision,c));
        string Density(MixedPerimeterReview.Result c)=>Convert.ToString(c.Basis.AsEnumerable().Single(x=>x[0].Equals("Density kg/m³"))[1],CultureInfo.InvariantCulture)??"";
        return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new{m.Material,m.Axes,Geometry=w.Geometry with{Mark=""},Web=input,w.WebBars,
            Left=Cage(w.Left),Right=Cage(w.Right),LeftDensity=Density(w.Left),RightDensity=Density(w.Right)})));
    }
    private static string[][] Rows(DataTable t)=>t.AsEnumerable().Select(r=>r.ItemArray.Select(x=>Convert.ToString(x,CultureInfo.InvariantCulture)??"").ToArray()).ToArray();
    public static Result Build(WallMember[] members,Key[] keys,GroupedConfinementReview.Action[] actions,string basis,bool reviewed)
    {
        if(!reviewed||!V(basis)||members.Length is <1 or >50||members.Select(m=>m.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=members.Length||
            members.Any(m=>new[]{m.Id,m.Story,m.Material,m.Axes,m.Revision}.Any(s=>!V(s))||m.Wall.Geometry.Mark!=m.Id))throw Bad("exact reviewed distinct wall assembly identity, source, material and axes required.");
        if(keys.Length>2000||keys.Distinct().Count()!=keys.Length||keys.Any(k=>new[]{k.Case,k.Step,k.Station}.Any(s=>!V(s)))||
            actions.Length>100000||actions.Any(a=>!V(a.Basis)||!a.Vector.All(double.IsFinite))||actions.Select(a=>(a.Member,a.Key)).Distinct().Count()!=actions.Length||
            !actions.Select(a=>(a.Member,a.Key)).ToHashSet().SetEquals(members.SelectMany(m=>keys.Select(k=>(m.Id,k)))))
            throw Bad("complete exact independently supplied member/case/step/station action roster required (blank both for geometry-only).");
        foreach(var m in members)
        {
            var a=m.Wall;var fresh=WallWebReview.Build(a.Geometry,a.Left,a.Right,a.Inputs);
            if(!fresh.WebBars.SequenceEqual(a.WebBars)||!Rows(fresh.Schedule).Select(r=>string.Join("\u001f",r)).SequenceEqual(Rows(a.Schedule).Select(r=>string.Join("\u001f",r))))
                throw Bad("stale web geometry or quantity evidence; rebuild "+m.Id);
        }
        var groups=members.GroupBy(Signature).Select((g,i)=>new Assembly($"W{i+1:D3}",g.Key,g.OrderBy(m=>m.Id,StringComparer.Ordinal).ToArray())).ToArray();
        DataTable T(string name,params string[] h){var t=new DataTable(name);foreach(string c in h)t.Columns.Add(c,typeof(object));return t;}
        var reg=T("Exact compatible whole-wall assembly groups","Group","Member","Story","Length mm","Thickness mm","Height mm","Left width mm","Right width mm","Left bars","Right bars","Web runs","Material","Axes","Signature","Revision");
        var act=T("Original signed full-wall action rows","Group","Member","Case","Step","Station","P kN","V2 kN","V3 kN","T kNm","M2 kNm","M3 kNm","Source");
        var env=T("Independent signed wall extrema and original vectors","Group","Component","Sense","Member","Case","Step","Station","Value","P kN","V2 kN","V3 kN","T kNm","M2 kNm","M3 kNm","Source");
        var qty=T("Full wall member quantities and group subtotals","Group","Member","Zone","Mark","Role","Diameter mm","Count","Nominal centreline mm","Reviewed cut mm","Reviewed length m","Reviewed mass kg","Review basis");
        var b=T("Whole-wall source and review evidence","Item","Value");b.Rows.Add("Overall review",basis);
        b.Rows.Add("Scope","Exact same left/right cages, web arrangement, geometry, material/axes only. Preserve individual cuts and original signed whole-wall concurrent actions. No auto grouping by area or envelope-based re-design. No anchorage, capacity, boundary restraint, splice or fabrication approval.");
        foreach(var g in groups)
        {
            foreach(var m in g.Members)
            {
                var w=m.Wall;var d=w.Geometry;reg.Rows.Add(g.Id,m.Id,m.Story,d.Length,d.Thickness,d.Height,d.Left,d.Right,w.Left.Points.Length,w.Right.Points.Length,w.WebBars.Length,m.Material,m.Axes,g.Signature,m.Revision);
                foreach(DataRow r in w.Basis.Rows)b.Rows.Add(m.Id+" | "+r[0],r[1]);
                foreach(DataRow r in w.Schedule.Rows)if(!r["Zone"].Equals("TOTAL"))qty.Rows.Add(g.Id,m.Id,r["Zone"],r["Mark"],r["Role"],r["Diameter mm"],r["Count"],r["Nominal centreline each mm"],r["Reviewed cut each mm"],r["Reviewed total length m"],r["Reviewed mass kg"],r["Review / cut basis"]);
                foreach(var a in actions.Where(a=>a.Member==m.Id))act.Rows.Add(g.Id,m.Id,a.Key.Case,a.Key.Step,a.Key.Station,a.P,a.V2,a.V3,a.T,a.M2,a.M3,a.Basis);
            }
            var q=qty.AsEnumerable().Where(x=>x["Group"].Equals(g.Id)).ToArray();var known=q.Where(x=>!x.IsNull("Reviewed mass kg")).ToArray();
            double? length=known.Length==0?null:known.Sum(x=>Convert.ToDouble(x["Reviewed length m"])),mass=known.Length==0?null:known.Sum(x=>Convert.ToDouble(x["Reviewed mass kg"]));
            if(length.HasValue&&(!double.IsFinite(length.Value)||!double.IsFinite(mass!.Value)))throw Bad("group quantity overflow.");
            qty.Rows.Add(g.Id,"GROUP SUBTOTAL",null,null,null,null,null,null,null,length,mass,q.Length==known.Length?"All listed cut groups reviewed; no fabrication approval.":$"{q.Length-known.Length} missing cut groups — partial only.");
            var arows=actions.Where(a=>g.Members.Any(m=>m.Id==a.Member)).ToArray();
            if(arows.Length==0){env.Rows.Add(g.Id,null,null,null,null,null,null,null,null,null,null,null,null,null,"NOT CHECKED — geometry only");continue;}
            for(int i=0;i<6;i++)foreach(bool max in new[]{false,true})
            {
                double v=max?arows.Max(a=>a.Vector[i]):arows.Min(a=>a.Vector[i]);
                foreach(var a in arows.Where(a=>a.Vector[i]==v))env.Rows.Add(g.Id,new[]{"P","V2","V3","T","M2","M3"}[i],max?"Max":"Min",a.Member,a.Key.Case,a.Key.Step,a.Key.Station,v,a.P,a.V2,a.V3,a.T,a.M2,a.M3,a.Basis);
            }
        }
        return new(groups,reg,act,env,qty,b);
    }
    internal static void Package(Stream output,Result r)
    {
        using var zip=new ZipArchive(output,ZipArchiveMode.Create,true);var manifest=new List<object>();
        void Bytes(string name,byte[] data){using var dst=zip.CreateEntry(name).Open();dst.Write(data);manifest.Add(new{Name=name,Sha256=Convert.ToHexString(SHA256.HashData(data)),Bytes=data.Length});}
        void Text(string name,string s)=>Bytes(name,Encoding.UTF8.GetBytes(s));
        void Excel(string name,DataTable t,DataTable basis){using var work=new MemoryStream();ScheduleExport.WriteExcel(work,t,basis,Path.GetFileNameWithoutExtension(name));Bytes(name,work.ToArray());}
        var html=new StringBuilder("<!doctype html><html><meta charset='utf-8'><h1>Reviewed whole-wall assembly groups — NOT FOR CONSTRUCTION</h1><style>svg{width:100%;max-height:700px}</style>");
        foreach(var g in r.Groups)
        {
            var w=g.Members[0].Wall;
            html.Append("<h2>"+g.Id+" | "+WebUtility.HtmlEncode(string.Join(", ",g.Members.Select(x=>x.Id)))+"</h2>"+WallWebReview.Svg(w));
            Text(g.Id+"-section-elevation.svg",WallWebReview.Svg(w));Text(g.Id+"-section-elevation.dxf",WallWebReview.Dxf(w));
        }
        using var writer=new StringWriter(html,CultureInfo.InvariantCulture);
        foreach(var t in new[]{r.Register,r.Actions,r.Envelope,r.Quantities,r.Basis})ScheduleExport.WriteReportTable(writer,t.TableName,ScheduleExport.Rows(t),"Geometry and explicitly reviewed source evidence only.");
        Text("index.html",html.Append("</html>").ToString());Excel("wall-groups.xlsx",r.Register,r.Basis);Excel("signed-envelope.xlsx",r.Envelope,r.Actions);Excel("quantities.xlsx",r.Quantities,r.Basis);
        Text("manifest.json",JsonSerializer.Serialize(new{Scope="Exact whole-wall reviewed geometry and source; NOT FOR CONSTRUCTION.",Groups=r.Groups.Select(g=>new{g.Id,g.Signature,Members=g.Members.Select(m=>m.Id)}),Files=manifest.ToArray()}));
    }
}
