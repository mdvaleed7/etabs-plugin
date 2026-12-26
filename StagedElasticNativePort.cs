using System.Security.Cryptography;
using ETABSv1;
using static CSiNET8PluginExample1.StagedAssignmentEvidence;
using static CSiNET8PluginExample1.StagedElasticApplyWorkflow;
namespace CSiNET8PluginExample1;
/// <summary>Fresh elastic setup only, using existing typed staged setter/getter signatures. No material definitions, run flags, save or solver calls.</summary>
internal sealed class StagedElasticNativePort(cSapModel model,ReportSource originalSource,Func<State> read):Port
{
    private static void Check(int code,string msg){if(code!=0)throw new InvalidOperationException(msg+" (CSI "+code+")");}
    private void Guard(){var s=ReportSource.Read(model);if(s!=originalSource||s.Locked)throw new InvalidOperationException("Saved unlocked working copy source changed.");}
    public State Read()=>read();
    public string BackupHash(string path){using var f=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite);return Convert.ToHexString(SHA256.HashData(f));}
    public string Backup(string path,string expectedHash)
    {
        Guard();if(BackupHash(originalSource.Path)!=expectedHash)throw new InvalidOperationException("Working EDB hash changed.");
        File.Copy(originalSource.Path,path,false);string hash=BackupHash(path);if(hash!=expectedHash)throw new InvalidOperationException("Working copy backup mismatch.");
        return hash;
    }
    public void Create(string name){Guard();Check(model.LoadCases.StaticNonlinearStaged.SetCase(name),"Create fresh elastic case");}
    public void Configure(string name,int geom)
    {
        Guard();var api=model.LoadCases.StaticNonlinearStaged;
        Check(api.SetMaterialNonlinearity(name,false),"Disable time-dependent material effects for elastic case");
        Guard();Check(api.SetGeometricNonlinearity(name,geom),"Set reviewed geometric nonlinearity");
        Guard();Check(api.SetResultsSaved(name,1,1,1),"Set reviewed end-stage result mode");
    }
    public void Define(string name,NativeStage[] stages)
    {
        Guard();double[] duration=stages.Select(s=>s.Duration).ToArray();bool[] output=stages.Select(s=>s.Output).ToArray();
        string[] labels=stages.Select(s=>s.OutputName).ToArray(),comments=stages.Select(s=>s.Comment).ToArray();
        Check(model.LoadCases.StaticNonlinearStaged.SetStageDefinitions_2(name,stages.Length,ref duration,ref output,ref labels,ref comments),"Set exact reviewed stages");
    }
    public void Stage(string name,NativeStage stage)
    {
        Guard();var api=model.LoadCases.StaticNonlinearStaged;
        if(stage.Operations.Length==0)
        {
            int i=stage.Number,n=0;int[] op=[];string[] ot=[],on=[],lt=[],ln=[];double[] age=[],sf=[];
            Check(api.GetStageData_2(name,ref i,ref n,ref op,ref ot,ref on,ref age,ref lt,ref ln,ref sf),"Check positive-duration wait stage has no operations");
            if(i!=stage.Number||n!=0)throw new InvalidOperationException("Wait stage contains unexpected operations.");
            return;
        }
        int[] ops=stage.Operations.Select(o=>o.Code).ToArray();string[] types=stage.Operations.Select(o=>o.ObjectType).ToArray(),objects=stage.Operations.Select(o=>o.ObjectName).ToArray(),
            mt=stage.Operations.Select(o=>o.LoadType).ToArray(),mn=stage.Operations.Select(o=>o.LoadName).ToArray();
        double[] ages=stage.Operations.Select(o=>o.Age).ToArray(),factors=stage.Operations.Select(o=>o.Factor).ToArray();
        Check(api.SetStageData_2(name,stage.Number,ops.Length,ref ops,ref types,ref objects,ref ages,ref mt,ref mn,ref factors),"Set reviewed stage "+stage.Number);
    }
    public CaseSnapshot ReadCase(string name){Guard();return StagedAssignmentNative.ReadCase(model,name);}
    public void DeleteNew(string name){Guard();Check(model.LoadCases.Delete(name),"Remove only failed newly-created case");}
}
