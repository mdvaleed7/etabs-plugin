using System.IO.Compression;
using System.Text;
namespace CSiNET8PluginExample1;
internal static class SlabCantileverPackage
{
    internal static void Write(Stream output,SlabCantileverReview.Result r)
    {
        using var zip=new ZipArchive(output,ZipArchiveMode.Create,leaveOpen:true);
        void Text(string name,string content){using var s=zip.CreateEntry(name).Open();using var w=new StreamWriter(s,new UTF8Encoding(false));w.Write(content);}
        Text("cantilever-plans-section.svg",SlabCantileverReview.Svg(r));
        Text("cantilever-plans-section.dxf",SlabCantileverReview.Dxf(r));
        Text("READ-ME.txt",SlabCantileverReview.Notice+"\r\n"+r.Panel.Id+" | "+r.Panel.SourceHash+"\r\nStraight bar layout only; no bent/hooks/cage clash or fabrication approval.");
        using(var s=zip.CreateEntry("cantilever-schedule.xlsx").Open())ScheduleExport.WriteExcel(s,r.Schedule,r.Basis);
        using(var s=zip.CreateEntry("cantilever-review.html").Open())using(var w=new StreamWriter(s,new UTF8Encoding(false)))ScheduleExport.WriteStandaloneReport(w,r.Schedule,r.Basis,false);
    }
}
