using System.Xml.Linq;
using static CSiNET8PluginExample1.SlabCantileverReview;
internal static class SlabCantileverChecks
{
 internal static void Run()
 {
    int n=0;void Need(bool x,string why){if(!x)throw new Exception(why);n++;}
    void Reject(Action a){try{a();}catch(InvalidDataException){n++;return;}throw new Exception("Expected cantilever rejection");}
    bool Near(double x,double y)=>Math.Abs(x-y)<1e-8;
    var p=new Panel("C1","L2","S200",new string('b',64),"IS456 reviewed","actual dimensions","B17","Fixed root B17, three free edges","local X root to tip",2000,3000,200,500,25,25,500,20,7850,true);
    var a=new Row("ULS1/static/root",-26,23,400,200,200,200,10,3,"Independent 1m strip");
    var b=new Row("ULS2/static/root",6,-4,200,250,200,200,-1,-2,"Signed uplift reversal");
    var ids=new[]{a.Key,b.Key};
    MatInput[] m=[new("XT",12,200,220,400,380,"Reviewed top development"),new("YT",10,250,200,null,null,"Reviewed transverse"),new("XB",10,250,200,350,320,"Reviewed bottom development"),new("YB",10,250,200,null,null,"Reviewed transverse")];
    var r=Build(p,ids,[a,b],m,new("SLS1",-12,10,"Reviewed actual displacement and project limit"));
    var calc=Root(2,10,3);Need(Near(calc.M,-26)&&Near(calc.V,23),"Hand cantilever statics");
    calc=Root(2,-1,-2);Need(Near(calc.M,6)&&Near(calc.V,-4),"Hand reversal");
    var xt=r.Mats.Single(x=>x.Id=="XT");var xb=r.Mats.Single(x=>x.Id=="XB");var yt=r.Mats.Single(x=>x.Id=="YT");
    Need(xt.Governing==a.Key&&xt.Required==400&&xb.Governing==b.Key&&xb.Required==250,"Gravity top main and uplift bottom demand");
    Need(xt.Count==16&&Near(xt.Pitch,2938d/15)&&Near(xt.Provided,1000*Math.PI*36/(2938d/15)),"Independent top X count/pitch");
    Need(Near(xt.FaceDepth,31)&&Near(yt.FaceDepth,42),"X top outer, Y inner");
    Need(Near(xt.Cut,2375)&&Near(xt.Embed,400)&&Near(xt.Mass,16*2375*Math.PI*36*7850/1e9),"Reviewed straight root embed and weight");
    var drawing=Drawing(r);
    Need(drawing.Count(x=>x.Layer=="XT")==xt.Count&&drawing.Any(x=>x.Layer=="SECTION_XT"&&Near(x.X,-400)&&Near(x.X2,1975)),"Top main extends behind root");
    Need(drawing.Any(x=>x.Layer=="SECTION_XB"&&Near(x.X,-350)),"Bottom reversal bars anchored separately");
    Need(r.Basis.Rows.Cast<System.Data.DataRow>().Any(x=>x[0].ToString()=="SLS tip displacement"&&x[1].ToString()!.Contains("EXCEEDS SUPPLIED LIMIT")),"Reviewed deflection exceedance retained");
    Need(r.Basis.Rows.Cast<System.Data.DataRow>().Any(x=>x[0].ToString()=="One-way shear capacity"&&x[1].ToString()=="NOT CHECKED"),"No code shear claim");
    XNamespace ns="http://www.w3.org/2000/svg";Need(XDocument.Parse(Svg(r)).Descendants(ns+"line").Count()==drawing.Length&&Dxf(r).Split("\r\n").Count(x=>x=="LINE")==drawing.Length,"Actual SVG/DXF lines");
    Reject(()=>Build(p with{RootSupportId=""},ids,[a,b],m,null));
    Reject(()=>Build(p with{FixityBasis=""},ids,[a,b],m,null));
    Reject(()=>Build(p,ids,[a],m,null));
    Reject(()=>Build(p,ids,[a with{M=26},b],m,null));
    Reject(()=>Build(p,ids,[a with{RequiredTopX=0},b],m,null));
    Reject(()=>Build(p,ids,[a,b with{RequiredBottomX=0}],m,null));
    Reject(()=>Build(p,ids,[a with{TipDownward=null},b],m,null));
    Reject(()=>Build(p,ids,[a,b],[m[0] with{RootEmbed=300},m[1],m[2],m[3]],null));
    Reject(()=>Build(p,ids,[a,b],[m[0] with{RootEmbed=490},m[1],m[2],m[3]],null));
    Reject(()=>Build(p,ids,[a,b],[m[0],m[1] with{RootEmbed=200},m[2],m[3]],null));
    Reject(()=>Build(p with{D=80},ids,[a,b],m,null));
    Reject(()=>Build(p,ids,[a,b],m,new("SLS1",5,0,"reviewed")));
    Console.WriteLine($"PASS {n} cantilever root, geometry, anchorage and signed action checks.");
 }
}
