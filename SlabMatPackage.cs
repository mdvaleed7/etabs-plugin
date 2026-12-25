using System.IO.Compression;
using System.Text;
namespace CSiNET8PluginExample1;
internal static class SlabMatPackage
{
    internal static void Write(Stream output,SlabMatReview.Result r)
    {
        if(r.Panel.OpeningBase)throw new InvalidDataException("Opening baseline cannot be exported as uncut slab detail. Use opening/trim review.");
        using var zip=new ZipArchive(output,ZipArchiveMode.Create,leaveOpen:true);
        void WriteText(string name,string content){using var s=zip.CreateEntry(name).Open();using var w=new StreamWriter(s,new UTF8Encoding(false));w.Write(content);}
        WriteText("slab-plan.svg",SlabMatReview.Svg(r));WriteText("slab-plan.dxf",SlabMatReview.Dxf(r));
        WriteText("READ-ME.txt",SlabMatReview.Notice+"\r\n"+r.Panel.Id+" | "+r.Panel.SourceHash+"\r\nCut lengths/weights supplied by reviewer only; no shaped bars or fabrication approval.");
        using(var s=zip.CreateEntry("slab-mats-and-basis.xlsx").Open())ScheduleExport.WriteExcel(s,r.Schedule,r.Basis);
        using(var s=zip.CreateEntry("slab-review.html").Open())using(var w=new StreamWriter(s,new UTF8Encoding(false)))ScheduleExport.WriteStandaloneReport(w,r.Schedule,r.Basis,false);
    }
}
