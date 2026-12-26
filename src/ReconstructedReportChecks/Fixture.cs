// Non-executing provenance boundary; no ETABS runtime.
namespace ETABSv1;
public enum eUnits{kN_m_C}
public partial class cSapModel
{
    public string GetModelFilename(bool fullPath=false)=>throw new NotSupportedException();
    public int GetVersion(ref string version,ref double number)=>throw new NotSupportedException();
    public eUnits GetPresentUnits()=>throw new NotSupportedException();
    public bool GetModelIsLocked()=>throw new NotSupportedException();
}
