using CSiNET8PluginExample1;
using static CSiNET8PluginExample1.StagedConstructionPlanning;
using static CSiNET8PluginExample1.StagedAssignmentEvidence;
using static CSiNET8PluginExample1.StagedElasticApplyWorkflow;
internal static class StagedElasticApplyChecks
{
    private sealed class Fake(State original):Port
    {
        internal State Current=original;private readonly string originalHash=original.Hash;internal List<string> Calls=[];internal bool BackupWrong,FailStage,StaleOnFailure,WrongReadback,FailCreate,OriginalChanges;
        private NativeStage[] stages=[];private int geom;private string target="";
        public State Read()=>Current;
        public string Backup(string path,string hash){Calls.Add("backup");return BackupWrong?"bad":hash;}
        public string BackupHash(string path)=>path.EndsWith("original.edb")?new string(OriginalChanges&&Calls.Contains("create")?'C':'B',64):originalHash;
        public void Create(string name){Calls.Add("create");if(FailCreate)throw new InvalidOperationException("Create failed");target=name;Current=Current with{Cases=[..Current.Cases,name]};}
        public void Configure(string name,int g){Calls.Add("configure");geom=g;}
        public void Define(string name,NativeStage[] s){Calls.Add("define");stages=s.ToArray();}
        public void Stage(string name,NativeStage s){Calls.Add("stage"+s.Number);if(FailStage&&s.Number==2){if(StaleOnFailure)Current=Current with{Units="N_mm_C"};throw new InvalidOperationException("stage failed");}}
        public CaseSnapshot ReadCase(string name){Calls.Add("readback");var options=new Controls("","MASS",geom,1,1,1,1,100,20,20,20,1e-6,true,1e-3,5,.1,1,.001,10,1,false);
            return new(target,false,options,WrongReadback?[stages[0],stages[1] with{Operations=[stages[1].Operations[0] with{Factor=.5}]},..stages.Skip(2)]:stages);}
        public void DeleteNew(string name){Calls.Add("delete "+name);Current=Current with{Cases=Current.Cases.Where(x=>x!=name).ToArray()};}
    }
    internal static void Run()
    {
        int n=0;void Need(bool q,string msg){if(!q)throw new Exception(msg);n++;}
        void Reject(Action a){try{a();throw new Exception("Expected staged apply hold");}catch(Exception ex)when(ex is InvalidDataException or InvalidOperationException){n++;}}
        string path=System.IO.Path.GetFullPath("working.edb"),orig=System.IO.Path.GetFullPath("original.edb"),backup=System.IO.Path.GetFullPath("backup.edb");
        var groups=new[]{new Group("G",[new Member("Frame","B1","M")])};
        var material=new[]{new Material("M",35,30000,"cube","CEB-FIP 2010","Normal",60,250,1,1,3,3,true,"Reviewed")};
        var p=Build(new(path,"kN_m_C",new string('A',64),"Elastic","Timed","Independent review","2026-12-25T00:00:00Z"),material,groups,[new(1,"Add",5,false),new(2,"Load",7,true),new(3,"Wait",30,true)],
            [new(1,1,"Add","G","",null,-3.5,"Cast"),new(2,1,"Load","G","DL",1,null,"Load"),new(3,1,"Wait","","",null,null,"Wait")],new HashSet<string>{"DEAD"},new HashSet<string>{"DL"});
        var before=new State(path,p.Basis.Units,p.Basis.SavedHash,false,groups,["DL"],["DEAD"]);
        var approval=new Approval(p,before,orig,backup,1,true,true);
        var f=new Fake(before);var r=Apply(f,approval);
        Need(r.CaseName=="Elastic"&&r.BackupHash==before.Hash&&r.OriginalHash==new string('B',64)&&!r.Readback.Timed,"Only fresh elastic case with verified original and backup hashes");
        Need(f.Calls.SequenceEqual(new[]{"backup","create","configure","define","stage1","stage2","stage3","readback"})&&f.Current.Cases.SequenceEqual(new[]{"DEAD","Elastic"}),"Exact operation order, existing case preserved; no material/time/solver/save calls");
        Need(r.Readback.Stages[0].Operations[0].Age==3.5&&r.Readback.Stages[1].Operations[0].Code==4&&r.Readback.Stages[2].Operations.Length==0,"Native code 1 age, 4 explicit load and duration-only wait retained");
        var bad=new Fake(before){BackupWrong=true};Reject(()=>Apply(bad,approval));Need(!bad.Calls.Contains("create"),"Backup mismatch prevents write");
        Reject(()=>Apply(new Fake(before),approval with{Disposable=false}));
        Reject(()=>Apply(new Fake(before),approval with{ReviewedExistingElasticProperties=false}));
        Reject(()=>Apply(new Fake(before),approval with{OriginalPath=path}));
        Reject(()=>Apply(new Fake(before),approval with{BackupPath=orig}));
        Reject(()=>Apply(new Fake(before with{Locked=true}),approval));
        Reject(()=>Apply(new Fake(before with{Patterns=["OTHER"]}),approval));
        Reject(()=>Apply(new Fake(before),approval with{Plan=p with{OperationDigest="tampered"}}));
        var fail=new Fake(before){FailStage=true};Reject(()=>Apply(fail,approval));Need(fail.Calls.Contains("delete Elastic")&&fail.Current.Cases.SequenceEqual(before.Cases),"Failure cleanup removes only newly-created case and verifies original roster");
        var wrong=new Fake(before){WrongReadback=true};Reject(()=>Apply(wrong,approval));Need(wrong.Calls.Contains("delete Elastic"),"Mismatched load-factor readback triggers exact cleanup");
        var stale=new Fake(before){FailStage=true,StaleOnFailure=true};Reject(()=>Apply(stale,approval));Need(!stale.Calls.Any(x=>x.StartsWith("delete")),"Changed source holds destructive cleanup");
        var failedCreate=new Fake(before){FailCreate=true};Reject(()=>Apply(failedCreate,approval));Need(!failedCreate.Calls.Any(x=>x.StartsWith("delete")),"Creation failed without new case; no deletion");
        var touchedOriginal=new Fake(before){OriginalChanges=true};Reject(()=>Apply(touchedOriginal,approval));Need(!touchedOriginal.Calls.Any(x=>x.StartsWith("delete")),"Changed original file hash holds cleanup and success");
        Console.WriteLine($"PASS {n} fresh staged elastic authoring/rollback contract checks.");
    }
}
