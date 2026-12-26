namespace CSiNET8PluginExample1;
internal static class SpectrumApplyWorkflow
{
    internal const int MaxApprovedChanges=4;
    internal sealed record State(string Path,string Units,string Hash,bool Locked,string Modal,string SetupDigest,string MassDigest,string StaticLoads,
        SpectrumIterationPlanning.Term Scaled,SpectrumIterationPlanning.Term Unscaled,string[] RunFlags,string[] SelectedCases,string[] FinishedCases);
    internal sealed record Pending(SpectrumIterationPlanning.Iteration Plan,string BackupPath,string BackupHash,State Saved,string Token)
    {
        private int consumed;
        internal bool TryConsume()=>System.Threading.Interlocked.Exchange(ref consumed,1)==0;
    }
    internal sealed record RunReceipt(Pending Pending,State Finished,string RunId);
    internal interface Port
    {
        State Read();
        string Backup(string path,string expectedHash);
        void Unlock();
        void WriteScaled(SpectrumIterationPlanning.Term value);
        void SaveWorkingCopy();
        void RunAnalysis();
        string BackupHash(string path);
    }
    private static InvalidOperationException Bad(string msg)=>new("STOPPED: "+msg);
    private static bool SetEqual(IEnumerable<string> a,IEnumerable<string> b)=>a.Order(StringComparer.Ordinal).SequenceEqual(b.Order(StringComparer.Ordinal),StringComparer.Ordinal);
    private static bool Matches(SpectrumIterationPlanning.Term a,SpectrumIterationPlanning.Term b)=>a.Direction==b.Direction&&a.Function==b.Function&&a.System==b.System&&
        a.Angle==b.Angle&&Math.Abs(a.Factor-b.Factor)<=1e-10*Math.Max(1,Math.Abs(b.Factor));
    private static string[] Required(SpectrumIterationPlanning.Observation o)=>[o.StaticCase,o.ScaledCase,o.UnscaledCase,o.Modal];
    private static void Verify(State state,SpectrumIterationPlanning.Observation o,SpectrumIterationPlanning.Term target,bool locked,string hash)
    {
        if(state.Path!=o.Model||state.Units!=o.Units||state.Hash!=hash||state.Locked!=locked||state.Modal!=o.Modal||
            state.SetupDigest!=o.SetupDigest||state.MassDigest!=o.MassDigest||state.StaticLoads!=o.StaticLoads||
            !Matches(state.Unscaled,o.Unscaled)||!Matches(state.Scaled,target)||!SetEqual(state.RunFlags,Required(o))||
            !Required(o).All(c=>state.SelectedCases.Contains(c,StringComparer.Ordinal)))
            throw Bad("Model identity, reviewed case definitions/factors, selected output or exact run flags changed.");
    }
    internal static Pending Apply(Port port,SpectrumIterationPlanning.Iteration plan,string backupPath)
    {
        var o=plan.Observed;
        if(plan.Index<1||plan.Index>MaxApprovedChanges||plan.Multiplier<=1||!double.IsFinite(plan.ProposedFactor)||plan.ProposedFactor<=o.Scaled.Factor||
            plan.ProposedFactor>100.000001*o.Scaled.Factor)
            throw Bad("No approved scale-up or bounded iteration cap reached.");
        var recomputed=SpectrumIterationPlanning.Plan(o,null);
        if(recomputed.ProposedFactor!=plan.ProposedFactor||recomputed.Multiplier!=plan.Multiplier)throw Bad("Proposal no longer agrees with measured reviewed basis.");
        var before=port.Read();
        Verify(before,o,o.Scaled,true,o.SavedHash);
        if(!Required(o).All(c=>before.FinishedCases.Contains(c,StringComparer.Ordinal)))throw Bad("Exact preview results no longer Finished.");
        if(string.IsNullOrWhiteSpace(backupPath)||string.Equals(backupPath,o.Model,StringComparison.OrdinalIgnoreCase))throw Bad("Choose a distinct working-copy EDB backup path.");
        string backup=port.Backup(backupPath,o.SavedHash);
        if(backup!=o.SavedHash||port.BackupHash(backupPath)!=backup)throw Bad("Verified backup hash mismatch; no write.");
        var proposed=o.Scaled with{Factor=plan.ProposedFactor};
        bool attempted=false;string knownHash=o.SavedHash;
        try
        {
            Verify(port.Read(),o,o.Scaled,true,o.SavedHash);
            port.Unlock();Verify(port.Read(),o,o.Scaled,false,o.SavedHash);
            if(port.BackupHash(backupPath)!=backup)throw Bad("Verified backup changed during unlock.");
            attempted=true;port.WriteScaled(proposed);
            Verify(port.Read(),o,proposed,false,o.SavedHash);
            port.SaveWorkingCopy();
            var saved=port.Read();
            if(saved.Hash==o.SavedHash||saved.Hash.Length!=64||!saved.Hash.All(Uri.IsHexDigit))throw Bad("Revised saved model hash did not change or cannot be verified.");
            Verify(saved,o,proposed,false,saved.Hash);
            knownHash=saved.Hash;
            if(saved.FinishedCases.Contains(o.ScaledCase,StringComparer.Ordinal))throw Bad("Target result still appears Finished; stale analysis state not accepted.");
            return new(plan,backupPath,backup,saved,Guid.NewGuid().ToString("N"));
        }
        catch(Exception failure)
        {
            string recovery="No target write attempted; preserve backup and inspect model lock/results.";
            if(attempted)
            {
                try
                {
                    var state=port.Read();
                    // Never write back if identity or any independent case/mass/settings changed.
                    Verify(state,o,state.Scaled,false,knownHash);
                    if(port.BackupHash(backupPath)!=backup)throw Bad("Backup changed.");
                    port.WriteScaled(o.Scaled);
                    Verify(port.Read(),o,o.Scaled,false,knownHash);
                    port.SaveWorkingCopy();
                    var restored=port.Read();Verify(restored,o,o.Scaled,false,restored.Hash);
                    recovery="Previous target excitation restored and read back; old analysis results NOT restored.";
                }
                catch(Exception rollback){recovery="Rollback NOT VERIFIED: "+rollback.Message+"; reopen verified backup manually.";}
            }
            throw Bad(failure.Message+" "+recovery+" Backup: "+backupPath);
        }
    }
    internal static RunReceipt Run(Port port,Pending p)
    {
        if(!p.TryConsume())throw Bad("This exact analysis approval was already consumed.");
        var o=p.Plan.Observed;var expected=o.Scaled with{Factor=p.Plan.ProposedFactor};
        var state=port.Read();
        if(port.BackupHash(p.BackupPath)!=p.BackupHash)throw Bad("Verified backup no longer matches.");
        Verify(state,o,expected,false,p.Saved.Hash);
        if(state.FinishedCases.Contains(o.ScaledCase,StringComparer.Ordinal))throw Bad("Old target result status still present before solver; no run.");
        try
        {
            port.RunAnalysis();var done=port.Read();
            Verify(done,o,expected,true,done.Hash);
            if(done.Hash.Length!=64||!done.Hash.All(Uri.IsHexDigit)||done.Hash==o.SavedHash||
                !Required(o).All(c=>done.FinishedCases.Contains(c,StringComparer.Ordinal)))
                throw Bad("Reanalysis not Finished for all reviewed cases or saved target changed.");
            return new(p,done,"Helper-run-"+Guid.NewGuid().ToString("N"));
        }
        catch(Exception e){throw Bad(e.Message+" No repeat or automatic rollback after solver. Review ETABS results; backup: "+p.BackupPath);}
    }
}
