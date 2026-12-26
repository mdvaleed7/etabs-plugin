// Compile-only non-running native read-port; production class remains EtabsMeshReadPort.
namespace CSiNET8PluginExample1;
internal sealed class EtabsMeshReadPort:MeshDesignerEngine.IReadPort
{
    internal EtabsMeshReadPort(ETABSv1.cSapModel model)=>throw new NotSupportedException();
    internal string SelectedArea()=>throw new NotSupportedException();
    internal string[] AreaNames()=>throw new NotSupportedException();
    public MeshDesignerEngine.ModelStamp Stamp()=>throw new NotSupportedException();
    public MeshDesignerEngine.Scope Read(string exactArea)=>throw new NotSupportedException();
}
