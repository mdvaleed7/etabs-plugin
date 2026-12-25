using System.IO.Compression;
using System.Xml.Linq;
using CSiNET8PluginExample1;
using static CSiNET8PluginExample1.SlabOpeningReview;
internal static class OpeningPackageChecks
{
 internal static void Run()
 {
    int n=0;void Need(bool x,string why){if(!x)throw new Exception(why);n++;}
    var p=new SlabMatReview.Panel("O-SLAB","L2","S180",new string('d',64),"IS reviewed","Actual extents","axes","B1 B2 B3 B4","TwoWay",3000,6000,180,20,25,500,20,7850,true,true);
    var a=new SlabMatReview.ActionRow("ULS1",12.6,-6.68,20,15,216,216,216,216,"Independent opening-specific actions");
    var b=SlabMatReview.Build(p,[a.Key],[a],[new("XB",12,300,216,null,"reviewed"),new("XT",12,300,216,null,"reviewed"),new("YB",10,300,216,null,"reviewed"),new("YT",10,300,216,null,"reviewed")]);
    var h=new Opening("O1",900,2000,600,600,"actual geometry");var trims=Sides.SelectMany(s=>new[]{"T","B"}.Select(f=>new Trim(h.Id,s,f,1,s=="N"?50:100,100,200,200,180,70,"Reviewed trim"))).ToArray();
    var r=Build(b,[h],trims,200,100,"Reviewed geometry",true);
    using var output=new MemoryStream();try{SlabMatPackage.Write(output,b);throw new Exception("Uncut opening export returned.");}catch(InvalidDataException){n++;}
    Need(output.Length==0,"Uncut baseline cannot write package");
    SlabOpeningPackage.Write(output,r);output.Position=0;using var zip=new ZipArchive(output,ZipArchiveMode.Read);
    string Read(string name){using var st=zip.GetEntry(name)!.Open();using var sr=new StreamReader(st);return sr.ReadToEnd();}
    Need(zip.Entries.Count==5&&Read("READ-ME.txt").Contains(p.SourceHash),"Complete package with model source");
    Need(XDocument.Parse(Read("slab-openings-plan-section.svg")).Descendants().Any(e=>e.Attribute("class")?.Value=="SECTION_CONCRETE"),"SVG cut section");
    Need(Read("slab-openings-plan-section.dxf").Contains("TRIM_XT")&&Read("slab-openings-plan-section.dxf").Contains("NOT FOR CONSTRUCTION"),"DXF trim");
    Need(Read("opening-review.html").Contains("TRIM-O1-S-T-01")&&Read("opening-review.html").Contains("NOT CHECKED"),"HTML individual IDs/holds");
    using var w=new MemoryStream();using(var st=zip.GetEntry("opening-individual-bars.xlsx")!.Open())st.CopyTo(w);w.Position=0;using var wb=new ZipArchive(w,ZipArchiveMode.Read);
    string Sheet(string path){using var st=wb.GetEntry(path)!.Open();using var sr=new StreamReader(st);return sr.ReadToEnd();}
    Need(Sheet("xl/worksheets/sheet1.xml").Contains("XB-0008-01")&&Sheet("xl/worksheets/sheet2.xml").Contains("Opening O1")&&Sheet("xl/worksheets/sheet2.xml").Contains(p.SourceHash),"Excel bar/segment and opening source");
    Console.WriteLine($"PASS {n} opening package and uncut baseline block checks.");
 }
}
