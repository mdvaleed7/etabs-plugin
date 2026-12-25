using CSiNET8PluginExample1;
using static CSiNET8PluginExample1.SlabOpeningReview;
using System.Xml.Linq;
internal static class SlabOpeningChecks
{
 internal static void Run()
 {
    int n=0;void Need(bool x,string why){if(!x)throw new Exception(why);n++;}
    void Reject(Action a){try{a();}catch(InvalidDataException){n++;return;}throw new Exception("Expected opening review rejection");}
    bool Near(double a,double b)=>Math.Abs(a-b)<1e-7;
    var p=new SlabMatReview.Panel("O-SLAB","L2","S180",new string('d',64),"IS reviewed","Actual extents","axes","B1 B2 B3 B4","TwoWay",3000,6000,180,20,25,500,20,7850,true,true);
    var a=new SlabMatReview.ActionRow("ULS1",12.6,-6.68,20,15,216,216,216,216,"Independent opening-specific actions");
    var baseReview=SlabMatReview.Build(p,[a.Key],[a],[new("XB",12,300,216,null,"reviewed"),new("XT",12,300,216,null,"reviewed"),new("YB",10,300,216,null,"reviewed"),new("YT",10,300,216,null,"reviewed")]);
    var h=new Opening("O1",900,2000,600,600,"actual dimensions");
    Trim[] Trims(string id)=>Sides.SelectMany(s=>new[]{"T","B"}.Select(f=>new Trim(id,s,f,1,s=="N"?50:100,100,200,200,180,70,"Reviewed straight trim"))).ToArray();
    var trims=Trims(h.Id);var r=Build(baseReview,[h],trims,200,100,"Independent actual geometry",true);
    Need(r.Bars.Select(b=>b.Id).Distinct().Count()==r.Bars.Length,"Unique physical segments");
    Need(r.Bars.Count(b=>b.Kind=="TRIM")==8,"Eight trim sides/faces");
    Need(r.Bars.Count(b=>b.Kind=="BASE CLIPPED")==20,"Two crossed X and three crossed Y per face, each split into two");
    var xb=r.Bars.Where(b=>b.SourceId=="XB-0008").OrderBy(b=>b.X1).ToArray();
    Need(xb.Length==2&&Near(xb[0].X1,20)&&Near(xb[0].X2,874)&&Near(xb[1].X1,1526)&&Near(xb[1].X2,2980),"Exact X clipping and original identity");
    Need(Near(xb.Sum(b=>b.Length),2308)&&Near(xb.Sum(b=>b.Mass),2308*Math.PI*36*7850/1e9),"Retained X mass");
    var yb=r.Bars.Where(b=>b.SourceId=="YB-0004").OrderBy(b=>b.Y1).ToArray();
    Need(yb.Length==2&&Near(yb[0].Y2,1975)&&Near(yb[1].Y1,2625)&&Near(yb.Sum(b=>b.Length),5310),"Exact Y clipping");
    var trim=r.Bars.Single(b=>b.Id=="TRIM-O1-S-T-01");
    Need(Near(trim.Y1,1900)&&Near(trim.X1,700)&&Near(trim.X2,1700)&&Near(trim.Length,1000),"Top trim extends 200 each side");
    Need(r.Bars.All(b=>b.Mat.StartsWith("X")?!(b.Y1>h.Y&&b.Y1<h.Y+h.H&&b.X1<h.X+h.W&&b.X2>h.X):!(b.X1>h.X&&b.X1<h.X+h.W&&b.Y1<h.Y+h.H&&b.Y2>h.Y)),"No bar bridges void");
    Need(r.Basis.Rows.Cast<System.Data.DataRow>().Any(b=>b[0].ToString()!.StartsWith("Opening demand redistribution")&&b[1].ToString()=="NOT CHECKED"),"No inferred force redistribution");
    var drawing=Drawing(r);Need(drawing.Count(l=>l.Layer.Contains("OPENING"))==8&&drawing.Any(l=>l.Layer=="SECTION_CONCRETE")&&drawing.Count(l=>l.Layer.StartsWith("TRIM"))==8,"Plans, section, trim");
    XNamespace ns="http://www.w3.org/2000/svg";Need(XDocument.Parse(Svg(r)).Descendants(ns+"line").Count()==drawing.Length&&Dxf(r).Split("\r\n").Count(l=>l=="LINE")==drawing.Length,"Actual SVG/DXF");
    var h2=h with{Id="O2",Y=3500};
    var two=Build(baseReview,[h,h2],[..trims,..Trims("O2")],200,100,"Two reviewed openings",true);
    Need(two.Bars.Count(b=>b.SourceId=="YB-0004")==3&&two.Bars.Count(b=>b.Kind=="TRIM")==16,"Multi-opening source identity");
    Reject(()=>Build(baseReview with{Panel=p with{OpeningBase=false}},[h],trims,200,100,"basis",true));
    Reject(()=>Build(baseReview,[h with{X=100}],trims,200,100,"basis",true));
    Reject(()=>Build(baseReview,[h,h with{Id="O2",X=1000}],[..trims,..Trims("O2")],200,100,"basis",true));
    Reject(()=>Build(baseReview,[h],trims.Skip(1).ToArray(),200,100,"basis",true));
    Reject(()=>Build(baseReview,[h],trims,200,100,"basis",false));
    Reject(()=>Build(baseReview,[h],trims.Select((t,i)=>i==0?t with{RequiredArea=1000}:t).ToArray(),200,100,"basis",true));
    Reject(()=>Build(baseReview,[h],trims.Select((t,i)=>i==0?t with{StartExtension=100}:t).ToArray(),200,100,"basis",true));
    Reject(()=>Build(baseReview,[h],trims.Select((t,i)=>i==0?t with{Offset=10}:t).ToArray(),200,100,"basis",true));
    Reject(()=>Build(baseReview,[h],trims.Select(t=>t.Side=="N"?t with{Offset=100}:t).ToArray(),200,100,"basis",true));
    Reject(()=>Build(baseReview,[h],trims,200,900,"basis",true));
    Console.WriteLine($"PASS {n} individual slab opening/trim geometry checks.");
 }
}
