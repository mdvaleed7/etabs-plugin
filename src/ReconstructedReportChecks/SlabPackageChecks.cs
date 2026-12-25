using System.IO.Compression;
using System.Xml.Linq;
using CSiNET8PluginExample1;
using static CSiNET8PluginExample1.SlabMatReview;
internal static class SlabPackageChecks
{
    internal static void Run()
    {
        int n=0;void Check(bool good,string meaning){if(!good)throw new Exception(meaning);n++;}
        var p=new Panel("P01","L1","S180",new string('a',64),"IS reviewed","bounds","axes","B1 B2 B3 B4","TwoWay",3000,6000,180,20,25,500,20,7850,true);
        var row=new ActionRow("ULS1/S1/mid",12,7,-22,15,216,216,216,216,"reviewed case/step");
        var r=Build(p,[row.Key],[row],[new("XB",12,300,216,null,"reviewed"),new("XT",12,300,216,3100,"reviewed cut"),new("YB",10,300,216,null,"reviewed"),new("YT",10,300,216,null,"reviewed")]);
        using var stream=new MemoryStream();SlabMatPackage.Write(stream,r);stream.Position=0;
        using var zip=new ZipArchive(stream,ZipArchiveMode.Read);
        Check(zip.Entries.Count==5,"Exact complete output package");
        string Read(string name){using var s=zip.GetEntry(name)!.Open();using var sr=new StreamReader(s);return sr.ReadToEnd();}
        Check(XDocument.Parse(Read("slab-plan.svg")).Descendants().Count(e=>e.Name.LocalName=="line")==72,"Package SVG actual lines");
        Check(Read("slab-plan.dxf").Contains("NOT FOR CONSTRUCTION")&&Read("READ-ME.txt").Contains(p.SourceHash),"CAD notice and model source hash");
        Check(Read("slab-review.html").Contains("Bound result/basis SHA256")&&Read("slab-review.html").Contains("ULS1/S1/mid")&&Read("slab-review.html").Contains("NOT CHECKED"),"HTML export preserves basis and held checks");
        using var workbookStream=new MemoryStream();using(var s=zip.GetEntry("slab-mats-and-basis.xlsx")!.Open())s.CopyTo(workbookStream);workbookStream.Position=0;
        using var workbook=new ZipArchive(workbookStream,ZipArchiveMode.Read);
        string Sheet(string path){using var s=workbook.GetEntry(path)!.Open();using var reader=new StreamReader(s);return reader.ReadToEnd();}
        Check(XDocument.Parse(Sheet("xl/worksheets/sheet1.xml")).Descendants().Any(e=>e.Value=="XT")&&Sheet("xl/worksheets/sheet1.xml").Contains("3100"),"XLSX actual schedule including cut basis");
        Check(Sheet("xl/worksheets/sheet2.xml").Contains(p.SourceHash)&&Sheet("xl/worksheets/sheet2.xml").Contains("ULS1/S1/mid"),"XLSX exact action/hash basis second sheet");
        Console.WriteLine($"PASS {n} actual slab export package checks.");
    }
}
