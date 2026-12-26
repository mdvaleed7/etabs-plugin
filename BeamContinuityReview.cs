using System.Data;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using static CSiNET8PluginExample1.MixedBeamBbsReview;
using static CSiNET8PluginExample1.BeamBendingReview;
namespace CSiNET8PluginExample1;
internal static class BeamContinuityReview
{
    internal sealed record Rule(int Diameter,double IEmbed,double JEmbed,double Lap,double Stock,string Evidence,double? AllowedLapFrom=null,double? AllowedLapTo=null);
    internal sealed record Pair(string Left,string Right);
    internal sealed record Path(string Id,string[] Replaces,string Face,string Group,int Layer,int Dia,double X0,double X1,double Y,double Z,double Kg,string Evidence);
    internal sealed record Result(Path[] Through,Path[] Extra,DataTable Register,DataTable Basis,string Svg);
    private static InvalidDataException Bad(string x)=>new("Continuous beam option NOT CHECKED: "+x);
    private static bool V(string x)=>!string.IsNullOrWhiteSpace(x)&&!x.Any(char.IsControl);
    private static bool F(double x)=>double.IsFinite(x);
    public static Result Build(MemberSheet[] members,BeamDrawingPackage.Plan plan,Rule[] rules,Pair[] lapPairs,bool lap,
        double terminalCover,string alignmentEvidence,bool reviewed)
    {
        if(!reviewed||!V(alignmentEvidence)||!F(terminalCover)||terminalCover<=0||members.Length is <2 or >20||lap&&members.Length!=2||
            members.Select(m=>m.Source.Beam.Mark).Distinct().Count()!=members.Length||plan.ModelHash.Length!=64||!plan.ModelHash.All(Uri.IsHexDigit)||
            plan.Spans.Select(s=>s.Mark).Distinct().Count()!=plan.Spans.Length||plan.Spans.Select(s=>s.NativeId).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=plan.Spans.Length||
            members.Any(m=>m.Source.Reference!=plan.Source||m.Source.Beam.Reversed))
            throw Bad("reviewed saved exact same-direction collinear line, 2–20 members (lap: exactly two) and actual terminal cover required.");
        if(rules.Select(r=>r.Diameter).Distinct().Count()!=rules.Length||rules.Any(r=>r.Diameter<=0||
            new[]{r.IEmbed,r.JEmbed,r.Lap,r.Stock}.Any(x=>!F(x)||x<=0)||!V(r.Evidence)||lap&&(!r.AllowedLapFrom.HasValue||!r.AllowedLapTo.HasValue||!F(r.AllowedLapFrom.Value)||!F(r.AllowedLapTo.Value)||r.AllowedLapFrom.Value>=r.AllowedLapTo.Value)))throw Bad("reviewed per-diameter embed/lap/stock limits and clause evidence required.");
        var starts=new double[members.Length];var spans=members.Select(m=>plan.Spans.SingleOrDefault(s=>s.Mark==m.Source.Beam.Mark)??throw Bad("missing exact plan member")).ToArray();
        var first=members[0];double height=first.Source.Beam.Depth,width=first.Source.Beam.Width,density=first.Density;
        double ux=(spans[0].Xj-spans[0].Xi)/first.Source.Beam.Length,uy=(spans[0].Yj-spans[0].Yi)/first.Source.Beam.Length;
        var through=new List<Path>[members.Length];var extras=new List<Path>();
        for(int i=0;i<members.Length;i++)
        {
            var m=members[i];var s=spans[i];var b=m.Source.Beam;
            if(s.Reversed||!new[]{s.Xi,s.Yi,s.Xj,s.Yj,b.Length}.All(F)||s.I==s.J||!V(s.NativeId)||!V(s.Section)||
                Math.Abs(double.Hypot(s.Xj-s.Xi,s.Yj-s.Yi)-b.Length)>1e-5||Math.Abs(s.Xj-s.Xi-b.Length*ux)>1e-5||Math.Abs(s.Yj-s.Yi-b.Length*uy)>1e-5||
                b.Width!=width||b.Depth!=height||m.Density!=density||m.Support.IFree||m.Support.JFree)
                throw Bad("same physical section dimensions, straight aligned native I→J, actual supports and consistent density required; reversed, stepped or skew members held.");
            if(i>0){var prev=spans[i-1];var a=members[i-1].Support;if(prev.J!=s.I||double.Hypot(prev.Xj-s.Xi,prev.Yj-s.Yi)>1e-5||a.JName!=m.Support.IName||a.JWidth!=m.Support.IWidth)throw Bad("inconsistent common support identity/geometry.");starts[i]=starts[i-1]+members[i-1].Source.Beam.Length;}
            var rebuilt=MixedBeamBbsReview.Build(m.Source,m.Support,m.Cuts.ToDictionary(c=>c.Item.Id,c=>c.Input),m.Density,true);
            if(!rebuilt.Cuts.Select(c=>(c.Item,c.Geometric,c.Rounded,c.Kg)).SequenceEqual(m.Cuts.Select(c=>(c.Item,c.Geometric,c.Rounded,c.Kg))))throw Bad("stale source BBS; rebuild member first.");
            through[i]=[];
            foreach(var bar in rebuilt.Roster.Where(r=>r.Item.Role==Role.Main))
            {
                var cut=rebuilt.Cuts.Single(c=>c.Item.Id==bar.Item.Id);
                if(cut.Input.Shape!=Shape.Straight||bar.Y==null||bar.Z==null)throw Bad("all main paths must be reviewed straight; bends and 3D clashes require separate assembly.");
                double x0=starts[i]+bar.X1-cut.Input.StartExtension,x1=starts[i]+bar.X2+cut.Input.EndExtension;
                string id=b.Mark+"/"+bar.Item.Id;
                var p=new Path(id,[id],bar.Face,bar.Group,bar.Layer,bar.Item.Dia,x0,x1,bar.Y.Value,bar.Z.Value,cut.Kg,cut.Input.Evidence);
                if(bar.Group=="Through")through[i].Add(p);else extras.Add(p);
            }
            if(through[i].Count==0)throw Bad("through roster absent.");
        }
        var allDias=through.SelectMany(t=>t).Select(t=>t.Dia).Distinct().ToHashSet();
        if(!allDias.SetEquals(rules.Select(r=>r.Diameter)))throw Bad("exact reviewed rules for every actual through diameter (no unused rows).");
        Rule R(int d)=>rules.Single(r=>r.Diameter==d);
        double end=starts[^1]+members[^1].Source.Beam.Length,firstWidth=first.Support.IWidth,lastWidth=members[^1].Support.JWidth;
        void Terminal(Path a,Path b)
        {
            var r=R(a.Dia);
            double iEmbed=firstWidth/2-a.X0,jEmbed=b.X1-(end-lastWidth/2);
            if(iEmbed+1e-7<r.IEmbed||jEmbed+1e-7<r.JEmbed||a.X0< -firstWidth/2+terminalCover-1e-7||b.X1>end+lastWidth/2-terminalCover+1e-7)
                throw Bad("reviewed straight embed or terminal cover fails actual outer supports: "+a.Id+" / "+b.Id);
        }
        double Mass(int d,double length)=>density*Math.PI*Math.Pow(d/1000d,2)/4*length/1000;
        var output=new List<Path>();
        var pairRows=new List<(string Left,string Right,double Overlap,double Required,string Evidence)>();
        if(!lap)
        {
            if(lapPairs.Length!=0)throw Bad("pair rows only permitted for explicit lap option.");
            foreach(var a in through[0])
            {
                var match=new List<Path>{a};
                for(int i=1;i<members.Length;i++)
                {
                    var options=through[i].Where(b=>a.Face==b.Face&&a.Layer==b.Layer&&a.Dia==b.Dia&&Math.Abs(a.Y-b.Y)<1e-7&&Math.Abs(a.Z-b.Z)<1e-7).ToArray();
                    if(options.Length!=1)throw Bad("exact continuous physical lane unavailable/ambiguous: "+a.Id);
                    match.Add(options[0]);
                }
                var z=match[^1];Terminal(a,z);double length=z.X1-a.X0;var rule=R(a.Dia);
                if(length>rule.Stock+1e-7)throw Bad("continuous piece exceeds reviewed stock length; explicit separately checked splice option needed.");
                output.Add(a with{Id="CHAIN-"+(output.Count+1).ToString("D3"),Replaces=match.Select(x=>x.Id).ToArray(),X1=z.X1,Kg=Mass(a.Dia,length),Evidence=rule.Evidence+" | independently reviewed continuous lane and terminal embed"});
            }
            if(output.SelectMany(p=>p.Replaces).Distinct().Count()!=through.Sum(t=>t.Count))throw Bad("unmatched or reused through source IDs.");
        }
        else
        {
            if(lapPairs.Length!=through[0].Count||lapPairs.Length!=through[1].Count||lapPairs.Select(p=>p.Left).Distinct().Count()!=lapPairs.Length||lapPairs.Select(p=>p.Right).Distinct().Count()!=lapPairs.Length)
                throw Bad("explicit one-to-one full through pair roster for two-member lap.");
            foreach(var pair in lapPairs)
            {
                var a=through[0].SingleOrDefault(x=>x.Id==pair.Left)??throw Bad("left source ID unavailable.");
                var b=through[1].SingleOrDefault(x=>x.Id==pair.Right)??throw Bad("right source ID unavailable.");
                if(a.Face!=b.Face||a.Layer!=b.Layer||a.Dia!=b.Dia)throw Bad("reviewed lap must pair corresponding face/layer/diameter.");
                Terminal(a,b);var r=R(a.Dia);double low=Math.Max(a.X0,b.X0),high=Math.Min(a.X1,b.X1),overlap=high-low;
                if(low<r.AllowedLapFrom!.Value-1e-7||high>r.AllowedLapTo!.Value+1e-7||overlap+1e-7<r.Lap||a.X1-a.X0>r.Stock+1e-7||b.X1-b.X0>r.Stock+1e-7||a.X1<starts[1]||b.X0>starts[1])
                    throw Bad("physical lap overlap, engineer-approved splice window, joint location or stock length fails: "+a.Id+" / "+b.Id);
                output.Add(a with{Kg=Mass(a.Dia,a.X1-a.X0),Evidence=a.Evidence+" | "+r.Evidence});output.Add(b with{Kg=Mass(b.Dia,b.X1-b.X0),Evidence=b.Evidence+" | "+r.Evidence});
                pairRows.Add((a.Id,b.Id,overlap,r.Lap,r.Evidence));
            }
        }
        var paths=output.Concat(extras).ToArray();
        // Straight-path check across every source member and proposed continuity, including extras.
        for(int i=0;i<paths.Length;i++)foreach(var b in paths.Skip(i+1))
        {
            var a=paths[i];if(Math.Min(a.X1,b.X1)-Math.Max(a.X0,b.X0)<=1e-7)continue;
            double clear=double.Hypot(a.Y-b.Y,a.Z-b.Z)-(a.Dia+b.Dia)/2d;
            double limit=members.Max(m=>a.Face==b.Face&&a.Layer==b.Layer?m.Source.Policy.Horizontal:m.Source.Policy.Vertical);
            if(clear<limit-1e-7)throw Bad("assembled straight paths collide or violate reviewed clear spacing: "+a.Id+" / "+b.Id);
        }
        var table=new DataTable("Alternative straight through-bar continuity / lap schedule — NOT FOR CONSTRUCTION");
        foreach(string h in new[]{"Piece ID","Source IDs retained/replaced","Face","Layer","Dia mm","X0 mm","X1 mm","Y mm","Z mm","Geometric mm","Geometric mass kg","Review basis"})table.Columns.Add(h,typeof(object));
        foreach(var a in output)table.Rows.Add(a.Id,string.Join(" | ",a.Replaces),a.Face,a.Layer,a.Dia,a.X0,a.X1,a.Y,a.Z,a.X1-a.X0,a.Kg,a.Evidence);
        var basis=new DataTable("Continuity source and reviewed geometric limits");basis.Columns.Add("Item");basis.Columns.Add("Value");
        basis.Rows.Add("Mode",lap?"Reviewed existing two-member lap paths":"Automatic exact-lane continuous stock pieces");
        basis.Rows.Add("Source plan",JsonSerializer.Serialize(plan with{Spans=spans}));basis.Rows.Add("Alignment and no section offset review",alignmentEvidence);
        basis.Rows.Add("End cover mm",terminalCover.ToString("G17",CultureInfo.InvariantCulture));
        foreach(var r in rules)basis.Rows.Add("Rule T"+r.Diameter,JsonSerializer.Serialize(r));
        foreach(var r in pairRows)basis.Rows.Add("Lap "+r.Left+" / "+r.Right,JsonSerializer.Serialize(new{r.Overlap,r.Required,r.Evidence}));
        foreach(var m in members)basis.Rows.Add(m.Source.Beam.Mark+" source BBS",JsonSerializer.Serialize(new{m.Source.Reference,m.Support,Original=m.Cuts.Select(c=>new{c.Item.Id,c.Input,c.Geometric,c.Kg})}));
        basis.Rows.Add("Limits","Alternative through bars only; original member BBS retained, do not add this schedule to original through bars. Extras retained only for straight clash review, no change to their cut/curtailment; hoops/ties excluded from option quantities. No automatic code lap, anchorage, splice location, staggering, support joint congestion, bend or fabrication approval.");
        string N(double x)=>x.ToString("G17",CultureInfo.InvariantCulture);
        var svg=new StringBuilder($"<svg xmlns='http://www.w3.org/2000/svg' viewBox='{N(-firstWidth/2-100)} -100 {N(end+(firstWidth+lastWidth)/2+200)} {N(height+200)}'><title>Alternative continuity — NOT FOR CONSTRUCTION</title>");
        foreach(double x in starts.Append(end))svg.Append($"<line x1='{N(x)}' y1='0' x2='{N(x)}' y2='{N(height)}' stroke='#777'/>");
        foreach(var p in paths)svg.Append($"<line data-bar='{WebUtility.HtmlEncode(p.Id)}' x1='{N(p.X0)}' y1='{N(height-p.Z)}' x2='{N(p.X1)}' y2='{N(height-p.Z)}' stroke='{(p.Group=="Through"?"#275b87":"#b66a29")}' vector-effect='non-scaling-stroke'/>");
        return new(output.ToArray(),extras.ToArray(),table,basis,svg.Append("</svg>").ToString());
    }
}
