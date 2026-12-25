using System.Data;
namespace CSiNET8PluginExample1;
internal static class ModelTablesTab { internal static DataTable Read(ETABSv1.cSapModel model,string key)=>throw new NotSupportedException(); }
internal static class MaterialOverrideEvidence
{
    internal const string Sentinel="UNREAD";
    internal static bool NativeEmptyFrameTable(ETABSv1.cSapModel m)=>throw new NotSupportedException();
    internal static bool Resolve(int rc,string raw,bool frame,bool empty,out string material,out bool readOnly)=>throw new NotSupportedException();
}
