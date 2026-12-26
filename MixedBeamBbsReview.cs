using System.Data;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using static CSiNET8PluginExample1.DetailEngine;
using static CSiNET8PluginExample1.BeamBendingReview;
namespace CSiNET8PluginExample1;
internal static class MixedBeamBbsReview
{
    internal sealed record Source(BeamInput Beam,MultiLayerBeamReview.Policy Policy,MultiLayerBeamReview.Addition[] Added,MultiLayerBeamReview.Cage Cage,string Reference);
    internal sealed record Supports(string IName,double IWidth,bool IFree,string JName,double JWidth,bool JFree,double FirstOffset,double LastOffset,double[] Pitch,int SeparateTies,string Evidence);
    internal sealed record BarItem(Item Item,string Face,string Group,int Layer,int Number,double? Y,double? Z,double X1,double X2,double[] Stations);
    internal sealed record MemberSheet(Source Source,Supports Support,double Density,BarItem[] Roster,Cut[] Cuts,DataTable Schedule,DataTable Basis,MultiLayerBeamReview.Review Review);
    private static InvalidDataException Bad(string x)=>new("Mixed beam BBS NOT CHECKED: "+x);
    private static string N(double x)=>x.ToString("G17",CultureInfo.InvariantCulture);
    private static bool V(string x)=>!string.IsNullOrWhiteSpace(x)&&!x.Any(char.IsControl);
    private static bool F(double x)=>double.IsFinite(x);
    public static BarItem[] Roster(Source source,Supports support)
    {
        var b=source.Beam;var p=source.Policy;var review=MultiLayerBeamReview.Build(b,p,source.Added,source.Cage,source.Reference,true);
        var z=Envelopes(b);
        if(new[]{support.IName,support.JName,support.Evidence}.Any(x=>!V(x))||support.IName==support.JName||
            !new[]{support.IWidth,support.JWidth,support.FirstOffset,support.LastOffset}.All(F)||support.IWidth<0||support.JWidth<0||support.IFree!=(support.IWidth==0)||support.JFree!=(support.JWidth==0)||
            support.FirstOffset<=0||support.LastOffset<=0||support.Pitch.Length!=3||support.Pitch.Any(x=>!F(x)||x<=0)||support.SeparateTies is <0 or >12)
            throw Bad("explicit native I/J support widths, clear span hoop offsets/pitches and independently reviewed separate tie count required.");
        double ca=support.IWidth/2,cb=b.Length-support.JWidth/2,start=ca+support.FirstOffset,end=cb-support.LastOffset;
        if(start>=end||support.FirstOffset>z.Where(v=>v.End>ca&&v.Start<start).Select(v=>support.Pitch[Array.IndexOf(z,v)]).DefaultIfEmpty(0).Min()||
            support.LastOffset>z.Where(v=>v.End>end&&v.Start<cb).Select(v=>support.Pitch[Array.IndexOf(z,v)]).DefaultIfEmpty(0).Min())throw Bad("clear span and terminal link gap inconsistent with reviewed pitch.");
        var list=new List<BarItem>();
        string Key(MultiLayerBeamReview.Bar a)=>$"{a.Face[0]}-{(a.Shared?'S':a.Group[0])}-L{a.Layer:D2}-B{a.Number:D2}";
        foreach(var bar in review.Sections[0].Bars.Where(a=>a.Group=="Through"))
        {
            if(review.Sections.Any(s=>s.Bars.Count(a=>a==bar)!=1))throw Bad("through bar position or diameter differs between zones.");
            string id="TH-"+Key(bar);list.Add(new(new(id,id,b.Mark,$"0–{N(b.Length)}",Role.Main,1,bar.Dia,b.Length,null,null,0,0,null),bar.Face,bar.Shared?"Shared extra":bar.Group,bar.Layer,bar.Number,bar.Y,bar.Z,0,b.Length,[]));
        }
        for(int k=0;k<3;k++)
        {
            foreach(var bar in review.Sections[k].Bars.Where(a=>a.Group=="Extra"))
            {
                string id=$"Z{k+1}-"+Key(bar);double x1=z[k].Start,x2=z[k].End;
                list.Add(new(new(id,id,b.Mark,$"{N(x1)}–{N(x2)}",Role.Main,1,bar.Dia,x2-x1,null,null,0,0,null),bar.Face,bar.Shared?"Shared extra":bar.Group,bar.Layer,bar.Number,bar.Y,bar.Z,x1,x2,[]));
            }
            double lo=Math.Max(start,z[k].Start),hi=Math.Min(end,z[k].End);
            if(hi<lo||Math.Abs(hi-lo)<1e-7)continue;
            int spaces=checked((int)Math.Ceiling((hi-lo)/support.Pitch[k]));if(spaces>10000)throw Bad("too many link stations.");
            var stations=Enumerable.Range(0,spaces+1).Select(i=>i==spaces?hi:lo+(hi-lo)*i/spaces).Where(x=>!list.Where(o=>o.Item.Role==Role.Hoop).SelectMany(o=>o.Stations).Any(v=>Math.Abs(v-x)<1e-7)).ToArray();
            if(stations.Length==0)continue;
            double w=b.Width-2*p.Cover-p.Link,h=b.Depth-2*p.Cover-p.Link;if(w<=0||h<=0)throw Bad("invalid hoop centreline envelope.");
            string hn=$"Z{k+1}-HOOP";list.Add(new(new(hn,hn,b.Mark,$"{N(lo)}–{N(hi)}",Role.Hoop,stations.Length,p.Link,null,w,h,stations.Length,support.SeparateTies,null),"","Hoop",0,0,null,null,lo,hi,stations));
            for(int tie=1;tie<=support.SeparateTies;tie++)
            {
                string tn=$"Z{k+1}-TIE-{tie:D2}";list.Add(new(new(tn,tn,b.Mark,$"{N(lo)}–{N(hi)}",Role.Tie,stations.Length,p.Link,null,w,h,stations.Length,support.SeparateTies,null),"","Separate tie",0,tie,null,null,lo,hi,stations));
            }
        }
        if(list.Count is <1 or >400||list.Select(x=>x.Item.Id).Distinct().Count()!=list.Count)throw Bad("invalid or excessive exact mixed roster.");
        return list.ToArray();
    }
    public static MemberSheet Build(Source source,Supports support,IReadOnlyDictionary<string,Input> inputs,double density,bool reviewed)
    {
        if(!reviewed)throw Bad("review every individual shape, support, link and tie geometry first.");
        var roster=Roster(source,support);if(!inputs.Keys.ToHashSet().SetEquals(roster.Select(x=>x.Item.Id)))throw Bad("complete exact individual bar/hoop/tie input IDs required.");
        var cuts=roster.Select(x=>Measure(x.Item,inputs[x.Item.Id],density)).ToArray();
        var mains=roster.Where(x=>x.Item.Role==Role.Main).Select(x=>(Item:x,Cut:inputs[x.Item.Id],Low:x.X1-inputs[x.Item.Id].StartExtension,High:x.X2+inputs[x.Item.Id].EndExtension)).ToArray();
        for(int i=0;i<mains.Length;i++)
        {
            var a=mains[i];
            if(a.Low< -support.IWidth/2-1e-7||a.High>source.Beam.Length+support.JWidth/2+1e-7)throw Bad("straight main extensions outside reviewed physical support extent: "+a.Item.Item.Id);
            foreach(var b in mains.Skip(i+1))
            {
                if(Math.Min(a.High,b.High)-Math.Max(a.Low,b.Low)<=1e-7)continue;
                double clear=double.Hypot(a.Item.Y!.Value-b.Item.Y!.Value,a.Item.Z!.Value-b.Item.Z!.Value)-(a.Item.Item.Dia+b.Item.Item.Dia)/2d,
                    limit=a.Item.Face==b.Item.Face&&a.Item.Layer==b.Item.Layer?source.Policy.Horizontal:source.Policy.Vertical;
                if(clear<limit-1e-7)throw Bad("extended straight paths overlap/violate reviewed clear spacing: "+a.Item.Item.Id+" / "+b.Item.Item.Id+". Explicit extra layer/geometry review required; no automatic lapping.");
            }
        }
        var review=MultiLayerBeamReview.Build(source.Beam,source.Policy,source.Added,source.Cage,source.Reference,true);
        var table=new DataTable("Reviewed mixed individual-bar and grouped hoop/tie BBS");
        foreach(string c in new[]{"Member","ID","Face","Group","Layer","Bar","Diameter mm","Count","Y mm","Z mm","Native I start mm","Native I end mm","Shape","Nominal mm","Geometric mm","Scheduled mm","Length m","Mass kg","Evidence"})table.Columns.Add(c,typeof(object));
        for(int k=0;k<roster.Length;k++){var a=roster[k];var c=cuts[k];table.Rows.Add(source.Beam.Mark,a.Item.Id,a.Face,a.Group,a.Layer,a.Number,a.Item.Dia,a.Item.Count,a.Y,a.Z,a.X1,a.X2,c.Input.Shape.ToString(),a.Item.Nominal,c.Geometric,c.Rounded,c.Metres,c.Kg,c.Input.Evidence);}
        table.Rows.Add(source.Beam.Mark,"TOTAL",null,null,null,null,null,null,null,null,null,null,null,null,null,null,cuts.Sum(c=>c.Metres),cuts.Sum(c=>c.Kg),"All listed individual bars and reviewed hoop/tie groups only; no fabrication approval.");
        var basis=review.Basis.Copy();basis.Rows.Add("Native support/link",JsonSerializer.Serialize(support));basis.Rows.Add("Clear span mm",source.Beam.Length-support.IWidth/2-support.JWidth/2);
        basis.Rows.Add("Density kg/m³",density);foreach(var a in roster){basis.Rows.Add(a.Item.Id,JsonSerializer.Serialize(inputs[a.Item.Id]));if(a.Stations.Length>0)basis.Rows.Add(a.Item.Id+" native link stations",string.Join(", ",a.Stations.Select(N)));}
        basis.Rows.Add("Scope","Independent reviewed cut geometry, actual individual bar identities/diameters and straight centreline extent checks. Bend shapes have explicit tangent/radius/tail inputs only, are not assembled 3D clash qualified. Separate tie shapes/positions and actual connection/restraint, beam shear/torsion/side bars, laps/anchorage/curtailment code and fabrication remain NOT CHECKED. No through bar continuity inferred between spans.");
        return new(source,support,density,roster,cuts,table,basis,review);
    }
    internal static string LongSvg(MemberSheet r)
    {
        var b=r.Source.Beam;double h=b.Depth,pad=Math.Max(100,h*.5);var s=new StringBuilder($"<svg xmlns='http://www.w3.org/2000/svg' viewBox='{N(-r.Support.IWidth/2-pad)} {N(-pad)} {N(b.Length+(r.Support.IWidth+r.Support.JWidth)/2+2*pad)} {N(h+2*pad)}'><title>{WebUtility.HtmlEncode(b.Mark)} mixed longitudinal native I-J — NOT FOR CONSTRUCTION</title>");
        void L(double x,double y,double x2,double y2,string role)=>s.Append($"<line data-role='{role}' x1='{N(x)}' y1='{N(h-y)}' x2='{N(x2)}' y2='{N(h-y2)}' stroke='{(role=="THROUGH"?"#174785":role=="EXTRA"?"#bc641b":"#617381")}' vector-effect='non-scaling-stroke'/>");
        L(0,0,b.Length,0,"CONCRETE");L(0,h,b.Length,h,"CONCRETE");L(r.Support.IWidth/2,-pad*.4,r.Support.IWidth/2,h+pad*.4,"FACE");L(b.Length-r.Support.JWidth/2,-pad*.4,b.Length-r.Support.JWidth/2,h+pad*.4,"FACE");
        for(int i=0;i<r.Roster.Length;i++){var a=r.Roster[i];var c=r.Cuts[i];if(a.Item.Role==Role.Main)L(a.X1-c.Input.StartExtension,a.Z!.Value,a.X2+c.Input.EndExtension,a.Z.Value,a.Group=="Through"?"THROUGH":"EXTRA");else if(a.Item.Role==Role.Hoop)foreach(double x in a.Stations)L(x,r.Source.Policy.Cover,x,h-r.Source.Policy.Cover,"HOOP_PLANE");}
        return s.Append($"<text x='0' y='{N(-pad*.5)}' font-size='{N(pad/8)}'>Native I→J, clear {N(b.Length-r.Support.IWidth/2-r.Support.JWidth/2)} mm; section projections may overlap; bends separately drawn.</text></svg>").ToString();
    }
    internal static string SectionSvg(MemberSheet r,int zone)
    {
        var b=r.Source.Beam;var s=new StringBuilder($"<svg xmlns='http://www.w3.org/2000/svg' viewBox='-20 -20 {N(b.Width+40)} {N(b.Depth+40)}'><title>{WebUtility.HtmlEncode(b.Mark)} zone {zone+1} NOT FOR CONSTRUCTION</title><rect width='{N(b.Width)}' height='{N(b.Depth)}' fill='none' stroke='#667788'/>");
        foreach(var a in r.Review.Sections[zone].Bars)
        {
            string id=(a.Group=="Through"?"TH-":$"Z{zone+1}-")+$"{a.Face[0]}-{(a.Shared?'S':a.Group[0])}-L{a.Layer:D2}-B{a.Number:D2}";
            s.Append($"<circle data-bar-id='{id}' data-role='{a.Group}' data-shared='{(a.Shared?"true":"false")}' cx='{N(a.Y)}' cy='{N(b.Depth-a.Z)}' r='{N(a.Dia/2d)}' fill='{(a.Group=="Through"?"#174785":"#bc641b")}'/>");
        }return s.Append("</svg>").ToString();
    }
    internal static string Html(MemberSheet r)
    {
        var s=new StringBuilder("<!doctype html><html><meta charset='utf-8'><title>Mixed beam BBS</title><style>svg{width:100%;max-height:350px}table{border-collapse:collapse;width:100%}td,th{border:1px solid #aab;overflow-wrap:anywhere}</style><h1>Reviewed mixed beam BBS — NOT FOR CONSTRUCTION</h1>");
        s.Append(LongSvg(r));for(int z=0;z<3;z++)s.Append(SectionSvg(r,z));using var w=new StringWriter(s,CultureInfo.InvariantCulture);
        foreach(var t in new[]{r.Schedule,r.Basis})ScheduleExport.WriteReportTable(w,t.TableName,ScheduleExport.Rows(t),"Reviewed geometry and quantities only.");return s.Append("</html>").ToString();
    }
    internal static string CombinedDxf(MemberSheet[] members,BeamDrawingPackage.Plan? plan)
    {
        var b=new StringBuilder();void P(int c,object value)=>b.Append(FormattableString.Invariant($"{c}\n{value}\n"));
        void L(string l,double x,double y,double xx,double yy){P(0,"LINE");P(8,l);P(10,x);P(20,y);P(30,0);P(11,xx);P(21,yy);P(31,0);}
        void C(string l,double x,double y,double dia){P(0,"CIRCLE");P(8,l);P(10,x);P(20,y);P(30,0);P(40,dia/2);}
        void Text(string l,double x,double y,string t){P(0,"TEXT");P(8,l);P(10,x);P(20,y);P(30,0);P(40,25);P(1,new string(t.Select(c=>char.IsControl(c)?' ':c).ToArray()));}
        void Box(string l,double x,double y,double w,double h){L(l,x,y,x+w,y);L(l,x+w,y,x+w,y+h);L(l,x+w,y+h,x,y+h);L(l,x,y+h,x,y);}
        P(0,"SECTION");P(2,"HEADER");P(9,"$ACADVER");P(1,"AC1021");P(9,"$INSUNITS");P(70,4);P(0,"ENDSEC");P(0,"SECTION");P(2,"ENTITIES");
        double row=-500;
        if(plan!=null)
        {
            double minX=plan.Spans.Min(s=>Math.Min(s.Xi,s.Xj)),minY=plan.Spans.Min(s=>Math.Min(s.Yi,s.Yj));
            foreach(var s in plan.Spans){L("PLAN",s.Xi-minX,s.Yi-minY,s.Xj-minX,s.Yj-minY);Text("NOTE",(s.Xi+s.Xj)/2-minX,(s.Yi+s.Yj)/2-minY+80,s.Mark+" / "+s.NativeId);}
        }
        foreach(var m in members)
        {
            var g=m.Source.Beam;var q=m.Support;double y=row-g.Depth;
            Box("CONCRETE",0,y,g.Length,g.Depth);L("SUPPORT_FACE",q.IWidth/2,y-80,q.IWidth/2,row+80);L("SUPPORT_FACE",g.Length-q.JWidth/2,y-80,g.Length-q.JWidth/2,row+80);
            Text("NOTE",0,row+120,g.Mark+" native I-J | Clear "+N(g.Length-q.IWidth/2-q.JWidth/2)+" mm | NOT FOR CONSTRUCTION");
            for(int k=0;k<m.Roster.Length;k++)
            {
                var a=m.Roster[k];var cut=m.Cuts[k];if(a.Item.Role==Role.Main)L(a.Group=="Through"?"THROUGH":"EXTRA",a.X1-cut.Input.StartExtension,y+a.Z!.Value,a.X2+cut.Input.EndExtension,y+a.Z.Value);
                else if(a.Item.Role==Role.Hoop)foreach(double x in a.Stations)L("HOOP_PLANE",x,y+m.Source.Policy.Cover,x,row-m.Source.Policy.Cover);
            }
            double xSection=g.Length+500;
            for(int z=0;z<3;z++)
            {
                Box("SECTION",xSection,y,g.Width,g.Depth);Text("NOTE",xSection,row+50,"Native zone "+(z+1));
                foreach(var a in m.Review.Sections[z].Bars)C(a.Group=="Through"?"SECTION_THROUGH":"SECTION_EXTRA",xSection+a.Y,y+a.Z,a.Dia);xSection+=g.Width+250;
            }
            double textY=y-120;
            foreach(var a in m.Cuts){Text("BBS_NOTE",0,textY,$"{a.Item.Id} | {a.Item.Count} T{a.Item.Dia} | {N(a.Rounded)} mm | {N(a.Kg)} kg");textY-=50;}
            row=textY-500;
        }
        Text("NOTE",0,row,"Separate member review views; no assembled lap/anchorage/curtailment approval.");P(0,"ENDSEC");P(0,"EOF");return b.ToString();
    }
    private static MemberSheet Fresh(MemberSheet s)
    {
        var rebuilt=Build(s.Source,s.Support,s.Cuts.ToDictionary(c=>c.Item.Id,c=>c.Input),s.Density,true);
        if(!rebuilt.Cuts.Select(c=>(c.Item,c.Geometric,c.Rounded,c.Metres,c.Kg)).SequenceEqual(s.Cuts.Select(c=>(c.Item,c.Geometric,c.Rounded,c.Metres,c.Kg))))throw Bad("Mixed reviewed shape or quantity changed.");
        return rebuilt;
    }
    // A line schedule is an explicit alternative to independent cuts, never an extra quantity.
    private static DataTable ContinuousSchedule(MemberSheet[] members,BeamDrawingPackage.Plan plan,DataTable basis)
    {
        var first=members[0];
        var result=first.Schedule.Clone();
        result.TableName="Continuous line alternative - replaces member quantities";
        double length=members.Sum(m=>m.Source.Beam.Length);
        var start=plan.Spans[0];
        double x0=start.Reversed?start.Xj:start.Xi,y0=start.Reversed?start.Yj:start.Yi;
        double ux=(start.Reversed?start.Xi-start.Xj:start.Xj-start.Xi)/first.Source.Beam.Length;
        double uy=(start.Reversed?start.Yi-start.Yj:start.Yj-start.Yi)/first.Source.Beam.Length;
        double Y(MemberSheet m,BarItem a)=>m.Source.Beam.Reversed?m.Source.Beam.Width-a.Y!.Value:a.Y!.Value;
        var through=first.Roster.Where(a=>a.Group=="Through").ToArray();
        if(members.Length<2||through.Length==0)throw Bad("select two or more members with through bars.");
        double station=0;
        for(int i=0;i<members.Length;i++)
        {
            var m=members[i];var span=plan.Spans[i];var b=m.Source.Beam;
            station+=b.Length;
            if(b.Width!=first.Source.Beam.Width||b.Depth!=first.Source.Beam.Depth||m.Density!=first.Density||
                span.Section!=start.Section||m.Roster.Count(a=>a.Group=="Through")!=through.Length||
                double.Hypot((span.Reversed?span.Xi:span.Xj)-x0-ux*station,(span.Reversed?span.Yi:span.Yj)-y0-uy*station)>1e-4)
                throw Bad("a straight line of identical section, density and through counts is required.");
            foreach(DataRow r in m.Schedule.Rows)
                if(!Equals(r["ID"],"TOTAL")&&!Equals(r["Group"],"Through"))result.ImportRow(r);
        }
        basis.Rows.Add("Line assumption","Reviewed level, aligned sections and common axes. Reversed members mirror Y. No splices, development or stock-length approval.");
        foreach(var bar in through)
        {
            double left=0,right=0;Input? input=null;
            var ids=new List<string>();
            for(int i=0;i<members.Length;i++)
            {
                var m=members[i];bool reverse=m.Source.Beam.Reversed;
                var matches=m.Roster.Where(a=>a.Group=="Through"&&a.Face==bar.Face&&a.Item.Dia==bar.Item.Dia&&
                    Math.Abs(Y(m,a)-Y(first,bar))<1e-6&&Math.Abs(a.Z!.Value-bar.Z!.Value)<1e-6).ToArray();
                if(matches.Length!=1)throw Bad("through bar centrelines or diameters differ at "+m.Source.Beam.Mark);
                var id=matches[0].Item.Id;
                var cut=m.Cuts.Single(c=>c.Item.Id==id).Input;
                double a=reverse?cut.EndExtension:cut.StartExtension,b=reverse?cut.StartExtension:cut.EndExtension;
                if(cut.Shape!=Shape.Straight||(i>0&&a!=0)||(i<members.Length-1&&b!=0)||
                    (input!=null&&input.RoundIncrement!=cut.RoundIncrement))throw Bad("use straight matching bars, zero internal extensions and one rounding rule.");
                if(i==0)left=a;
                right=b;input=cut;ids.Add(m.Source.Beam.Mark+"/"+id);
            }
            string trace=string.Join(" → ",ids);
            var line=bar.Item with{Member="LINE",Nominal=length,Interval="0–"+N(length)};
            var c=BeamBendingReview.Measure(line,input! with{StartExtension=left,EndExtension=right,Evidence=trace},first.Density);
            result.Rows.Add("LINE",line.Id,bar.Face,"Through",bar.Layer,bar.Number,line.Dia,1,Y(first,bar),bar.Z,0,length,
                "Straight",length,c.Geometric,c.Rounded,c.Metres,c.Kg,trace);
        }
        result.Columns["Native I start mm"]!.ColumnName="Line or native I start mm";
        result.Columns["Native I end mm"]!.ColumnName="Line or native I end mm";
        double Total(string name)=>result.AsEnumerable().Sum(r=>Convert.ToDouble(r[name],CultureInfo.InvariantCulture));
        result.Rows.Add("LINE","TOTAL",null,null,null,null,null,null,null,null,null,null,null,null,null,null,Total("Length m"),Total("Mass kg"),"Replaces independent quantities. No lap or stock adjustments.");
        return result;
    }
    internal static void Package(Stream outStream,MemberSheet[] members,BeamDrawingPackage.Plan? plan,bool continuous=false)
    {
        if(members.Length is <1 or >20||members.Select(m=>m.Source.Beam.Mark).Distinct().Count()!=members.Length)throw Bad("exact selected member roster required.");
        members=members.Select(Fresh).ToArray();
        if(plan!=null)
        {
            if(plan.Source!=members[0].Source.Reference||members.Any(m=>m.Source.Reference!=plan.Source)||plan.ModelHash.Length!=64||!plan.ModelHash.All(Uri.IsHexDigit)||plan.Spans.Select(x=>x.Mark).Distinct().Count()!=plan.Spans.Length)throw Bad("mixed group does not match exact captured plan/source.");
            var selected=members.Select(m=>plan.Spans.SingleOrDefault(s=>s.Mark==m.Source.Beam.Mark)??throw Bad("member missing from plan")).ToArray();
            for(int i=0;i<selected.Length;i++)
            {
                var m=members[i].Source.Beam;var s=selected[i];
                if(Math.Abs(double.Hypot(s.Xj-s.Xi,s.Yj-s.Yi)-m.Length)>1e-5||s.Reversed!=m.Reversed)throw Bad("plan member native geometry differs.");
                if(i>0)
                {
                    var prev=selected[i-1];var prior=members[i-1].Support;var current=members[i].Support;
                    if((prev.Reversed?prev.I:prev.J)!=(s.Reversed?s.J:s.I)||
                        double.Hypot((prev.Reversed?prev.Xi:prev.Xj)-(s.Reversed?s.Xj:s.Xi),(prev.Reversed?prev.Yi:prev.Yj)-(s.Reversed?s.Yj:s.Yi))>1e-5)
                        throw Bad("selected group not contiguous at exact physical joint.");
                    var priorName=prev.Reversed?prior.IName:prior.JName;var currentName=s.Reversed?current.JName:current.IName;
                    double priorWidth=prev.Reversed?prior.IWidth:prior.JWidth,currentWidth=s.Reversed?current.JWidth:current.IWidth;
                    if(priorName!=currentName||priorWidth!=currentWidth||priorWidth<=0)throw Bad("common support identity/width is inconsistent across reviewed mixed members.");
                }
            }
            plan=plan with{Spans=selected};
        }
        else if(members.Length!=1)throw Bad("multi-member package needs exact captured plan.");
        using var zip=new ZipArchive(outStream,ZipArchiveMode.Create,true);List<object> files=[];long total=0;
        void Add(string name,byte[] data){total+=data.Length;if(total>100_000_000)throw Bad("package exceeds bounded size.");using var e=zip.CreateEntry(name).Open();e.Write(data);files.Add(new{Name=name,Bytes=data.Length,Sha256=Convert.ToHexString(SHA256.HashData(data))});}
        void Text(string name,string data)=>Add(name,Encoding.UTF8.GetBytes(data));
        if(plan!=null){Text("plan.svg",BeamDrawingPackage.PlanSvg(plan));Text("plan.dxf",BeamDrawingPackage.PlanDxf(plan));}
        Text("combined-mixed-detail.dxf",CombinedDxf(members,plan));
        var aggregate=members[0].Schedule.Clone();var aggregateBasis=members[0].Basis.Clone();foreach(var m in members){aggregate.Merge(m.Schedule);foreach(DataRow row in m.Basis.Rows)aggregateBasis.Rows.Add(m.Source.Beam.Mark+" | "+row[0],row[1]);}
        if(continuous)
        {
            if(plan==null)throw Bad("a captured beam line is required.");
            aggregate=ContinuousSchedule(members,plan,aggregateBasis);
        }
        using(var wb=new MemoryStream()){ScheduleExport.WriteExcel(wb,aggregate,aggregateBasis,"Mixed group BBS");Add("group-bbs.xlsx",wb.ToArray());}
        for(int i=0;i<members.Length;i++)
        {
            var r=members[i];string prefix=$"member-{i+1:D2}-";Text(prefix+"review.html",Html(r));Text(prefix+"longitudinal.svg",LongSvg(r));
            for(int k=0;k<3;k++)Text(prefix+$"zone-{k+1}.svg",SectionSvg(r,k));
            using(var wb=new MemoryStream()){ScheduleExport.WriteExcel(wb,r.Schedule,r.Basis,"Mixed BBS");Add(prefix+"bbs.xlsx",wb.ToArray());}
            for(int k=0;k<r.Cuts.Length;k++)Text(prefix+$"shape-{k+1:D3}.svg",BeamBendingReview.Svg(r.Cuts[k]));
        }
        Text("index.html","<!doctype html><html><meta charset='utf-8'><h1>Mixed reviewed beam package — NOT FOR CONSTRUCTION</h1><p>"+(continuous?"Group workbook uses continuous through bars. Independent member cuts and drawings are retained for input review only. Do not add both quantities.":"Independent reviewed bars per member.")+" No automatic laps/anchorage or fabrication approval.</p>"+string.Join("",members.Select((m,i)=>$"<p>{WebUtility.HtmlEncode(m.Source.Beam.Mark)}: <a href='member-{i+1:D2}-review.html'>review</a></p>"))+"</html>");
        Text("manifest.json",JsonSerializer.Serialize(new{Plan=plan,ContinuousThrough=continuous,Members=members.Select(m=>new{m.Source.Reference,m.Source.Beam.Mark,IndividualIds=m.Roster.Select((x,k)=>new{X=x.Item.Id,ShapeFileIndex=k+1})}),Files=files.ToArray(),Scope="Mixed member geometry only; NOT FOR CONSTRUCTION."},new JsonSerializerOptions{WriteIndented=true}));
    }
}
