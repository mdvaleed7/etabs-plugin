using CSiNET8PluginExample1;
using static CSiNET8PluginExample1.SpectrumApplyWorkflow;
internal static class SpectrumApplyChecks
{
    private sealed class Dummy : Port
    {
        public State Current;
        public int BackupCalls,Unlocks,Writes,Saves,Runs;
        public bool FailBackup,FailFirstWrite,FailRollback,FailRun,FailSave,StaleResults,ChangeNonTarget,ChangeHashOnWrite;
        private string hash="";
        public Dummy(State state)=>Current=state;
        public State Read()=>Current;
        public string Backup(string path,string expectedHash){BackupCalls++;if(FailBackup)throw new IOException("backup failed");return hash=expectedHash;}
        public string BackupHash(string path)=>hash;
        public void Unlock(){Unlocks++;Current=Current with{Locked=false,FinishedCases=StaleResults?Current.FinishedCases:[]};}
        public void WriteScaled(SpectrumIterationPlanning.Term value)
        {
            Writes++;Current=Current with{Scaled=value};
            if(ChangeHashOnWrite)Current=Current with{Hash=new string('Z',64)};
            if(ChangeNonTarget)Current=Current with{Unscaled=Current.Unscaled with{Factor=7}};
            if(FailFirstWrite&&Writes==1||FailRollback&&Writes>1)throw new IOException("write failed");
        }
        public void SaveWorkingCopy(){Saves++;if(FailSave&&Saves==1)throw new IOException("save failed");Current=Current with{Hash=new string(Saves==1?'B':'C',64)};}
        public void RunAnalysis(){Runs++;if(FailRun)throw new IOException("solver failed");Current=Current with{Locked=true,FinishedCases=Current.RunFlags};}
    }
    internal static void RunChecks()
    {
        int n=0;void Need(bool v,string m){if(!v)throw new Exception(m);n++;}
        string Fail(Action a){try{a();}catch(Exception e){n++;return e.Message;}throw new Exception("Expected stop");}
        string h=new('A',64);
        var un=new SpectrumIterationPlanning.Term("U1","F",1,"Global",0);var sc=un with{Factor=2};
        var o=new SpectrumIterationPlanning.Observation("working.edb","kN_m_C",h,"Run 1","EQX","Load:EQX=1","RS_SC","RS_UN","Modal",h,"Mass",h,1000,"reviewed mass and direction","reviewed target","rows","FX",100,sc,un,1000,800,400);
        var plan=SpectrumIterationPlanning.Plan(o,null);string[] cases=["EQX","RS_SC","RS_UN","Modal"];
        var state=new State(o.Model,o.Units,o.SavedHash,true,o.Modal,o.SetupDigest,o.MassDigest,o.StaticLoads,sc,un,cases,cases,cases);
        Dummy D()=>new(state);
        var good=D();var pending=Apply(good,plan,"backup.edb");
        Need(good.BackupCalls==1&&good.Unlocks==1&&good.Writes==1&&good.Saves==1&&good.Runs==0&&pending.Saved.Scaled.Factor==2.5&&pending.Saved.Unscaled.Factor==1,"Only target applied and read back after verified backup; no solver");
        var receipt=Run(good,pending);
        Need(good.Runs==1&&receipt.Finished.Locked&&receipt.Finished.FinishedCases.Length==4&&receipt.RunId.StartsWith("Helper-run-"),"Separate one-run receipt and exact finished cases");
        Fail(()=>Run(good,pending));Need(good.Runs==1,"Consumed approval cannot repeat");
        var stale=D();stale.Current=state with{Hash=new string('X',64)};Fail(()=>Apply(stale,plan,"backup.edb"));Need(stale.Unlocks==0&&stale.Writes==0,"Changed exact hash blocks mutation");
        var extra=D();extra.Current=state with{RunFlags=cases.Append("Extra").ToArray()};Fail(()=>Apply(extra,plan,"backup.edb"));Need(extra.BackupCalls==0,"Unexpected run flag held");
        var noBackup=D();noBackup.FailBackup=true;Fail(()=>Apply(noBackup,plan,"backup.edb"));Need(noBackup.Unlocks==0,"Failed backup cannot unlock");
        var failed=D();failed.FailFirstWrite=true;var f=Fail(()=>Apply(failed,plan,"backup.edb"));Need(failed.Writes==2&&failed.Current.Scaled==sc&&f.Contains("restored and read back"),"Partial target write rollback verified");
        var failSave=D();failSave.FailSave=true;f=Fail(()=>Apply(failSave,plan,"backup.edb"));Need(failSave.Writes==2&&failSave.Current.Scaled==sc&&f.Contains("restored and read back"),"Failed save restores previous factor");
        var rollback=D();rollback.FailFirstWrite=true;rollback.FailRollback=true;f=Fail(()=>Apply(rollback,plan,"backup.edb"));Need(f.Contains("Rollback NOT VERIFIED")&&f.Contains("backup.edb"),"Failed rollback retains explicit backup");
        var changed=D();changed.ChangeNonTarget=true;f=Fail(()=>Apply(changed,plan,"backup.edb"));Need(changed.Writes==1&&f.Contains("Rollback NOT VERIFIED"),"Non-target change prevents rollback write");
        var changedFile=D();changedFile.ChangeHashOnWrite=true;f=Fail(()=>Apply(changedFile,plan,"backup.edb"));Need(changedFile.Writes==1&&f.Contains("Rollback NOT VERIFIED"),"Changed saved hash during write prevents rollback overwrite");
        var old=D();old.StaleResults=true;Fail(()=>Apply(old,plan,"backup.edb"));Need(old.Runs==0,"Old target result status rejects stale apply");
        var solver=D();var pp=Apply(solver,plan,"backup.edb");solver.FailRun=true;Fail(()=>Run(solver,pp));Fail(()=>Run(solver,pp));Need(solver.Runs==1&&solver.Writes==1,"Failed solver no repeat or implicit rollback");
        var excess=D();Fail(()=>Apply(excess,plan with{Index=5},"backup.edb"));Need(excess.Writes==0,"Iteration cap");
        var tamper=D();Fail(()=>Apply(tamper,plan with{ProposedFactor=3},"backup.edb"));Need(tamper.Writes==0,"Tampered measured proposal rejects");
        Console.WriteLine($"PASS {n} fresh spectrum apply/run guard checks.");
    }
}
