using System.Xml.Linq;
using static CSiNET8PluginExample1.SlabMatReview;
internal static class SlabMatChecks
{
    internal static void Run()
    {
        int n=0;void Need(bool ok,string title){if(!ok)throw new Exception(title);n++;}
        void Reject(Action a){try{a();}catch(InvalidDataException){n++;return;}throw new Exception("Missing slab review rejection.");}
        bool Near(double a,double b)=>Math.Abs(a-b)<1e-8;
        var p=new Panel("P01","L1","S180",new string('a',64),"IS 456:2000 reviewed example","Actual plane bounds reviewed","Physical XY and effective moments","B1 B2 B3 B4, beam supported rectangular","TwoWay",3000,6000,180,20,25,500,20,7850,true);
        var a=new ActionRow("ULS1/static/SX/mid",12.6,6.68,20,15,216,216,216,216,"Independent example, supplied effective action/steel");
        var b=new ActionRow("ULS2/static/SX/support",-15,-8,-22,-18,216,280,216,230,"Independent negative concurrent action");
        var roster=new[]{a.Key,b.Key};
        MatInput[] mats=[new("XB",12,300,216,null,"Reviewed min/max"),new("XT",12,300,216,3100,"Explicit reviewed total straight cut"),new("YB",10,300,216,null,"Reviewed min/max"),new("YT",10,300,216,null,"Reviewed min/max")];
        Result BuildIt()=>Build(p,roster,[a,b],mats);
        var r=BuildIt();var xb=r.Mats.Single(m=>m.Id=="XB");var xt=r.Mats.Single(m=>m.Id=="XT");var yb=r.Mats.Single(m=>m.Id=="YB");
        Need(xb.Count==21&&Near(xb.Pitch,5948d/20)&&Near(xb.Provided,1000*Math.PI*36/(5948d/20)),"Independent X first/last cover and spacing/steel");
        Need(yb.Count==11&&Near(yb.Pitch,2950d/10)&&Near(yb.Provided,1000*Math.PI*25/295),"Independent Y grid");
        Need(Near(xb.FaceDepth,26)&&Near(yb.FaceDepth,37),"Inner Y crossing layer and true face depth");
        Need(xt.Required==280&&xt.Governing==b.Key&&r.Mats.Single(m=>m.Id=="YT").Required==230,"Independent negative support-face governing action");
        Need(xb.Cut is null&&xb.Mass is null&&Near(xb.InPanelLength,2960)&&Near(xb.InPanelMass,21*2960*Math.PI*36*7850/1e9),"In-panel quantities separate from fabrication cuts");
        Need(xt.Cut==3100&&Near(xt.Mass!.Value,21*3100*Math.PI*36*7850/1e9),"Explicit reviewed cut quantity only");
        Need(r.Basis.Rows.Cast<System.Data.DataRow>().Any(row=>row[0].ToString()=="One-way shear"&&row[1].ToString()=="NOT CHECKED"),"No fabricated shear check");
        Need(r.Basis.Rows.Cast<System.Data.DataRow>().Any(row=>row[0].ToString()==b.Key&&row[1].ToString()!.Contains("-22/-18")),"Signed concurrent provenance retained");
        var lines=Drawing(r);Need(lines.Length==72&&lines.Count(l=>l.Layer=="XB")==21&&lines.Count(l=>l.Layer=="YT")==11,"Actual individual bars + separate plan outlines");
        Need(Near(lines.Where(l=>l.Layer=="XB").First().Y,26)&&Near(lines.Where(l=>l.Layer=="XB").Last().Y,5974),"Both edges have cover");
        XNamespace ns="http://www.w3.org/2000/svg";var svg=XDocument.Parse(Svg(r));Need(svg.Descendants(ns+"line").Count()==72&&svg.ToString().Contains("NOT FOR CONSTRUCTION"),"Real valid SVG, actual bars and notice");
        Need(Dxf(r).Split("\r\n").Count(x=>x=="LINE")==72&&Dxf(r).Contains("NOT FOR CONSTRUCTION"),"Real DXF geometry and review notice");
        Reject(()=>Build(p with{ActionType="FlatSlab"},roster,[a,b],mats));
        Reject(()=>Build(p with{SourceHash="unknown"},roster,[a,b],mats));
        Reject(()=>Build(p with{Reviewed=false},roster,[a,b],mats));
        Reject(()=>Build(p,roster,[a],mats));
        Reject(()=>Build(p,roster,[a,a],mats));
        Reject(()=>Build(p,roster,[a,b with{XTop=0}],mats));
        Reject(()=>Build(p,roster,[a,b with{Vx=double.NaN}],mats));
        Reject(()=>Build(p with{D=80},roster,[a,b],mats));
        Reject(()=>Build(p,roster,[a,b],[mats[0] with{MaxPitch=20},mats[1],mats[2],mats[3]]));
        Reject(()=>Build(p,roster,[a,b],[mats[0] with{ReviewedCut=1000},mats[1],mats[2],mats[3]]));
        Reject(()=>Build(p,roster,[a,b],[mats[0],mats[0],mats[2],mats[3]]));
        Reject(()=>Build(p,roster,[a,b],[mats[0] with{MinSteel=0},mats[1],mats[2],mats[3]]));
        Console.WriteLine($"PASS {n} slab mat review checks.");
    }
}
