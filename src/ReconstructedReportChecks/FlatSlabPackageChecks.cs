using System.IO.Compression;
using System.Xml.Linq;
using CSiNET8PluginExample1;
using static CSiNET8PluginExample1.SlabFlatStripReview;
internal static class FlatSlabPackageChecks
{
 internal static void Run()
 {
    int n=0;void Need(bool x,string why){if(!x)throw new Exception(why);n++;}
    var p=new Panel("F1","L1","S250",new string('c',64),"IS456 reviewed","Midspan boundaries","C1","C2 C3 C4 C5 adjacent regular continuous bays","effective M/axes",6000,8000,250,500,600,3000,2400,1800,2000,25,20,30,500,7850,true);
    string[] cases=["ULS1/static"];
    var a=Strips.SelectMany(s=>Zones.Select(z=>new CSiNET8PluginExample1.SlabFlatStripReview.Action(cases[0],s,z,z=="Support"?-40:20,10,300,300,"Reviewed"))).ToArray();
    var m=Strips.SelectMany(s=>new[]{"T","B"}.Select(f=>new Input(s,f,12,200,250,null,"reviewed"))).ToArray();
    var r=Build(p,cases,a,m,[new(cases[0],100,200,600,20,-15,1.3,1.2,"External reviewed evidence")]);
    using var s=new MemoryStream();SlabFlatStripPackage.Write(s,r);s.Position=0;using var zip=new ZipArchive(s,ZipArchiveMode.Read);
    string Read(string name){using var st=zip.GetEntry(name)!.Open();using var sr=new StreamReader(st);return sr.ReadToEnd();}
    Need(zip.Entries.Count==5&&Read("READ-ME.txt").Contains(p.SourceHash),"Complete package, model hash");
    Need(XDocument.Parse(Read("flat-slab-strip-plans.svg")).Descendants().Any(e=>e.Attribute("class")?.Value=="PUNCH_REVIEW"),"SVG physical punching perimeter");
    Need(Read("flat-slab-strip-plans.dxf").Contains("XC_T")&&Read("flat-slab-strip-plans.dxf").Contains("NOT FOR CONSTRUCTION"),"DXF bar geometry");
    Need(Read("flat-slab-review.html").Contains("EXCEEDS SUPPLIED LIMIT")&&Read("flat-slab-review.html").Contains("NOT CHECKED"),"HTML punching status and limits");
    using var w=new MemoryStream();using(var st=zip.GetEntry("flat-slab-schedule.xlsx")!.Open())st.CopyTo(w);w.Position=0;using var wb=new ZipArchive(w,ZipArchiveMode.Read);
    string Sheet(string path){using var st=wb.GetEntry(path)!.Open();using var sr=new StreamReader(st);return sr.ReadToEnd();}
    Need(Sheet("xl/worksheets/sheet1.xml").Contains("XC")&&Sheet("xl/worksheets/sheet2.xml").Contains("EXCEEDS SUPPLIED LIMIT")&&Sheet("xl/worksheets/sheet2.xml").Contains(p.SourceHash),"XLSX mats and reviewed action/punch basis");
    Console.WriteLine($"PASS {n} flat slab actual export package checks.");
 }
}
