// Exact documented CSI API method signatures; nonexecuting compile-only boundary.
namespace ETABSv1;
public sealed class StagedCasePort
{
    public int SetCase(string name)=>throw new NotSupportedException();
    public int SetMaterialNonlinearity(string name,bool timed)=>throw new NotSupportedException();
    public int SetGeometricNonlinearity(string name,int geom)=>throw new NotSupportedException();
    public int SetResultsSaved(string name,int opt,int min,int minTD)=>throw new NotSupportedException();
    public int SetStageDefinitions_2(string name,int count,ref double[] duration,ref bool[] output,ref string[] labels,ref string[] comments)=>throw new NotSupportedException();
    public int SetStageData_2(string name,int stage,int count,ref int[] op,ref string[] types,ref string[] objects,ref double[] ages,ref string[] mt,ref string[] mn,ref double[] sf)=>throw new NotSupportedException();
    public int GetStageDefinitions_2(string name,ref int n,ref double[] d,ref bool[] o,ref string[] labels,ref string[] c)=>throw new NotSupportedException();
    public int GetStageData_2(string name,ref int s,ref int n,ref int[] op,ref string[] ot,ref string[] on,ref double[] age,ref string[] lt,ref string[] ln,ref double[] sf)=>throw new NotSupportedException();
    public int GetMaterialNonlinearity(string name,ref bool flag)=>throw new NotSupportedException();
    public int GetInitialCase(string name,ref string initial)=>throw new NotSupportedException();
    public int GetMassSource(string name,ref string mass)=>throw new NotSupportedException();
    public int GetGeometricNonlinearity(string name,ref int geom)=>throw new NotSupportedException();
    public int GetHingeUnloading(string name,ref int hinge)=>throw new NotSupportedException();
    public int GetResultsSaved(string name,ref int save,ref int min,ref int minTD)=>throw new NotSupportedException();
    public int GetSolControlParameters(string name,ref int steps,ref int failed,ref int cs,ref int nr,ref double conv,ref bool evt,ref double eventTol,ref int lines,ref double lineTol,ref double lineFactor)=>throw new NotSupportedException();
    public int GetTargetForceParameters(string name,ref double targetTol,ref int target,ref double targetFactor,ref bool nostop)=>throw new NotSupportedException();
}
