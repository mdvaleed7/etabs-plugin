using System.Data;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
namespace CSiNET8PluginExample1;
internal static class GroupedConfinementReview
{
    internal sealed record Member(string Id,string Story,string Material,string Axes,string Source,MixedPerimeterReview.Result Cage);
    internal sealed record Key(string Case,string Step,string Station);
    internal sealed record Action(string Member,Key Key,double P,double V2,double V3,double T,double M2,double M3,string Basis)
    {public double[] Vector=>[P,V2,V3,T,M2,M3];}
    internal sealed record Group(string Id,string Signature,Member[] Members);
    internal sealed record Result(Group[] Groups,DataTable Register,DataTable Envelope,DataTable Actions,DataTable Quantities,DataTable Basis);
    private static InvalidDataException Bad(string s)=>new("Grouped confinement NOT CHECKED: "+s);
    private static bool Valid(string s)=>!string.IsNullOrWhiteSpace(s)&&!s.Any(char.IsControl);
    internal static string Signature(Member m)
    {
        var c=m.Cage;
        // Exact geometric/reinforcement equivalence, not rough rounded dimensions or steel area.
        var o=new{m.Material,m.Axes,Geometry=c.Geometry with{Mark=""},c.Points,c.CrossTieDia,c.TieMode,Ties=c.Ties.Select(x=>new{x.A,x.B}).ToArray(),c.Levels,c.Area,c.MinClear,c.MinMainCover,c.EndSpacing,c.MidSpacing};
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(o,new JsonSerializerOptions{IncludeFields=true}))));
    }
    // Atomic common cage option; retain immutable member identity/source and never transfer cut claims.
    internal static Member[] ApplyCommonCage(Member[] members,string[] selectedIds,string expectedSignature,
        MixedPerimeterReview.Geometry proposed,int[] diameters,MixedPerimeterReview.Settings settings,string revision,bool approved)
    {
        if(!approved||!Valid(revision)||selectedIds.Length<2||selectedIds.Distinct(StringComparer.Ordinal).Count()!=selectedIds.Length||
            members.Select(m=>m.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=members.Length||
            !Valid(expectedSignature))throw Bad("explicit common revision and at least two distinct approved members required.");
        var target=members.Where(m=>selectedIds.Contains(m.Id,StringComparer.Ordinal)).ToArray();
        if(target.Length!=selectedIds.Length||target.Any(m=>Signature(m)!=expectedSignature)||!target.Any(m=>m.Id==proposed.Mark))
            throw Bad("stale or incompatible group; rebuild and select exact accepted members.");
        var old=target[0].Cage.Geometry;
        if(proposed.Kind!=old.Kind||proposed.Width!=old.Width||proposed.Depth!=old.Depth||proposed.Height!=old.Height)
            throw Bad("member section dimensions, type and height cannot change through common cage edit.");
        if(!settings.Reviewed||settings.MainCuts.Any(c=>c.Length.HasValue)||settings.HoopCut.Length.HasValue||settings.TieCuts.Any(c=>c.Length.HasValue))
            throw Bad("common options may not propagate reviewed cut lengths; re-review each member separately.");
        var output=members.ToArray();
        foreach(var m in target)
        {
            var cage=MixedPerimeterReview.Build(proposed with{Mark=m.Id},diameters,settings with{Source=revision+" | member source: "+m.Source});
            cage.Basis.Rows.Add("Common cage revision",revision);
            cage.Basis.Rows.Add("Prior exact cage signature",expectedSignature);
            cage.Basis.Rows.Add("Prior reviewed member source",m.Source);
            cage.Basis.Rows.Add("Prior cage evidence",string.Join("; ",m.Cage.Basis.AsEnumerable().Select(x=>x[0]+"="+x[1])));
            cage.Basis.Rows.Add("Option scope","Common reviewed geometry only. All prior individual cuts cleared; original member action rows unchanged and must be reviewed against proposed reinforcement.");
            output[Array.IndexOf(members,m)]=m with{Cage=cage};
        }
        if(output.Where(m=>selectedIds.Contains(m.Id,StringComparer.Ordinal)).Select(Signature).Distinct().Count()!=1)
            throw Bad("proposed exact compatibility failed.");
        return output;
    }
    public static Result Build(Member[] members,Key[] expected,Action[] actions,string reviewBasis,bool reviewed)
    {
        if(!reviewed||!Valid(reviewBasis)||members.Length is <1 or >50||members.Select(m=>m.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=members.Length||
            members.Any(m=>new[]{m.Id,m.Story,m.Material,m.Axes,m.Source,m.Cage.Geometry.Mark}.Any(x=>!Valid(x))||m.Cage.Geometry.Mark!=m.Id||m.Cage.Points.Length<3||m.Cage.Levels.Length==0||
                !new[]{m.Cage.Area,m.Cage.MinClear,m.Cage.MinMainCover}.All(double.IsFinite)))throw Bad("reviewed unique member identity, source, material/local axes and accepted cage required.");
        if(expected.Length>2000||expected.Distinct().Count()!=expected.Length||expected.Any(k=>new[]{k.Case,k.Step,k.Station}.Any(x=>!Valid(x)))||
            actions.Length>100000||actions.Any(a=>!Valid(a.Basis)||!a.Vector.All(double.IsFinite))||
            actions.Select(a=>(a.Member,a.Key)).Distinct().Count()!=actions.Length||
            !actions.Select(a=>(a.Member,a.Key)).ToHashSet().SetEquals(members.SelectMany(m=>expected.Select(k=>(m.Id,k)))))
            throw Bad("complete exact expected member/case/step/station action roster required; no interpolation or envelope substitution. For geometry-only leave both lists empty.");
        var groups=members.GroupBy(Signature).Select((g,i)=>new Group($"G{i+1:D3}",g.Key,g.OrderBy(m=>m.Id,StringComparer.Ordinal).ToArray())).ToArray();
        var reg=Table("Grouped reviewed cage register","Group","Member","Story","Kind","Width mm","Depth mm","Height mm","Material","Local axes","Geometry signature","Steel area mm²","Actual min clear mm","Hoop planes","Member source");
        var env=Table("Independent signed component extrema — original governing vector","Group","Component","Sense","Governing member","Case","Step","Station","Signed value","P kN","V2 kN","V3 kN","T kNm","M2 kNm","M3 kNm","Source / review");
        var vectors=Table("Original concurrent local action rows","Group","Member","Case","Step","Station","P kN","V2 kN","V3 kN","T kNm","M2 kNm","M3 kNm","Source");
        var qty=Table("Member/group reinforcement quantity review","Group","Member","Bar","Role","Dia mm","Count","Nominal each mm","Reviewed cut mm","Reviewed length m","Reviewed mass kg","Review / source");
        var basis=Table("Grouped confinement source and review basis","Item","Value");
        basis.Rows.Add("Review",reviewBasis);basis.Rows.Add("Scope","Only identical accepted cage geometry, materials and declared local axes are grouped. Per-member cut evidence and actual case/step/station actions remain separate. Extrema are independent; retained full vector is the original governing row, not a combined demand. No automatic design, joint restraint, fabrication or code approval.");
        basis.Rows.Add("Action units","kN, kNm; original compatible local signs. Step and station text exactly as independently reviewed.");
        foreach(var key in expected)basis.Rows.Add("Expected row",key.Case+" | "+key.Step+" | "+key.Station);
        foreach(var g in groups)
        {
            foreach(var m in g.Members)
            {
                var c=m.Cage;reg.Rows.Add(g.Id,m.Id,m.Story,c.Geometry.Kind,c.Geometry.Width,c.Geometry.Depth,c.Geometry.Height,m.Material,m.Axes,g.Signature,c.Area,c.MinClear,c.Levels.Length,m.Source);
                foreach(DataRow row in c.Basis.Rows)basis.Rows.Add(m.Id+" | "+row[0],row[1]);
                foreach(DataRow row in c.Schedule.Rows)if(row["Mark"].ToString()!="TOTAL")
                    qty.Rows.Add(g.Id,m.Id,row["Mark"],row["Role"],row["Diameter mm"],row["Count"],row["Nominal centreline mm"],row["Reviewed cut each mm"],row["Reviewed total length m"],row["Reviewed mass kg"],row["Review / cut basis"]);
                foreach(var a in actions.Where(a=>a.Member==m.Id))vectors.Rows.Add(g.Id,a.Member,a.Key.Case,a.Key.Step,a.Key.Station,a.P,a.V2,a.V3,a.T,a.M2,a.M3,a.Basis);
            }
            var known=qty.AsEnumerable().Where(q=>q["Group"].Equals(g.Id)&&!q.IsNull("Reviewed mass kg")).ToArray();
            int count=qty.AsEnumerable().Count(q=>q["Group"].Equals(g.Id)),missing=count-known.Length;
            double? length=known.Length==0?null:known.Sum(q=>Convert.ToDouble(q["Reviewed length m"])),mass=known.Length==0?null:known.Sum(q=>Convert.ToDouble(q["Reviewed mass kg"]));
            if(length.HasValue&&(!double.IsFinite(length.Value)||!double.IsFinite(mass!.Value)))throw Bad("nonfinite subtotal.");
            qty.Rows.Add(g.Id,"GROUP SUBTOTAL",null,null,null,null,null,null,length,mass,missing==0?"All listed cuts reviewed; no fabrication approval.":$"{missing} cut rows missing; partial only.");
            var scope=actions.Where(a=>g.Members.Any(m=>m.Id==a.Member)).ToArray();
            if(scope.Length==0){env.Rows.Add(g.Id,null,null,null,null,null,null,null,null,null,null,null,null,null,"NOT CHECKED — geometry-only group; no action evidence.");continue;}
            for(int i=0;i<6;i++)
            {
                string name=new[]{"P","V2","V3","T","M2","M3"}[i];
                foreach(bool upper in new[]{false,true})
                {
                    double governing=upper?scope.Max(a=>a.Vector[i]):scope.Min(a=>a.Vector[i]);
                    // Preserve every actual tied row, rather than arbitrary first.
                    foreach(var a in scope.Where(a=>a.Vector[i]==governing).OrderBy(a=>a.Member,StringComparer.Ordinal))
                        env.Rows.Add(g.Id,name,upper?"Max":"Min",a.Member,a.Key.Case,a.Key.Step,a.Key.Station,governing,a.P,a.V2,a.V3,a.T,a.M2,a.M3,a.Basis);
                }
            }
        }
        return new(groups,reg,env,vectors,qty,basis);
    }
    private static DataTable Table(string name,params string[] cols){var t=new DataTable(name);foreach(var c in cols)t.Columns.Add(c,typeof(object));return t;}
    public static string Html(Result r)
    {
        var b=new StringBuilder("<!doctype html><html><meta charset='utf-8'><title>Grouped cage review</title><style>svg{width:100%;max-height:600px}table{border-collapse:collapse;width:100%}td,th{border:1px solid #aab;overflow-wrap:anywhere}</style><h1>Grouped reviewed confinement cages — NOT FOR CONSTRUCTION</h1>");
        foreach(var g in r.Groups)b.Append("<h2>"+g.Id+" — "+WebUtility.HtmlEncode(string.Join(", ",g.Members.Select(m=>m.Id)))+"</h2>"+MixedPerimeterReview.Svg(g.Members[0].Cage));
        using var writer=new StringWriter(b,CultureInfo.InvariantCulture);
        foreach(var t in new[]{r.Register,r.Envelope,r.Actions,r.Quantities,r.Basis})ScheduleExport.WriteReportTable(writer,t.TableName,ScheduleExport.Rows(t),"Reviewed inputs / geometry / original actions only.");
        return b.Append("</html>").ToString();
    }
    public static void Package(Stream output,Result r)
    {
        using var zip=new ZipArchive(output,ZipArchiveMode.Create,true);var manifest=new List<object>();
        void Write(string name,byte[] bytes){using var s=zip.CreateEntry(name).Open();s.Write(bytes);manifest.Add(new{Name=name,Sha256=Convert.ToHexString(SHA256.HashData(bytes)),Bytes=bytes.Length});}
        void Text(string n,string s)=>Write(n,Encoding.UTF8.GetBytes(s));
        void Excel(string name,DataTable data,DataTable basis){using var ms=new MemoryStream();ScheduleExport.WriteExcel(ms,data,basis,Path.GetFileNameWithoutExtension(name));Write(name,ms.ToArray());}
        Text("index.html",Html(r));Excel("groups.xlsx",r.Register,r.Basis);Excel("signed-envelope.xlsx",r.Envelope,r.Actions);Excel("quantities.xlsx",r.Quantities,r.Basis);
        foreach(var g in r.Groups)
        {
            var c=g.Members[0].Cage;Text(g.Id+"-section-elevation.svg",MixedPerimeterReview.Svg(c));Text(g.Id+"-section-elevation.dxf",MixedPerimeterReview.Dxf(c));
        }
        Text("manifest.json",JsonSerializer.Serialize(new{Scope="Geometry and source review only. NOT FOR CONSTRUCTION.",Groups=r.Groups.Select(g=>new{g.Id,g.Signature,Members=g.Members.Select(m=>m.Id)}),Files=manifest.ToArray()},new JsonSerializerOptions{WriteIndented=true}));
    }
}
