namespace ETABSv1;
public enum eItemType{Objects}
public partial class cSapModel { public DesignConcretePort DesignConcrete=>throw new NotSupportedException(); }
public class DesignConcretePort
{
    public bool GetResultsAvailable()=>throw new NotSupportedException();
    public int GetSummaryResultsBeam(string beam,ref int n,ref string[] frames,ref double[] d,ref string[] tc,ref double[] top,ref string[] bc,ref double[] bottom,ref string[] vc,ref double[] shear,ref string[] lc,ref double[] lng,ref string[] xc,ref double[] transverse,ref string[] errors,ref string[] warnings,eItemType type)=>throw new NotSupportedException();
}
