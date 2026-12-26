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
    internal sealed record DepthLimit(double Depth,int Layers);
    internal sealed record Policy(int Cover,int Link,double Horizontal,double Vertical,int MaxLayers,int[] ThroughDiam,int[] ExtraDiam,WidthLimit[] Limits,double MinTop,double MinBottom,int MinThroughCount,string Evidence,
        bool AllowShared=false,DepthLimit[]? DepthLimits=null,string RuleProfile="",bool ShareLastLayer=false,WidthLimit[]? DepthPreferences=null);
    internal sealed record Addition(double Top,double Bottom,string Evidence);
    internal sealed record Cage(int[][] TopThrough,int[][] BottomThrough,int[][][] TopExtra,int[][][] BottomExtra,int[][]? TopShared=null,int[][]? BottomShared=null);
    internal sealed record Bar(string Face,string Group,int Layer,int Number,int Dia,double Y,double Z,bool Shared=false);
    internal sealed record Section(string Name,Bar[] Bars,double TopArea,double BottomArea,double TopHeight,double BottomHeight);
    internal sealed record Review(Section[] Sections,DataTable Summary,DataTable Register,DataTable Basis,double Width,double Depth);
    private sealed record Stack(int[][] Rows,double Area,double Height,int Count);
    private sealed record FaceChoice(int[][] Through,int[][][] Extra,int[][] Shared,int Excess,double Score);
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
    internal static WidthLimit[] ReadLimits(string text,int maximum)
    {
        var limits=text.Split(';').Select(row=>{
            var a=row.Split(':');
            if(a.Length!=2||!double.TryParse(a[0],NumberStyles.Float,CultureInfo.InvariantCulture,out double width)||
               !int.TryParse(a[1],out int count))throw new InvalidDataException("Use minimum mm:count pairs separated by semicolons.");
            return new WidthLimit(width,count);
        }).ToArray();
        ValidateLimits(limits,maximum);
        return limits;
    }
    static void ValidateLimits(WidthLimit[] limits,int maximum)
    {
        if(limits.Length is <1 or >20||limits[0].Width!=0||limits.Any(l=>!double.IsFinite(l.Width)||l.Width<0||
            l.Count<1||l.Count>maximum)||limits.Zip(limits.Skip(1)).Any(x=>x.First.Width>=x.Second.Width))
            throw new InvalidDataException($"Use increasing thresholds starting at zero and counts from 1 to {maximum}.");
    }
    static int Preferred(BeamInput b,Policy p)=>Math.Min(p.MaxLayers,p.DepthPreferences?.Last(l=>l.Width<=b.Depth).Count??p.MaxLayers);
    static int Validate(BeamInput b,Policy p,Addition[] additions)
    {
        if(!Finite(b.Width,b.Depth,p.Horizontal,p.Vertical,p.MinTop,p.MinBottom)||p.Cover<=0||p.Link<=0||p.Horizontal<=0||p.Vertical<=0||p.MaxLayers is <1 or >6||
           p.MinTop<=0||p.MinBottom<=0||p.MinThroughCount is <1 or >40||b.Width<=2*(p.Cover+p.Link)||b.Depth<=2*(p.Cover+p.Link)||
           string.IsNullOrWhiteSpace(p.Evidence)||p.Evidence.Any(char.IsControl)||p.RuleProfile.Any(char.IsControl))throw new InvalidDataException("Review dimensions, geometry/clearances, continuous area/count and source.");
        bool Diam(int[] d)=>d.Length is >=1 and <=6&&d.Distinct().Count()==d.Length&&d.All(x=>x is >=6 and <=60);
        if(!Diam(p.ThroughDiam)||!Diam(p.ExtraDiam))throw new InvalidDataException("Review diameter lists.");
        ValidateLimits(p.Limits,40);
        _=LayerCap(p,b.Depth);
        if(p.DepthPreferences!=null)ValidateLimits(p.DepthPreferences,6);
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
    internal static int LayerCap(Policy p,double depth)
    {
        if(!Finite(depth)||depth<=0||p.MaxLayers is <1 or >6)throw new InvalidDataException("Reviewed maximum layer cap and physical depth required.");
        if(p.DepthLimits==null||p.DepthLimits.Length==0)return p.MaxLayers;
        var limits=p.DepthLimits;
        if(limits.Length>20||limits[0].Depth!=0||limits.Any(l=>!Finite(l.Depth)||l.Depth<0||l.Layers is <1 or >6)||limits.Zip(limits.Skip(1)).Any(v=>v.First.Depth>=v.Second.Depth))
            throw new InvalidDataException("Depth layer preferences must begin at zero and be ascending; each cap 1–6.");
        return Math.Min(p.MaxLayers,limits.Last(l=>l.Depth<=depth).Layers);
    }
    internal static int[][] EmptyShared()=>[[],[],[]];
    private static int[][] Shared(int[][]? rows,Policy p)
    {
        var value=rows??EmptyShared();
        if(value.Length!=3||value.Any(r=>r==null)||!p.AllowShared&&value.Any(r=>r.Length>0))throw new InvalidDataException("Explicit I/middle/J shared extra row opt-in required.");
        return value;
    }
    private static double ThroughHeight(int[][] rows,int[] shared,double gap)=>H(rows,gap)+(shared.Length>0?Math.Max(0,shared.Max()-rows[^1].Max()):0);
    private static (int Dia,double Y)[] FitShared(int[] fixedRow,int[] shared,double width,Policy p,int max)
    {
        if(shared.Length==0)return [];
        if(!p.AllowShared||fixedRow.Length+shared.Length>max||shared.Any(d=>!p.ExtraDiam.Contains(d)))throw new InvalidDataException("Combined through/shared extra count or diameter violates reviewed width rule.");
        double inset=p.Cover+p.Link,inner=width-2*inset,gap=p.Horizontal,cursor=inset;
        List<(double Left,double Right)> available=[];double next=inset;
        foreach(int d in fixedRow)
        {
            double x=fixedRow.Length==1?width/2:cursor+d/2d;double stop=x-d/2d-gap;
            if(stop>next)available.Add((next,stop));next=x+d/2d+gap;cursor+=d+(fixedRow.Length==1?0:(inner-fixedRow.Sum())/(fixedRow.Length-1));
        }
        if(width-inset>next)available.Add((next,width-inset));
        var result=new List<(int Dia,double Y)>();int index=0;
        foreach(var hole in available)
        {
            int from=index;double used=0;
            while(index<shared.Length)
            {
                double length=used+(index==from?0:gap)+shared[index];
                if(length>hole.Right-hole.Left+1e-8)break;used=length;index++;
            }
            double start=hole.Left+(hole.Right-hole.Left-used)/2;
            for(int i=from;i<index;i++){result.Add((shared[i],start+shared[i]/2d));start+=shared[i]+gap;}
        }
        if(index!=shared.Length)throw new InvalidDataException("Shared extra row cannot fit around fixed through positions with reviewed horizontal clearance.");
        return result.ToArray();
    }
    // Keep through centres fixed. Pack the first extra row in the clear gaps of the innermost through row when ShareLastLayer is used.
    static double[]? Shared(int[] fixedRow,int[] extra,int max,double inner,double clear)
    {
        if(fixedRow.Length<2||extra.Length+fixedRow.Length>max)return null;
        double gap=(inner-fixedRow.Sum())/(fixedRow.Length-1);
        var centres=new List<double>();
        double left=0;
        for(int i=0;i<fixedRow.Length-1&&centres.Count<extra.Length;i++)
        {
            left+=fixedRow[i];
            int first=centres.Count;
            int want=(int)Math.Ceiling((extra.Length-first)/(double)(fixedRow.Length-1-i));
            int used=0,count=0;
            while(count<want&&used+extra[first+count]+(count+2)*clear<=gap+1e-8)
                used+=extra[first+count++];
            double space=(gap-used)/(count+1),cursor=left+space;
            for(int j=0;j<count;j++)
            {
                int d=extra[first+j];centres.Add(cursor+d/2d);cursor+=d+space;
            }
            left+=gap;
        }
        return centres.Count==extra.Length?centres.ToArray():null;
    }
    static (Bar[] Bars,int Layers,double Height) Place(int[][] through,int[][] extra,int[] explicitShared,string face,double width,double depth,Policy p,int max)
    {
        double inset=p.Cover+p.Link,inner=width-2*inset,used=0;
        var bars=new List<Bar>();
        double Z(double z)=>face=="Top"?depth-z:z;
        double[]? packedShared=explicitShared.Length==0&&p.ShareLastLayer&&extra.Length>0?Shared(through[^1],extra[0],max,inner,p.Horizontal):null;
        var rows=through.Concat(extra.Skip(packedShared==null?0:1)).ToArray();
        for(int i=0;i<rows.Length;i++)
        {
            var r=rows[i];double gap=r.Length==1?0:(inner-r.Sum())/(r.Length-1),cursor=inset;
            for(int j=0;j<r.Length;j++)
            {
                int d=r[j];double y=r.Length==1?width/2:cursor+d/2d,z=inset+used+d/2d;
                bars.Add(new(face,i<through.Length?"Through":"Extra",i+1,j+1,d,y,Z(z)));cursor+=d+gap;
            }
            double rowHeight=r.Max();
            if(i==through.Length-1&&explicitShared.Length>0)
            {
                var fit=FitShared(r,explicitShared,width,p,max);
                for(int k=0;k<fit.Length;k++)bars.Add(new(face,"Extra",i+1,k+1,fit[k].Dia,fit[k].Y,Z(inset+used+fit[k].Dia/2d),true));
                rowHeight=Math.Max(rowHeight,explicitShared.Max());
            }
            else if(i==through.Length-1&&packedShared!=null)
            {
                for(int j=0;j<packedShared.Length;j++)bars.Add(new(face,"Extra",i+1,j+1,extra[0][j],inset+packedShared[j],Z(inset+used+extra[0][j]/2d),true));
                rowHeight=Math.Max(rowHeight,extra[0].Max());
            }
            used+=rowHeight+p.Vertical;
        }
        return (bars.ToArray(),rows.Length,used-p.Vertical);
    }
    internal static Review Build(BeamInput b,Policy p,Addition[] add,Cage cage,string source,bool reviewed)
    {
        if(!reviewed||string.IsNullOrWhiteSpace(source)||source.Any(char.IsControl))throw new InvalidDataException("Review complete member, input and layer source first.");
        int max=Validate(b,p,add),layerCap=LayerCap(p,b.Depth);var ts=Shared(cage.TopShared,p);var bs=Shared(cage.BottomShared,p);var zones=Envelopes(b);double width=b.Width-2*(p.Cover+p.Link),depth=b.Depth-2*(p.Cover+p.Link);
        if(cage.TopExtra.Length!=3||cage.BottomExtra.Length!=3)throw new InvalidDataException("Exact I/middle/J roster required.");
        foreach(var (r,minimum) in new[]{(cage.TopThrough,p.MinTop),(cage.BottomThrough,p.MinBottom)})
        {
            Check(r,p.ThroughDiam,max,width,p.Horizontal);
            if(r.Length==0||r.Sum(x=>x.Length)<p.MinThroughCount||A(r)+1e-8<minimum)throw new InvalidDataException("Continuous through area/count insufficient.");
        }
        var summary=new DataTable("Reviewed mixed multilayer trial area and geometric fit");
        foreach(string c in new[]{"Region","Native I interval mm","Top source mm²","Top added","Top provided","Bottom source mm²","Bottom added","Bottom provided","Top/bottom layers","Clear between mm","Shear source","Torsion L/T source","Review"})summary.Columns.Add(c);
        var register=new DataTable("Exact mixed-layer positions and nominal intervals");foreach(string c in new[]{"Zone","Face","Group","Layer","Bar","Diameter mm","Section Y mm","Section Z mm","Nominal I interval","Shared last through layer"})register.Columns.Add(c);
        var basis=new DataTable("Reviewed geometry and source demand evidence");basis.Columns.Add("Item");basis.Columns.Add("Input / review");basis.Rows.Add("Source",source);basis.Rows.Add("Member",b.Mark);basis.Rows.Add("Geometry",$"{F(b.Width)}×{F(b.Depth)}, length {F(b.Length)} mm; native I station, schematic Y/Z section axes.");basis.Rows.Add("Reviewed options",JsonSerializer.Serialize(p));
        var sections=new List<Section>();
        for(int i=0;i<3;i++)
        {
            var te=cage.TopExtra[i];var be=cage.BottomExtra[i];Check(te,p.ExtraDiam,max,width,p.Horizontal);Check(be,p.ExtraDiam,max,width,p.Horizontal);
            var tr=cage.TopThrough.Concat(te).ToArray();var br=cage.BottomThrough.Concat(be).ToArray();
            var top=Place(cage.TopThrough,te,ts[i],"Top",b.Width,b.Depth,p,max);
            var bottom=Place(cage.BottomThrough,be,bs[i],"Bottom",b.Width,b.Depth,p,max);
            double ta=A(tr)+A(ts[i]),ba=A(br)+A(bs[i]),th=top.Height,bh=bottom.Height;
            if(top.Layers>layerCap||bottom.Layers>layerCap||depth-th-bh+1e-8<p.Vertical||ta+1e-8<zones[i].Top.Top+add[i].Top||ba+1e-8<zones[i].Bottom.Bottom+add[i].Bottom)
                throw new InvalidDataException(zones[i].Name+": unmet area or layer depth; no accepted trial.");
            var bars=top.Bars.Concat(bottom.Bars).ToArray();
            for(int j=0;j<bars.Length;j++)
            {
                var a=bars[j];
                if(a.Y-a.Dia/2d<p.Cover+p.Link-1e-8||a.Y+a.Dia/2d>b.Width-p.Cover-p.Link+1e-8||a.Z-a.Dia/2d<p.Cover+p.Link-1e-8||a.Z+a.Dia/2d>b.Depth-p.Cover-p.Link+1e-8)throw new InvalidDataException("Bar outside reviewed inner cage.");
                for(int k=j+1;k<bars.Length;k++){var c=bars[k];double clear=double.Hypot(a.Y-c.Y,a.Z-c.Z)-(a.Dia+c.Dia)/2d,limit=a.Face==c.Face&&a.Layer==c.Layer?p.Horizontal:p.Vertical;if(clear+1e-8<limit)throw new InvalidDataException("Pair clearance below reviewed requirement.");}
                register.Rows.Add(zones[i].Name,a.Face,a.Group,a.Layer,a.Number,a.Dia,F(a.Y),F(a.Z),a.Group=="Through"?$"0–{F(b.Length)}":$"{F(zones[i].Start)}–{F(zones[i].End)}",a.Shared?"Yes":"No");
            }
            sections.Add(new(zones[i].Name,bars,ta,ba,th,bh));var z=zones[i];
            summary.Rows.Add(z.Name,$"{F(z.Start)}–{F(z.End)}",F(z.Top.Top),F(add[i].Top),F(ta),F(z.Bottom.Bottom),F(add[i].Bottom),F(ba),$"{top.Layers}/{bottom.Layers}",F(depth-th-bh),F(z.Shear.Shear),$"{F(z.TorsionL)}/{F(z.TorsionT)}",Math.Max(top.Layers,bottom.Layers)>Preferred(b,p)?"Depth preference exceeded. Review layering.":"Area and geometry only.");
            basis.Rows.Add(z.Name,$"Top case {z.Top.TopCase} at {F(z.Top.X)}; bottom case {z.Bottom.BottomCase} at {F(z.Bottom.X)}; shear case {z.Shear.ShearCase} at {F(z.Shear.X)}; added demand {F(add[i].Top)}/{F(add[i].Bottom)}: {add[i].Evidence}");
        }
        foreach(var s in b.Rows)basis.Rows.Add("Source demand row",JsonSerializer.Serialize(s));
        basis.Rows.Add("Layer roster",JsonSerializer.Serialize(cage));basis.Rows.Add("Limits","NOT FOR CONSTRUCTION. Reviewed longitudinal area and geometric clearance only; link/shear/torsion/side-bar design, joint, effective depth, code, actual model geometry and fabrication NOT CHECKED. Single member, through positions fixed; reviewed shared extra bars may occupy clear gaps in the last through layer; remaining extra layers separately fit. Effective depth layer cap/preference is reviewed, not code. Nominal interval register here; separate mixed individual BBS review is available for explicitly reviewed shapes. Not mapped into uniform-layer engine.");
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
        int max=Validate(b,p,add),layerCap=LayerCap(p,b.Depth);var z=Envelopes(b);double inner=b.Width-2*(p.Cover+p.Link),available=b.Depth-2*(p.Cover+p.Link)-p.Vertical;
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
            foreach(var t in Find(target,p.MinThroughCount,layerCap,budget,true).Take(6))
            {
                var e=new int[3][][];var sh=new int[3][];double cost=0;int excess=0;bool ok=true;
                for(int i=0;i<3;i++)
                {
                    double required=Math.Max(0,req[i]-t.Area);
                    if(p.AllowShared)
                    {
                        var possible=new List<int[]>{Array.Empty<int>()};
                        if(required>1e-8)
                        {
                            foreach(var row in extra.Where(v=>v.Length+t.Rows[^1].Length<=max))
                            {
                                try{_=FitShared(t.Rows[^1],row,b.Width,p,max);possible.Add(row);}catch(InvalidDataException){}
                            }
                            possible=possible.OrderBy(v=>Math.Abs(A(v)-required)).Take(8).Concat(possible.OrderBy(A).Take(3)).DistinctBy(v=>string.Join(",",v)).ToList();
                        }
                        var feasible=new List<(int[] Shared,Stack Extra,double Area,double Height,int Layers)>();
                        foreach(var shared in possible)
                        {
                            double th=ThroughHeight(t.Rows,shared,p.Vertical);if(th>budget+1e-8)continue;
                            var options=Find(Math.Max(0,required-A(shared)),0,layerCap-t.Rows.Length,budget-th-p.Vertical,false);
                            foreach(var candidate in options.Take(3))feasible.Add((shared,candidate,t.Area+A(shared)+candidate.Area,th+(candidate.Rows.Length==0?0:p.Vertical+candidate.Height),t.Rows.Length+candidate.Rows.Length));
                        }
                        if(feasible.Count==0){ok=false;break;}
                        var bestChoice=feasible.OrderBy(v=>Math.Max(0,v.Layers-Preferred(b,p))).ThenBy(v=>v.Area).ThenBy(v=>v.Height).ThenBy(v=>v.Extra.Rows.Length).First();
                        sh[i]=bestChoice.Shared;e[i]=bestChoice.Extra.Rows;excess+=Math.Max(0,bestChoice.Layers-Preferred(b,p));cost+=bestChoice.Area*(z[i].End-z[i].Start);
                    }
                    else
                    {
                        sh[i]=[];
                        var options=Find(required,0,layerCap-t.Rows.Length,budget-t.Height-p.Vertical,false);
                        Stack? choice=options.FirstOrDefault();
                        int count=t.Rows.Length+(choice?.Rows.Length??0);
                        if(p.ShareLastLayer&&required>0)
                        {
                            foreach(var row in extra)
                            {
                                double area=A(row);
                                if(Shared(t.Rows[^1],row,max,inner,p.Horizontal)==null)continue;
                                double spare=budget-t.Height-Math.Max(0,row.Max()-t.Rows[^1].Max());
                                if(spare<0)continue;
                                var rest=Find(Math.Max(0,required-area),0,layerCap-t.Rows.Length,spare-p.Vertical,false).FirstOrDefault();
                                if(rest==null)continue;
                                int layers=t.Rows.Length+rest.Rows.Length;
                                if(choice!=null&&Math.Max(0,layers-Preferred(b,p))>=Math.Max(0,count-Preferred(b,p))&&
                                   (layers>count||area+rest.Area>choice.Area||area+rest.Area==choice.Area&&layers==count))continue;
                                choice=new([row,..rest.Rows],area+rest.Area,budget-spare+rest.Height,row.Length+rest.Count);
                                count=layers;
                            }
                        }
                        if(choice==null){ok=false;break;}
                        e[i]=choice.Rows;excess+=Math.Max(0,count-Preferred(b,p));
                        cost+=(t.Area+choice.Area)*(z[i].End-z[i].Start);
                    }
                }
                if(ok)choices.Add(new(t.Rows,e,sh,excess,cost));
            }
            return choices.MinBy(c=>(c.Excess,c.Score));
        }
        Cage? chosen=null;double best=double.PositiveInfinity;int bestExcess=int.MaxValue;
        foreach(double ratio in new[]{.5,.35,.65,.2,.8})
        {
            var t=Face(top,p.MinTop,available*ratio);var d=Face(bottom,p.MinBottom,available*(1-ratio));
            if(t==null||d==null||t.Excess+d.Excess>bestExcess||t.Excess+d.Excess==bestExcess&&t.Score+d.Score>=best)continue;
            var cage=p.AllowShared?new Cage(t.Through,d.Through,t.Extra,d.Extra,t.Shared,d.Shared):new Cage(t.Through,d.Through,t.Extra,d.Extra);
            try{Build(b,p,add,cage,"Internal geometric trial",true);}catch(InvalidDataException){continue;}
            chosen=cage;bestExcess=t.Excess+d.Excess;best=t.Score+d.Score;
        }
        return chosen??throw new InvalidDataException("No trial found in bounded symmetric pattern/layer search; not proof of infeasibility. Edit layers explicitly or review options.");
    }
    internal static string Html(Review r)
    {
        var s=new StringBuilder("<!doctype html><html><meta charset='utf-8'><title>Mixed-layer review</title><style>svg{width:240px;height:280px}figure{display:inline-block}table{width:100%;border-collapse:collapse;table-layout:fixed}td,th{border:1px solid #aaa;overflow-wrap:anywhere}</style><body><h1>Reviewed mixed multilayer trial — NOT FOR CONSTRUCTION</h1>");
        foreach(var zone in r.Sections)
        {
            s.Append($"<figure><figcaption>{WebUtility.HtmlEncode(zone.Name)}: top {F(zone.TopArea)} / bottom {F(zone.BottomArea)} mm²</figcaption><svg xmlns='http://www.w3.org/2000/svg' viewBox='-10 -10 {F(r.Width+20)} {F(r.Depth+20)}'><rect x='0' y='0' width='{F(r.Width)}' height='{F(r.Depth)}' fill='none' stroke='#888'/>");
            foreach(var b in zone.Bars)s.Append($"<circle data-group='{b.Group}' data-shared='{(b.Shared?"true":"false")}'  cx='{F(b.Y)}' cy='{F(r.Depth-b.Z)}' r='{F(b.Dia/2d)}' fill='{(b.Group=="Through"?"#174785":"#bf651d")}'/>");
            s.Append("</svg></figure>");
        }
        using var w=new StringWriter(s,CultureInfo.InvariantCulture);foreach(var t in new[]{r.Summary,r.Register,r.Basis})ScheduleExport.WriteReportTable(w,t.TableName,ScheduleExport.Rows(t),"Reviewed area/geometry only, NOT FOR CONSTRUCTION.");
        return s.Append("</body></html>").ToString();
    }
}
