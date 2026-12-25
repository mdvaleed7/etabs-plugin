using System.Data;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using static CSiNET8PluginExample1.DetailEngine;
namespace CSiNET8PluginExample1;

/// <summary>Longitudinal geometric area trials; not structural capacity or detailing code approval.</summary>
internal static class MultiLayerBeamReview
{
    internal sealed record WidthLimit(double Width,int Count);
    internal sealed record Policy(int Cover,int Link,double Horizontal,double Vertical,int MaxLayers,int[] ThroughDiam,int[] ExtraDiam,WidthLimit[] Limits,double MinTop,double MinBottom,int MinThroughCount,string Evidence);
    internal sealed record Addition(double Top,double Bottom,string Evidence);
    internal sealed record Cage(int[][] TopThrough,int[][] BottomThrough,int[][][] TopExtra,int[][][] BottomExtra);
    internal sealed record Bar(string Face,string Group,int Layer,int Number,int Dia,double Y,double Z);
    internal sealed record Section(string Name,Bar[] Bars,double TopArea,double BottomArea,double TopHeight,double BottomHeight);
    internal sealed record Review(Section[] Sections,DataTable Summary,DataTable Register,DataTable Basis,double Width,double Depth);
    private sealed record Stack(int[][] Rows,double Area,double Height,int Count);
    private sealed record FaceChoice(int[][] Through,int[][][] Extra,double Score);
    static bool Finite(params double[] x)=>x.All(double.IsFinite);
    static double A(int[] row)=>row.Sum(DetailEngine.Area);
    static double A(int[][] rows)=>rows.Sum(A);
    static double H(int[][] rows,double gap)=>rows.Length==0?0:rows.Sum(r=>r.Max())+(rows.Length-1)*gap;
    static double W(int[] row,double gap)=>row.Sum()+(row.Length-1)*gap;
    static string F(double x)=>x.ToString("G17",CultureInfo.InvariantCulture);
    internal static int[][] Parse(string text)
    {
        if(string.IsNullOrWhiteSpace(text)||text.Trim()=="-")return [];
        return text.Split(';').Select(row=>row.Split(',').Select(s=>int.TryParse(s.Trim(),out int d)&&d>0?d:throw new InvalidDataException("Use positive integer diameters separated by commas, layers by semicolons.")).ToArray()).ToArray();
    }
    internal static string Format(int[][] rows)=>rows.Length==0?"-":string.Join("; ",rows.Select(r=>string.Join(",",r)));
    static int Validate(BeamInput b,Policy p,Addition[] additions)
    {
        if(!Finite(b.Width,b.Depth,p.Horizontal,p.Vertical,p.MinTop,p.MinBottom)||p.Cover<=0||p.Link<=0||p.Horizontal<=0||p.Vertical<=0||p.MaxLayers is <1 or >6||
           p.MinTop<=0||p.MinBottom<=0||p.MinThroughCount is <1 or >40||b.Width<=2*(p.Cover+p.Link)||b.Depth<=2*(p.Cover+p.Link)||
           string.IsNullOrWhiteSpace(p.Evidence)||p.Evidence.Any(char.IsControl))throw new InvalidDataException("Review dimensions, geometry/clearances, continuous area/count and source.");
        bool Diam(int[] d)=>d.Length is >=1 and <=6&&d.Distinct().Count()==d.Length&&d.All(x=>x is >=6 and <=60);
        if(!Diam(p.ThroughDiam)||!Diam(p.ExtraDiam)||p.Limits.Length is <1 or >20||p.Limits[0].Width!=0||
           p.Limits.Any(l=>!double.IsFinite(l.Width)||l.Width<0||l.Count is <1 or >40)||p.Limits.Zip(p.Limits.Skip(1)).Any(x=>x.First.Width>=x.Second.Width))
            throw new InvalidDataException("Review allowed diameter lists (up to 6 each), ascending width thresholds starting at zero and count limits.");
        var zones=Envelopes(b);
        if(additions.Length!=3||additions.Any(a=>!Finite(a.Top,a.Bottom)||a.Top<0||a.Bottom<0||string.IsNullOrWhiteSpace(a.Evidence)||a.Evidence.Any(char.IsControl)))
            throw new InvalidDataException("Explicit independently reviewed added longitudinal areas/evidence required in every zone.");
        for(int i=0;i<3;i++)if(zones[i].TorsionL>0&&additions[i].Top+additions[i].Bottom<=0)
            throw new InvalidDataException($"Positive longitudinal torsion in {zones[i].Name}; provide reviewed additional longitudinal allocation. No automatic torsion design.");
        return p.Limits.Last(l=>l.Width<=b.Width).Count;
    }
    static void Check(int[][] rows,int[] allowed,int max,double inner,double gap)
    {
        if(rows.Length>6||rows.Any(r=>r.Length<1||r.Length>max||r.Any(x=>!allowed.Contains(x))||W(r,gap)>inner+1e-8))
            throw new InvalidDataException("Layer has unavailable diameter or exceeds reviewed count/width/spacing.");
    }
    static Bar[] Place(int[][] through,int[][] extra,string face,double width,double depth,Policy p)
    {
        var rows=through.Concat(extra).ToArray();double inset=p.Cover+p.Link,inner=width-2*inset,used=0;var bars=new List<Bar>();
        for(int i=0;i<rows.Length;i++)
        {
            var r=rows[i];double gap=r.Length==1?0:(inner-r.Sum())/(r.Length-1),cursor=inset;
            for(int j=0;j<r.Length;j++)
            {
                int d=r[j];double y=r.Length==1?width/2:cursor+d/2d,z=inset+used+d/2d;if(face=="Top")z=depth-z;
                bars.Add(new(face,i<through.Length?"Through":"Extra",i+1,j+1,d,y,z));cursor+=d+gap;
            }
            used+=r.Max()+p.Vertical;
        }
        return bars.ToArray();
    }
    internal static Review Build(BeamInput b,Policy p,Addition[] add,Cage cage,string source,bool reviewed)
    {
        if(!reviewed||string.IsNullOrWhiteSpace(source)||source.Any(char.IsControl))throw new InvalidDataException("Review complete member, input and layer source first.");
        int max=Validate(b,p,add);var zones=Envelopes(b);double width=b.Width-2*(p.Cover+p.Link),depth=b.Depth-2*(p.Cover+p.Link);
        if(cage.TopExtra.Length!=3||cage.BottomExtra.Length!=3)throw new InvalidDataException("Exact I/middle/J roster required.");
        foreach(var (r,minimum) in new[]{(cage.TopThrough,p.MinTop),(cage.BottomThrough,p.MinBottom)})
        {
            Check(r,p.ThroughDiam,max,width,p.Horizontal);
            if(r.Length==0||r.Sum(x=>x.Length)<p.MinThroughCount||A(r)+1e-8<minimum)throw new InvalidDataException("Continuous through area/count insufficient.");
        }
        var summary=new DataTable("Reviewed mixed multilayer trial area and geometric fit");
        foreach(string c in new[]{"Region","Native I interval mm","Top source mm²","Top added","Top provided","Bottom source mm²","Bottom added","Bottom provided","Top/bottom layers","Clear between mm","Shear source","Torsion L/T source","Review"})summary.Columns.Add(c);
        var register=new DataTable("Exact mixed-layer positions and nominal intervals");foreach(string c in new[]{"Zone","Face","Group","Layer","Bar","Diameter mm","Section Y mm","Section Z mm","Nominal I interval"})register.Columns.Add(c);
        var basis=new DataTable("Reviewed geometry and source demand evidence");basis.Columns.Add("Item");basis.Columns.Add("Input / review");basis.Rows.Add("Source",source);basis.Rows.Add("Member",b.Mark);basis.Rows.Add("Geometry",$"{F(b.Width)}×{F(b.Depth)}, length {F(b.Length)} mm; native I station, schematic Y/Z section axes.");basis.Rows.Add("Reviewed options",JsonSerializer.Serialize(p));
        var sections=new List<Section>();
        for(int i=0;i<3;i++)
        {
            var te=cage.TopExtra[i];var be=cage.BottomExtra[i];Check(te,p.ExtraDiam,max,width,p.Horizontal);Check(be,p.ExtraDiam,max,width,p.Horizontal);
            var tr=cage.TopThrough.Concat(te).ToArray();var br=cage.BottomThrough.Concat(be).ToArray();
            double ta=A(tr),ba=A(br),th=H(tr,p.Vertical),bh=H(br,p.Vertical);
            if(tr.Length>p.MaxLayers||br.Length>p.MaxLayers||depth-th-bh+1e-8<p.Vertical||ta+1e-8<zones[i].Top.Top+add[i].Top||ba+1e-8<zones[i].Bottom.Bottom+add[i].Bottom)
                throw new InvalidDataException(zones[i].Name+": unmet area or layer depth; no accepted trial.");
            var bars=Place(cage.TopThrough,te,"Top",b.Width,b.Depth,p).Concat(Place(cage.BottomThrough,be,"Bottom",b.Width,b.Depth,p)).ToArray();
            for(int j=0;j<bars.Length;j++)
            {
                var a=bars[j];
                if(a.Y-a.Dia/2d<p.Cover+p.Link-1e-8||a.Y+a.Dia/2d>b.Width-p.Cover-p.Link+1e-8||a.Z-a.Dia/2d<p.Cover+p.Link-1e-8||a.Z+a.Dia/2d>b.Depth-p.Cover-p.Link+1e-8)throw new InvalidDataException("Bar outside reviewed inner cage.");
                for(int k=j+1;k<bars.Length;k++){var c=bars[k];double clear=double.Hypot(a.Y-c.Y,a.Z-c.Z)-(a.Dia+c.Dia)/2d,limit=a.Face==c.Face&&a.Layer==c.Layer?p.Horizontal:p.Vertical;if(clear+1e-8<limit)throw new InvalidDataException("Pair clearance below reviewed requirement.");}
                register.Rows.Add(zones[i].Name,a.Face,a.Group,a.Layer,a.Number,a.Dia,F(a.Y),F(a.Z),a.Group=="Through"?$"0–{F(b.Length)}":$"{F(zones[i].Start)}–{F(zones[i].End)}");
            }
            sections.Add(new(zones[i].Name,bars,ta,ba,th,bh));var z=zones[i];
            summary.Rows.Add(z.Name,$"{F(z.Start)}–{F(z.End)}",F(z.Top.Top),F(add[i].Top),F(ta),F(z.Bottom.Bottom),F(add[i].Bottom),F(ba),$"{tr.Length}/{br.Length}",F(depth-th-bh),F(z.Shear.Shear),$"{F(z.TorsionL)}/{F(z.TorsionT)}","Area and geometric fit MET only, not design PASS.");
            basis.Rows.Add(z.Name,$"Top case {z.Top.TopCase} at {F(z.Top.X)}; bottom case {z.Bottom.BottomCase} at {F(z.Bottom.X)}; shear case {z.Shear.ShearCase} at {F(z.Shear.X)}; added demand {F(add[i].Top)}/{F(add[i].Bottom)}: {add[i].Evidence}");
        }
        foreach(var s in b.Rows)basis.Rows.Add("Source demand row",JsonSerializer.Serialize(s));
        basis.Rows.Add("Layer roster",JsonSerializer.Serialize(cage));basis.Rows.Add("Limits","NOT FOR CONSTRUCTION. Reviewed longitudinal area and geometric clearance only; link/shear/torsion/side-bar design, joint, effective depth, code, actual model geometry and fabrication NOT CHECKED. Single member, through/extra separate layers. Nominal interval register here; separate mixed individual BBS review is available for explicitly reviewed shapes. Not mapped into uniform-layer engine.");
        return new(sections.ToArray(),summary,register,basis,b.Width,b.Depth);
    }
    static int[][] Patterns(int[] diam,int max,double inner,double gap)
    {
        var list=new List<int[]>();
        foreach(int a in diam.Order())foreach(int b in diam.Order().Where(v=>v>=a))
        for(int n=1;n<=Math.Min(max,20);n++)for(int large=0;large<=n;large++)
        {
            if(a==b&&large!=0||a!=b&&(large==0||large==n))continue;int small=n-large;if(large%2+small%2>1)continue;
            int[] r=new int[n];int index=0;
            for(int k=0;k<large/2;k++){r[index]=r[n-1-index]=b;index++;}
            for(int k=0;k<small/2;k++){r[index]=r[n-1-index]=a;index++;}
            if(n%2==1)r[n/2]=large%2==1?b:a;
            if(W(r,gap)<=inner+1e-8)list.Add(r);
        }
        var all=list.GroupBy(r=>string.Join(",",r)).Select(g=>g.First()).OrderBy(A).ToArray();
        return all.Length<=180?all:all.Where((r,i)=>i%(int)Math.Ceiling(all.Length/180d)==0).Append(all[^1]).ToArray();
    }
    static Stack[] Search(double target,int minCount,int slots,double limit,int[][] pattern,double gap)
    {
        if(target<=1e-8&&minCount==0)return [new([],0,0,0)];
        Stack[] frontier=[new([],0,0,0)];var found=new List<Stack>();
        for(int layer=0;layer<slots&&frontier.Length>0;layer++)
        {
            var next=new List<Stack>();
            foreach(var s in frontier)foreach(var p in pattern)
            {
                double h=s.Height+(s.Rows.Length==0?0:gap)+p.Max();if(h>limit+1e-8)continue;
                var c=new Stack([..s.Rows,p],s.Area+A(p),h,s.Count+p.Length);
                if(c.Area+1e-8>=target&&c.Count>=minCount)found.Add(c);else next.Add(c);
            }
            found=found.OrderBy(s=>s.Area).ThenBy(s=>s.Height).Take(6).Concat(found.OrderBy(s=>s.Height).ThenBy(s=>s.Area).Take(3)).DistinctBy(s=>Format(s.Rows)).ToList();
            frontier=next.GroupBy(s=>(Math.Round(s.Area,5),s.Height,s.Count)).Select(g=>g.First()).OrderBy(s=>Math.Max(target-s.Area,0)+Math.Max(minCount-s.Count,0)*100).ThenBy(s=>s.Height).Take(36).ToArray();
        }
        return found.OrderBy(s=>s.Area).ThenBy(s=>s.Height).ToArray();
    }
    internal static Cage Auto(BeamInput b,Policy p,Addition[] add)
    {
        int max=Validate(b,p,add);var z=Envelopes(b);double inner=b.Width-2*(p.Cover+p.Link),available=b.Depth-2*(p.Cover+p.Link)-p.Vertical;
        var through=Patterns(p.ThroughDiam,max,inner,p.Horizontal);var extra=Patterns(p.ExtraDiam,max,inner,p.Horizontal);
        if(through.Length==0||extra.Length==0)throw new InvalidDataException("No width pattern available.");
        var top=z.Select((v,i)=>v.Top.Top+add[i].Top).ToArray();var bottom=z.Select((v,i)=>v.Bottom.Bottom+add[i].Bottom).ToArray();
        if(!top.Concat(bottom).All(double.IsFinite))throw new InvalidDataException("Invalid summed demand.");
        var cache=new Dictionary<(double,int,int,double,bool),Stack[]>();
        Stack[] Find(double target,int min,int slots,double budget,bool th)
        {
            var key=(target,min,slots,budget,th);
            if(!cache.TryGetValue(key,out var answer)){answer=Search(target,min,slots,budget,th?through:extra,p.Vertical);cache[key]=answer;}
            return answer;
        }
        FaceChoice? Face(double[] req,double continuous,double budget)
        {
            var choices=new List<FaceChoice>();
            foreach(double target in new[]{continuous,Math.Max(continuous,req.Min()),Math.Max(continuous,req.Max())}.Distinct())
            foreach(var t in Find(target,p.MinThroughCount,p.MaxLayers,budget,true).Take(6))
            {
                var e=new int[3][][];double cost=0;bool ok=true;
                for(int i=0;i<3;i++)
                {
                    double required=Math.Max(0,req[i]-t.Area);
                    var options=Find(required,0,p.MaxLayers-t.Rows.Length,budget-t.Height-p.Vertical,false);
                    if(options.Length==0){ok=false;break;}e[i]=options[0].Rows;cost+=(t.Area+options[0].Area)*(z[i].End-z[i].Start);
                }
                if(ok)choices.Add(new(t.Rows,e,cost));
            }
            return choices.MinBy(c=>c.Score);
        }
        Cage? chosen=null;double best=double.PositiveInfinity;
        foreach(double ratio in new[]{.5,.35,.65,.2,.8})
        {
            var t=Face(top,p.MinTop,available*ratio);var d=Face(bottom,p.MinBottom,available*(1-ratio));
            if(t==null||d==null||t.Score+d.Score>=best)continue;var cage=new Cage(t.Through,d.Through,t.Extra,d.Extra);
            try{Build(b,p,add,cage,"Internal geometric trial",true);}catch(InvalidDataException){continue;}
            chosen=cage;best=t.Score+d.Score;
        }
        return chosen??throw new InvalidDataException("No trial found in bounded symmetric pattern/layer search; not proof of infeasibility. Edit layers explicitly or review options.");
    }
    internal static string Html(Review r)
    {
        var s=new StringBuilder("<!doctype html><html><meta charset='utf-8'><title>Mixed-layer review</title><style>svg{width:240px;height:280px}figure{display:inline-block}table{width:100%;border-collapse:collapse;table-layout:fixed}td,th{border:1px solid #aaa;overflow-wrap:anywhere}</style><body><h1>Reviewed mixed multilayer trial — NOT FOR CONSTRUCTION</h1>");
        foreach(var zone in r.Sections)
        {
            s.Append($"<figure><figcaption>{WebUtility.HtmlEncode(zone.Name)}: top {F(zone.TopArea)} / bottom {F(zone.BottomArea)} mm²</figcaption><svg xmlns='http://www.w3.org/2000/svg' viewBox='-10 -10 {F(r.Width+20)} {F(r.Depth+20)}'><rect x='0' y='0' width='{F(r.Width)}' height='{F(r.Depth)}' fill='none' stroke='#888'/>");
            foreach(var b in zone.Bars)s.Append($"<circle data-group='{b.Group}' cx='{F(b.Y)}' cy='{F(r.Depth-b.Z)}' r='{F(b.Dia/2d)}' fill='{(b.Group=="Through"?"#174785":"#bf651d")}'/>");
            s.Append("</svg></figure>");
        }
        using var w=new StringWriter(s,CultureInfo.InvariantCulture);foreach(var t in new[]{r.Summary,r.Register,r.Basis})ScheduleExport.WriteReportTable(w,t.TableName,ScheduleExport.Rows(t),"Reviewed area/geometry only, NOT FOR CONSTRUCTION.");
        return s.Append("</body></html>").ToString();
    }
}
