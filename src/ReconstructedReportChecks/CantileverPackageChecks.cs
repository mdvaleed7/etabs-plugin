using System.IO.Compression;
using System.Xml.Linq;
using static CSiNET8PluginExample1.SlabCantileverReview;
using CSiNET8PluginExample1;
internal static class CantileverPackageChecks
{
 internal static void Run()
 {
    int n=0;void Need(bool ok,string why){if(!ok)throw new Exception(why);n++;}
    var p=new Panel("C1","L2","S200",new string('b',64),"IS reviewed","bounds","B17","Fixed root and free tip","axes",2000,3000,200,500,25,25,500,20,7850,true);
    var a=new Row("ULS1/static/root",-26,23,400,200,200,200,10,3,"Independent strip");
    var r=Build(p,[a.Key],[a],[new("XT",12,200,220,400,380,"reviewed"),new("XB",10,250,200,350,320,"reviewed"),new("YT",10,250,200,null,null,"reviewed"),new("YB",10,250,200,null,null,"reviewed")],null);
    using var s=new MemoryStream();SlabCantileverPackage.Write(s,r);s.Position=0;using var z=new ZipArchive(s,ZipArchiveMode.Read);
    string Read(string name){using var st=z.GetEntry(name)!.Open();using var sr=new StreamReader(st);return sr.ReadToEnd();}
    Need(z.Entries.Count==5,"Exact package outputs");
    Need(XDocument.Parse(Read("cantilever-plans-section.svg")).Descendants().Any(e=>e.Attribute("class")?.Value=="SECTION_XT"),"SVG includes actual top main section");
    Need(Read("cantilever-plans-section.dxf").Contains("SECTION_XT")&&Read("READ-ME.txt").Contains(p.SourceHash),"DXF section and source ID");
    Need(Read("cantilever-review.html").Contains("ULS1/static/root")&&Read("cantilever-review.html").Contains("NOT CHECKED"),"HTML basis and held checks");
    using var wb=new MemoryStream();using(var st=z.GetEntry("cantilever-schedule.xlsx")!.Open())st.CopyTo(wb);wb.Position=0;using var w=new ZipArchive(wb,ZipArchiveMode.Read);
    string Sheet(string name){using var st=w.GetEntry(name)!.Open();using var sr=new StreamReader(st);return sr.ReadToEnd();}
    Need(Sheet("xl/worksheets/sheet1.xml").Contains("2375")&&Sheet("xl/worksheets/sheet2.xml").Contains("ULS1/static/root")&&Sheet("xl/worksheets/sheet2.xml").Contains("B17"),"XLSX cut and exact source basis");
    Console.WriteLine($"PASS {n} cantilever export package checks.");
 }
}
