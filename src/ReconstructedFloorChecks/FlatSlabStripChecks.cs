using static CSiNET8PluginExample1.SlabFlatStripReview;
using System.Xml.Linq;
internal static class FlatSlabStripChecks
{
 internal static void Run()
 {
    int n=0;void Need(bool v,string why){if(!v)throw new Exception(why);n++;}
    void Reject(System.Action a){try{a();}catch(InvalidDataException){n++;return;}throw new Exception("Expected flat slab review rejection");}
    bool Near(double a,double b)=>Math.Abs(a-b)<1e-8;
    var p=new Panel("F1","L1","S250",new string('c',64),"IS456 reviewed","Midspan boundaries","C1","C2 C3 C4 C5 adjacent regular continuous bays","Effective M incl twist / signed axes",6000,8000,250,500,600,3000,2400,1800,2000,25,20,30,500,7850,true);
    string[] cases=["ULS1/static","ULS2/static"];
    var actions=cases.SelectMany(c=>Strips.SelectMany(s=>Zones.Select(z=>new CSiNET8PluginExample1.SlabFlatStripReview.Action(c,s,z,z=="Support"?-40:20,10,z=="Support"&&s=="XC"?500:300,z=="NearSpan"&&s=="YC"?400:300,"Independent signed strip calculation")))).ToArray();
    var mats=Strips.SelectMany(s=>new[]{"T","B"}.Select(f=>new Input(s,f,12,200,250,null,"reviewed minimum / pitch"))).ToArray();
    Punch[] punch=[new(cases[0],100,200,600,20,-15,1.3,1.2,"Independent transferred maximum / limit"),new(cases[1],125,190,-400,-15,20,null,null,"Reviewed net section shear / actions")];
    var r=Build(p,cases,actions,mats,punch);
    Need(r.Mats.Length==12&&r.Bands.Length==6,"Six strips and 12 physical faces");
    Need(r.Bands.Where(b=>b.Strip.StartsWith("X")).Sum(b=>b.Hi-b.Lo)==8000&&r.Bands.Where(b=>b.Strip.StartsWith("Y")).Sum(b=>b.Hi-b.Lo)==6000,"Exact non-overlap partition");
    var xt=r.Mats.Single(m=>m.Strip=="XC"&&m.Face=="T");
    Need(xt.Required==500&&xt.Governing.EndsWith("Support")&&r.Mats.Single(m=>m.Strip=="YC"&&m.Face=="B").Governing.EndsWith("NearSpan"),"Signed support vs span governing zone");
    Need(xt.Count==16&&Near(xt.First,2516)&&Near(xt.Last,5484)&&Near(xt.Pitch,2968d/15)&&Near(xt.Provided,1000*Math.PI*36/(2968d/15)),"Independent central strip full geometry");
    var left=r.Mats.Single(m=>m.Strip=="XML"&&m.Face=="T");
    Need(Near(xt.First-left.Last-12,20),"Exact interstrip transition clear distance");
    Need(Near(xt.FaceDepth,31)&&Near(r.Mats.Single(m=>m.Strip=="YC"&&m.Face=="B").FaceDepth,43),"Crossed layers and cover");
    Need(xt.Cut is null&&xt.CutMass is null&&Near(xt.InCellLength,6000)&&Near(xt.InCellMass,16*6000*Math.PI*36*7850/1e9),"Midspan continuous segments only, independent mass");
    Need(Near(r.Punching[0].Perimeter,3000)&&Near(r.Punching[0].AreaInside,560000)&&Near(r.Punching[0].AverageStress,1)&&r.Punching[0].Status=="EXCEEDS SUPPLIED LIMIT","Exact rectangular perimeter/average and reviewed exceeded limit");
    Need(r.Punching[1].Status.StartsWith("NOT CHECKED")&&Near(r.Punching[1].AverageStress,400000d/(3200*190)),"Signed reverse shear magnitude, no transfer basis no pass");
    Need(Build(p,cases,actions,mats,[]).Basis.Rows.Cast<System.Data.DataRow>().Any(x=>x[0].ToString()=="Punching"&&x[1].ToString()=="NOT CHECKED"),"Missing punching stays not checked");
    var lines=Drawing(r);Need(lines.Count(l=>l.Layer=="XC_T")==16&&lines.Count(l=>l.Layer=="PUNCH_REVIEW")==8&&lines.Any(l=>l.Layer=="XC_T"&&l.X==0&&l.X2==6000),"Physical continuous bars and two distinct perimeter traces");
    XNamespace ns="http://www.w3.org/2000/svg";Need(XDocument.Parse(Svg(r)).Descendants(ns+"line").Count()==lines.Length&&Dxf(r).Split("\r\n").Count(l=>l=="LINE")==lines.Length,"Actual SVG/DXF");
    Reject(()=>Build(p with{Reviewed=false},cases,actions,mats,punch));
    Reject(()=>Build(p with{XColumnStripWidth=9000},cases,actions,mats,punch));
    Reject(()=>Build(p with{XSupportBand=200},cases,actions,mats,punch));
    Reject(()=>Build(p,cases,actions.Skip(1).ToArray(),mats,punch));
    Reject(()=>Build(p,cases,actions.Select((a,i)=>i==0?a with{Moment=-20,TopSteel=0}:a).ToArray(),mats,punch));
    Reject(()=>Build(p,cases,actions,mats.Take(11).ToArray(),punch));
    Reject(()=>Build(p,cases,actions,mats.Select((m,i)=>i==0?m with{MaxPitch=20}:m).ToArray(),punch));
    Reject(()=>Build(p,cases,actions,mats.Select((m,i)=>i==0?m with{ReviewedCut=1000}:m).ToArray(),punch));
    Reject(()=>Build(p with{D=85},cases,actions,mats,punch));
    Reject(()=>Build(p,cases,actions,mats,[punch[0]]));
    Reject(()=>Build(p,cases,actions,mats,[punch[0] with{Offset=4000},punch[1]]));
    Reject(()=>Build(p,cases,actions,mats,[punch[0] with{ReviewedMaxStress=.8},punch[1]]));
    Reject(()=>Build(p,cases,actions,mats,[punch[0] with{ReviewedLimit=null},punch[1]]));
    Console.WriteLine($"PASS {n} interior flat-slab strip and punching evidence checks.");
 }
}
