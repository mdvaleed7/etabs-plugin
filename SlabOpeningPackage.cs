using System.IO.Compression;
using System.Text;
namespace CSiNET8PluginExample1;
internal static class SlabOpeningPackage
{
    internal static void Write(Stream output,SlabOpeningReview.Result r)
    {
        using var zip=new ZipArchive(output,ZipArchiveMode.Create,leaveOpen:true);
        void Text(string name,string content){using var s=zip.CreateEntry(name).Open();using var w=new StreamWriter(s,new UTF8Encoding(false));w.Write(content);}
        Text("slab-openings-plan-section.svg",SlabOpeningReview.Svg(r));Text("slab-openings-plan-section.dxf",SlabOpeningReview.Dxf(r));
        Text("READ-ME.txt",SlabOpeningReview.Notice+"\r\n"+r.Base.Panel.Id+" | "+r.Base.Panel.SourceHash+"\r\nIndividual geometric segments, retained in-panel lengths and reviewed straight trims; no external cut or fabrication approval.");
        using(var s=zip.CreateEntry("opening-individual-bars.xlsx").Open())ScheduleExport.WriteExcel(s,r.Schedule,r.Basis);
        using(var s=zip.CreateEntry("opening-review.html").Open())using(var w=new StreamWriter(s,new UTF8Encoding(false)))ScheduleExport.WriteStandaloneReport(w,r.Schedule,r.Basis,false);
    }
}
