using System.IO.Compression;
using System.Text;
namespace CSiNET8PluginExample1;
internal static class SlabFlatStripPackage
{
 internal static void Write(Stream output,SlabFlatStripReview.Result r)
 {
    using var zip=new ZipArchive(output,ZipArchiveMode.Create,leaveOpen:true);
    void Text(string name,string content){using var s=zip.CreateEntry(name).Open();using var w=new StreamWriter(s,new UTF8Encoding(false));w.Write(content);}
    Text("flat-slab-strip-plans.svg",SlabFlatStripReview.Svg(r));Text("flat-slab-strip-plans.dxf",SlabFlatStripReview.Dxf(r));
    Text("READ-ME.txt",SlabFlatStripReview.Notice+"\r\n"+r.Panel.Id+" | "+r.Panel.SourceHash+"\r\nCell limits are artificial midspan boundaries; bars continue into adjacent cells. In-cell quantities only; optional reviewed cut quantities are not a multi-cell total or fabrication approval.");
    using(var s=zip.CreateEntry("flat-slab-schedule.xlsx").Open())ScheduleExport.WriteExcel(s,r.Schedule,r.Basis);
    using(var s=zip.CreateEntry("flat-slab-review.html").Open())using(var w=new StreamWriter(s,new UTF8Encoding(false)))ScheduleExport.WriteStandaloneReport(w,r.Schedule,r.Basis,false);
 }
}
