using System.Data;
using System.Text.Json;
using System.Security.Cryptography;
using ETABSv1;
using static CSiNET8PluginExample1.StagedAssignmentEvidence;
namespace CSiNET8PluginExample1;
internal static class StagedAssignmentNative
{
    private static InvalidDataException Bad(string s)=>new("Staged setup NOT CHECKED: "+s);
    internal sealed record Pair(CaseSnapshot Elastic,CaseSnapshot Timed,string Digest,ReportSource Source,DataTable Detail);
    internal static Pair ReadPair(cSapModel model,string elastic,string timed)
    {
        if(string.IsNullOrWhiteSpace(elastic)||string.IsNullOrWhiteSpace(timed))throw Bad("Supply exact named existing cases.");
        ReportSource source=ReportSource.Read(model);
        if(source.DiskSha256.Length!=64)throw Bad("Save actual model before paired setup review.");
        void Check(int code,string name){if(code!=0)throw Bad(name+" (CSI "+code+")");}
        var a=ReadCase(model,elastic);var b=ReadCase(model,timed);string digest=Compare(a,b);
        // Recheck group identity and nonoverlap in the actual source, not just group names.
        HashSet<string> members=new(StringComparer.OrdinalIgnoreCase);List<string> groupRows=[];
        foreach(string g in a.Stages.SelectMany(s=>s.Operations).Select(o=>o.ObjectName).Distinct(StringComparer.Ordinal))
        {
            int n=0;int[] types=[];string[] ids=[];Check(model.GroupDef.GetAssignments(g,ref n,ref types,ref ids),"Read actual group "+g);
            if(n<1||types.Length!=n||ids.Length!=n||Enumerable.Range(0,n).Any(k=>types[k] is not(2 or 5)||string.IsNullOrWhiteSpace(ids[k])||!members.Add(types[k]+":"+ids[k])))throw Bad("Unsupported/duplicate/overlapping group membership.");
            groupRows.AddRange(Enumerable.Range(0,n).Select(k=>g+" | "+types[k]+":"+ids[k]));
        }
        if(source!=ReportSource.Read(model))throw Bad("Model source/units/lock/hash changed during paired setup read.");
        digest=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new{StageDigest=digest,Groups=groupRows.OrderBy(x=>x,StringComparer.Ordinal).ToArray()})));
        var t=Table("Existing staged pair — matching readback fields only");
        foreach(var c in new[]{a,b})
        {
            t.Rows.Add(c.Name,null,null,null,null,null,null,null,null,null,null,null,null,"Time effects "+c.Timed+" | "+JsonSerializer.Serialize(c.Options));
            foreach(var s in c.Stages)
            {
                t.Rows.Add(c.Name,s.Number,s.Duration,s.Output,s.OutputName,s.Comment,null,null,null,null,null,null,null,"Native stage definition");
                foreach(var o in s.Operations)t.Rows.Add(c.Name,s.Number,null,null,null,null,o.Code,o.ObjectType,o.ObjectName,o.Age,o.LoadType,o.LoadName,o.Factor,"Native raw operation fields; irrelevant fields ignored for matching.");
            }
        }
        foreach(string g in groupRows)t.Rows.Add(null,null,null,null,null,null,null,null,null,null,null,null,null,"Actual current group member "+g);
        t.Rows.Add(null,null,null,null,null,null,null,null,null,null,null,null,null,"Matching compared fields SHA256 "+digest+" | "+source.Path+" | saved SHA "+source.DiskSha256+" | Material property values/actual ageing, stage activation physics and solver result engineering remain NOT CHECKED.");
        return new(a,b,digest,source,t);
    }
    internal static CaseSnapshot ReadCase(cSapModel model,string name)
        {
            var api=model.LoadCases.StaticNonlinearStaged;
            void Check(int code,string label){if(code!=0)throw Bad(label+" (CSI "+code+")");}
            int count=0;double[] dur=[];bool[] output=[];string[] labels=[],comments=[];bool time=false;
            Check(api.GetStageDefinitions_2(name,ref count,ref dur,ref output,ref labels,ref comments),"Stage definitions "+name);
            Check(api.GetMaterialNonlinearity(name,ref time),"Time material toggle "+name);
            if(count<1||count>2000||new Array[]{dur,output,labels,comments}.Any(a=>a.Length!=count))throw Bad("Incomplete native stage definitions.");
            string initial="",mass="";int geom=0,hinge=0,save=0,min=0,minTD=0,steps=0,failed=0,cs=0,nr=0,lines=0,target=0;double conv=0,eventTol=0,lineTol=0,lineFactor=0,targetTol=0,targetFactor=0;bool evt=false,nostop=false;
            Check(api.GetInitialCase(name,ref initial),"Initial case");Check(api.GetMassSource(name,ref mass),"Mass source");Check(api.GetGeometricNonlinearity(name,ref geom),"Geometric nonlinearity");Check(api.GetHingeUnloading(name,ref hinge),"Hinge unloading");
            Check(api.GetResultsSaved(name,ref save,ref min,ref minTD),"Saved result options");
            Check(api.GetSolControlParameters(name,ref steps,ref failed,ref cs,ref nr,ref conv,ref evt,ref eventTol,ref lines,ref lineTol,ref lineFactor),"Solver controls");
            Check(api.GetTargetForceParameters(name,ref targetTol,ref target,ref targetFactor,ref nostop),"Target force controls");
            List<NativeStage> stages=[];
            for(int k=0;k<count;k++)
            {
                int stage=k+1,n=0;int[] op=[];string[] ot=[],on=[],lt=[],ln=[];double[] age=[],sf=[];
                Check(api.GetStageData_2(name,ref stage,ref n,ref op,ref ot,ref on,ref age,ref lt,ref ln,ref sf),"Stage "+stage+" operation data");
                if(stage!=k+1||n<0||n>100000||new Array[]{op,ot,on,age,lt,ln,sf}.Any(a=>a.Length!=n))throw Bad("Incomplete native operation arrays.");
                stages.Add(new(stage,dur[k],output[k],labels[k]??"",comments[k]??"",Enumerable.Range(0,n).Select(z=>new NativeOperation(op[z],ot[z]??"",on[z]??"",age[z],lt[z]??"",ln[z]??"",sf[z])).ToArray()));
            }
            return new(name,time,new(initial??"",mass??"",geom,hinge,save,min,minTD,steps,failed,cs,nr,conv,evt,eventTol,lines,lineTol,lineFactor,targetTol,target,targetFactor,nostop),stages.ToArray());
        }
}
