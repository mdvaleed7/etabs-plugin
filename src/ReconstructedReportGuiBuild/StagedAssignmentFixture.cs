// Exact documented CSI API method signatures; nonexecuting compile-only boundary.
namespace ETABSv1;
public sealed class StagedCasePort
{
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
