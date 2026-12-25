using System.Data;
using static CSiNET8PluginExample1.StagedConstructionPlanning;
internal static class StagedChecks
{
    internal static void Run()
    {
        int n=0;void Need(bool ok,string note){if(!ok)throw new Exception(note);n++;}
        void Reject(Action a){try{a();}catch(InvalidDataException){n++;return;}throw new Exception("Expected stage rejection");}
        var b=new Basis("working.edb","kN_m_C",new string('A',64),"ELASTIC_SC","TIMED_SC","Reviewed material and load schedule","2026-12-25T00:00:00Z");
        Material[] m=[new("M40",40,32000,"cube MPa, reviewed basis","CEB-FIP 2010","Normal",65,300,1,1,3,3,true,"Reviewed concrete sheet")];
        Group[] g=[new("Core",[new("Area","W1","M40")]),new("Floor",[new("Frame","B1","M40"),new("Area","S1","M40")])];
        Stage[] s=[new(1,"Core activation",3,false),new(2,"Floor activation and core dead",3,true),new(3,"Floor dead + SDL",30,true),new(4,"Creep observation",365,true)];
        Operation[] o=[new(1,1,"Add","Core","",null,0,"Core cast day 0"),new(2,1,"Load","Core","DEAD",1,null,"Core dead explicit"),
            new(2,2,"Add","Floor","",null,3,"Floor cast day 3"),new(3,1,"Load","Floor","DEAD",1,null,"Floor dead explicit"),
            new(3,2,"Load","Floor","SDL",.5,null,"Sustained finishes"),new(4,1,"Wait","","",null,null,"Creep/shrink review")];
        var cases=new HashSet<string>(StringComparer.OrdinalIgnoreCase){"DEAD"};var patterns=new HashSet<string>{"DEAD","SDL"};
        Plan Make(Material[]? materials=null,Group[]? groups=null,Stage[]? stages=null,Operation[]? operations=null,Basis? basis=null)=>
            Build(basis??b,materials??m,groups??g,stages??s,operations??o,cases,patterns);
        var plan=Make();
        Need(plan.Operations[1].StartDay==3&&plan.Operations[1].AgeDay==3&&plan.Operations[3].StartDay==6&&plan.Operations[3].AgeDay==3,"Independent cumulative time and concrete loading ages");
        Need(plan.Operations[^1].StartDay==36&&plan.Operations[^1].ActiveMembers==3&&plan.Stages[^1].Output,"Explicit long wait and final member roster");
        var report=Register(plan);
        Need(report.AsEnumerable().Count(r=>r["Section"].ToString()=="Operation")==2*o.Length&&report.AsEnumerable().Count(r=>r["Section"].ToString()=="Case"&&r["Evidence"].ToString()!.Contains(plan.OperationDigest))==2,"Identical elastic/timed operation digest; two ledgers");
        Need(report.AsEnumerable().Count(r=>r["Section"].ToString()=="Stage")==2*s.Length&&report.AsEnumerable().Where(r=>r["Section"].ToString()=="Operation").All(r=>r.IsNull("Duration days")),"Stage duration entered once, not repeated across operations");
        Need(Html(plan).Contains("PLAN ONLY")&&Html(plan).Contains("Strength 40 MPa")&&Html(plan).Contains("No implicit self-weight"),"Material evidence and scope exported");
        Reject(()=>Make(operations:o.Where(x=>x.Group!="Core"||x.Kind!="Load").ToArray()));
        Reject(()=>Make(operations:o.Select(x=>x.Kind=="Load"&&x.Group=="Core"?x with{Stage=1,Sequence=2}:x).ToArray()));
        Reject(()=>Make(operations:o.Select(x=>x.Kind=="Load"&&x.Group=="Core"?x with{Pattern="UNKNOWN"}:x).ToArray()));
        Reject(()=>Make(operations:o.Select(x=>x.Kind=="Load"&&x.Group=="Core"?x with{Factor=-1}:x).ToArray()));
        Reject(()=>Make(groups:[g[0],g[1] with{Members=[new("Area","W1","M40")]}]));
        Reject(()=>Make(materials:[m[0] with{TimeModel="Unknown"}]));
        Reject(()=>Make(materials:[m[0] with{HumidityPercent=0}]));
        Reject(()=>Make(materials:[m[0] with{CreepFactor=0,ShrinkFactor=0,StrengthGain=false}]));
        Reject(()=>Make(stages:s.Select(x=>x.Number==4?x with{Output=false}:x).ToArray()));
        Reject(()=>Make(basis:b with{ElasticCase="DEAD"}));
        Reject(()=>Make(basis:b with{ElasticCase=b.TimedCase.ToLowerInvariant()}));
        Reject(()=>Make(basis:b with{SavedHash="UNKNOWN"}));
        Reject(()=>Make(operations:o.Select(x=>x.Kind=="Add"&&x.Group=="Floor"?x with{CastDay=4}:x).ToArray()));
        Reject(()=>Make(operations:o.Append(new(3,3,"Add","Core","",null,0,"duplicate")).ToArray()));
        Reject(()=>Make(operations:o.Append(new(3,3,"Load","Floor","SDL",.2,null,"duplicate")).ToArray()));
        var more=o.Where(x=>x.Kind!="Wait").Append(new(4,1,"Load","Floor","SDL",-.2,null,"Review incremental unloading")).ToArray();
        Need(Math.Abs(Make(operations:more).Operations[^1].CumulativeFactor!.Value-.3)<1e-9,"Explicit negative increment only against prior factor");
        Console.WriteLine($"PASS {n} fresh staged construction authoring checks.");
    }
}
