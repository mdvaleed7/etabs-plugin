using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using ETABSv1;
namespace CSiNET8PluginExample1;
internal sealed partial class SetupReviewForm
{
    private void SpectrumIterations()
    {
        _note.Text="Review a distinct unscaled and scaled response spectrum pair in one global horizontal direction. Capture finished reactions, exact factors, named mass and independently reviewed code/association/analysis basis. Preview, approve a single factor change on a disposable saved copy, then separately approve one solver run. Original models must not be selected.";
        var stat=Choice("Static case",[],-1);var scaled=Choice("Scaled case",[],-1);var unscaled=Choice("Unscaled witness",[],-1);
        var axis=Choice("Global",["FX","FY"]);var source=Choice("Named mass",[],-1);
        NextLine();
        var mass=Number("Reviewed assembled mass (tonnes)",0,0,1000000000000m,5);
        var target=Number("Target (% static)",100,.01m,1000,3);
        var code=Field("Adopted code / target basis",new TextBox{Width=250});
        var basis=Field("Mass & static-direction association evidence",new TextBox{Width=290});
        var run=Field("New analysis evidence / run ID",new TextBox{Width=240});
        var history=new List<SpectrumIterationPlanning.Iteration>();
        SpectrumApplyWorkflow.Pending? pending=null;
        SpectrumApplyWorkflow.RunReceipt? receipt=null;
        var attempted=new HashSet<int>();
        var audit=new List<(int Iteration,string Event,string Detail)>();
        var working=Toggle("Saved disposable working copy, no unsaved edits (not original)");
        bool InputsMatch(SpectrumIterationPlanning.Observation o)=>stat.Text==o.StaticCase&&scaled.Text==o.ScaledCase&&unscaled.Text==o.UnscaledCase&&
            source.Text==o.MassName&&axis.Text==o.Axis&&(double)mass.Value==o.MassTonnes&&(double)target.Value==o.TargetPercent&&
            code.Text.Trim()==o.ReferenceBasis&&basis.Text.Trim()==o.AssociationBasis&&run.Text.Trim()==o.AnalysisWitness;

        NextLine();
        Command("Read exact cases and mass definitions",()=>{
            Snapshot();var named=ReadNamedMass().Definitions;CheckSnapshot();
            stat.Items.Clear();stat.Items.AddRange(CaseNames(eLoadCaseType.LinearStatic));
            var cases=CaseNames(eLoadCaseType.ResponseSpectrum);
            scaled.Items.Clear();scaled.Items.AddRange(cases);unscaled.Items.Clear();unscaled.Items.AddRange(cases);
            source.Items.Clear();source.Items.AddRange(named.Select(d=>d.Name).ToArray());
            Present(NamedMassRegister("Named source options",named.Select(d=>("CURRENT",d))),"Select the exact source and independently verify it is assigned to the modal case and static reference. No native association assumed.");
        });
        Command("Capture measured iteration / preview",()=>{
            Snapshot();var before=ReportSource.Read(_model);
            Require(before.Locked&&before.DiskSha256.Length==64,"Use a saved, locked and analysed model with reported results.");
            string st=NameOf(stat),sc=NameOf(scaled),un=NameOf(unscaled),named=NameOf(source);
            Require(mass.Value>0&&!string.IsNullOrWhiteSpace(basis.Text)&&!string.IsNullOrWhiteSpace(code.Text)&&!string.IsNullOrWhiteSpace(run.Text),
                "Enter independently reviewed assembled mass, exact modal/static mass and direction association, adopted reference basis and fresh run ID.");
            Require(pending==null,"Complete or explicitly abandon the pending applied iteration before capturing.");
            var state=ReadSpectrumState(st,sc,un,named);
            string modal=state.Modal;
            Require(new[]{st,sc,un,modal}.All(c=>state.FinishedCases.Contains(c)&&state.SelectedCases.Contains(c)),"Exact cases must be Finished and selected.");
            var table=AnalysisTables.Read(_model,"Base Reactions");
            string field=axis.Text;
            Require(string.Equals(table.Columns[field]?.ExtendedProperties["unit"]?.ToString()?.Trim(),_units.ToString().Split('_')[0],StringComparison.OrdinalIgnoreCase),"Unknown reaction force units.");
            double conversion=GravityUnits.From(_units).Kilonewtons;
            double a=SpectrumIterationPlanning.Reaction(table.AsEnumerable(),st,field,conversion,false),
                b=SpectrumIterationPlanning.Reaction(table.AsEnumerable(),sc,field,conversion,true),
                c0=SpectrumIterationPlanning.Reaction(table.AsEnumerable(),un,field,conversion,true);
            string reactionEvidence=string.Join("; ",table.AsEnumerable().Where(r=>new[]{st,sc,un}.Contains(Convert.ToString(r["OutputCase"]))).Select(r=>
                FormattableString.Invariant($"{r["OutputCase"]} {DriftEvidence.Step(r).Display}: {AnalysisTables.Value(r,field)*conversion:R} kN")));
            CheckSnapshot();var after=ReportSource.Read(_model);Require(before==after,"Model capture changed.");
            foreach(string c in new[]{st,sc,un,modal}){bool selected=false;Check(_model.Results.Setup.GetCaseSelectedForOutput(c,ref selected),"Recheck output "+c);Require(selected,"Output selection changed.");}
            var obs=new SpectrumIterationPlanning.Observation(before.Path,before.Units,before.DiskSha256,run.Text.Trim(),st,state.StaticLoads,sc,un,modal,state.SetupDigest,
                named,state.MassDigest,(double)mass.Value,basis.Text.Trim(),code.Text.Trim(),reactionEvidence,field,(double)target.Value,state.Scaled,state.Unscaled,a,b,c0);
            var iteration=SpectrumIterationPlanning.Plan(obs,history.LastOrDefault());
            if(receipt!=null)
            {
                Require(receipt.RunId==obs.AnalysisWitness&&receipt.Finished.Hash==obs.SavedHash,"Fresh solver receipt and saved model identity do not match.");
                receipt=null;
            }
            history.Add(iteration);
            Present(IterationRegister(history),iteration.Status+" Named mass association and assembled mass are independently supplied review evidence, not native certification.");
        });
        Command("Apply reviewed factor to working copy…",()=>{
            Require(history.Count>0&&pending==null&&receipt==null,"Capture a measured preview before applying.");
            var plan=history.Last();var o=plan.Observed;
            Require(working.Checked&&InputsMatch(o),"Confirm exact saved disposable copy and current preview inputs.");
            Require(!attempted.Contains(plan.Index)&&plan.Index<=SpectrumApplyWorkflow.MaxApprovedChanges,"Iteration already attempted or cap reached; no repeated write.");
            Require(plan.Multiplier>1,"Target already met; no factor change.");
            using var dialog=new SaveFileDialog{Title="Create separate verified EDB backup (model file only)",Filter="ETABS model (*.edb)|*.edb",FileName=Path.GetFileNameWithoutExtension(o.Model)+"-before-spectrum-"+plan.Index+".edb",AddExtension=true};
            if(dialog.ShowDialog(this)!=DialogResult.OK)return;
            if(MessageBox.Show(this,$"Apply only {o.ScaledCase}: {o.Scaled.Factor:R} → {plan.ProposedFactor:R}\nExact saved working copy: {o.Model}\nSHA256 {o.SavedHash}\nBackup: {dialog.FileName}\nUnscaled case remains unchanged. Unlocking can delete analysis results; EDB backup does not preserve result sidecars. Confirm this is your disposable working copy.", "Approve exact factor assignment",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            attempted.Add(plan.Index);
            try{
                pending=SpectrumApplyWorkflow.Apply(new SpectrumNativePort(this,o),plan,dialog.FileName);
                audit.Add((plan.Index,"APPLIED_READBACK",$"{pending.Saved.Hash} | backup {pending.BackupPath} SHA {pending.BackupHash}"));
                Present(IterationRegister(history),"Target factor assigned and read back on working copy; analysis results invalidated. Approve Run reviewed cases separately.");
            }catch(Exception ex){audit.Add((plan.Index,"APPLY_STOPPED",ex.Message));throw;}
        });
        Command("Run reviewed cases once…",()=>{
            Require(pending!=null&&working.Checked,"No pending verified working-copy assignment.");
            var p=pending!;var o=p.Plan.Observed;
            Require(InputsMatch(o),"Preview inputs changed; no solver run.");
            if(MessageBox.Show(this,$"Run {o.StaticCase}, {o.ScaledCase}, {o.UnscaledCase}, {o.Modal} and solver-required dependencies in current saved working copy?\nSHA256 {p.Saved.Hash}\nExisting run flags, output selection and solver settings will not be changed.", "Approve one re-analysis",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            pending=null; // consume approval before calling solver; no implicit retry.
            try{
                receipt=SpectrumApplyWorkflow.Run(new SpectrumNativePort(this,o),p);
                audit.Add((p.Plan.Index,"FINISHED_READBACK",$"{receipt.RunId} | {receipt.Finished.Hash}"));
                run.Text=receipt.RunId;
                Present(IterationRegister(history),"All reviewed cases report Finished. Capture fresh measured iteration to verify target; code compliance NOT CHECKED.");
            }catch(Exception ex){audit.Add((p.Plan.Index,"RUN_STOPPED",ex.Message));throw;}
        });
        Command("Export execution audit",()=>{
            Require(audit.Count>0,"No execution attempts.");
            var t=Table("Spectrum apply/run audit","Iteration","Event","Detail");foreach(var row in audit)t.Rows.Add(row.Iteration,row.Event,row.Detail);
            Present(t,"Readback, backup and solver receipt history. Native ETABS installation must be independently checked.");
        });
        Command("Abandon pending run",()=>{
            Require(pending!=null,"No pending run.");
            if(MessageBox.Show(this,"Leave the applied working copy as-is without running? Backup retained and the model may have invalidated results.", "Abandon pending run",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            audit.Add((pending!.Plan.Index,"ABANDONED",pending.BackupPath));pending=null;
            Present(IterationRegister(history),"Pending run abandoned. Inspect or reopen backup manually; no additional write.");
        });
        Command("Show iteration history",()=>{Require(history.Count>0,"No captured iteration.");Present(IterationRegister(history),"Read-only measurement and proposal history. Export before closing.");});
        Command("Start separate review",()=>{Require(pending==null,"Abandon pending run explicitly before starting separate review.");history.Clear();attempted.Clear();receipt=null;Present(Table("Empty spectrum history","Review"),"History cleared for new independent sequence; export prior table first.");});
    }
    private SpectrumApplyWorkflow.State ReadSpectrumState(string st,string sc,string un,string named)
    {
        var before=ReportSource.Read(_model);
        string Digest<T>(T value)=>Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
            Require(CaseNames(eLoadCaseType.LinearStatic).Contains(st)&&CaseNames(eLoadCaseType.ResponseSpectrum).Contains(sc)&&
                CaseNames(eLoadCaseType.ResponseSpectrum).Contains(un)&&sc!=un,"Choose exact distinct cases.");
            var (definitions,_)=ReadNamedMass();
            var md=definitions.SingleOrDefault(d=>d.Name==named)??throw new InvalidDataException("Named source no longer exists.");
            var review=NamedMassPlanning.Review(md,true);
            string ReadModal(string c)
            {
                string m="";Check(_model.LoadCases.ResponseSpectrum.GetModalCase(c,ref m),"Read modal dependency "+c);
                Require(CaseNames(eLoadCaseType.Modal).Contains(m),"Unknown modal dependency.");return m;
            }
            string modal=ReadModal(sc);Require(modal==ReadModal(un),"Scaled and unscaled cases use different modal dependencies.");
            int n=0;string[] cases=[];int[] state=[];
            Check(_model.Analyze.GetCaseStatus(ref n,ref cases,ref state),"Read finished case status");
            var finished=TallLiveEvidence.Finished(n,cases,state);
            var selectedCases=new List<string>();
            foreach(string c in new[]{st,sc,un,modal})
            {
                bool selected=false;Check(_model.Results.Setup.GetCaseSelectedForOutput(c,ref selected),"Check exact case output selection "+c);
                if(selected)selectedCases.Add(c);
            }
            string[] types=[],names=[];double[] factors=[];
            Check(_model.LoadCases.StaticLinear.GetLoads(st,ref n,ref types,ref names,ref factors),"Read actual static reference loads");
            Require(n>0&&types?.Length==n&&names?.Length==n&&factors?.Length==n&&types.All(v=>!string.IsNullOrWhiteSpace(v))&&names.All(v=>!string.IsNullOrWhiteSpace(v))&&factors.All(double.IsFinite),"Incomplete static reference load definition.");
            string staticLoads=string.Join("; ",Enumerable.Range(0,n).Select(i=>FormattableString.Invariant($"{types![i]}:{names![i]}={factors![i]:R}")));
            SpectrumIterationPlanning.Term Term(string c)
            {
                var excitations=ReadExcitation(c);
                Require(excitations.Length==1,"Only single horizontal spectrum excitations supported.");
                var e=excitations[0];return new(e.Direction,e.Function,e.Factor,e.System,e.Angle);
            }
            var s=Term(sc);var u=Term(un);
            string Setup(string c)
            {
                var rs=_model.LoadCases.ResponseSpectrum;
                int dt=0,mc=0,rigid=0,dc=0;double damp=0,f1=0,f2=0,td=0,df=0,ecc=0;
                Check(rs.GetDampType(c,ref dt),"Damping type");Check(rs.GetDampConstant(c,ref damp),"Constant damping");
                Check(rs.GetModalComb_1(c,ref mc,ref f1,ref f2,ref rigid,ref td),"Modal combination");
                Check(rs.GetDirComb(c,ref dc,ref df),"Directional combination");Check(rs.GetEccentricity(c,ref ecc),"Eccentricity");
                Require(new[]{damp,f1,f2,td,df,ecc}.All(double.IsFinite)&&damp>=0,"Incomplete spectrum settings.");
                return Digest(new{dt,mc,rigid,dc,damp,f1,f2,td,df,ecc});
            }
            string setup=Setup(sc);Require(setup==Setup(un),"Scaled and unscaled damping/combination/eccentricity settings differ.");
            double[] periods=[],ordinates=[];int points=0;
            Check(_model.Func.GetValues(s.Function,ref points,ref periods,ref ordinates),"Read exact spectrum function");
            Require(points>=2&&periods?.Length==points&&ordinates?.Length==points&&periods.All(v=>double.IsFinite(v)&&v>=0)&&
                ordinates.All(v=>double.IsFinite(v)&&v>=0)&&ordinates.Any(v=>v>0)&&periods.Zip(periods.Skip(1)).All(p=>p.Second>p.First),"Invalid spectrum function data.");
            string setupDigest=Digest(new{setup,periods,ordinates});

        int flagCount=0;string[] flagCases=[];bool[] flags=[];
        Check(_model.Analyze.GetRunCaseFlag(ref flagCount,ref flagCases,ref flags),"Read exact run flags");
        Require(flagCount>0&&flagCases?.Length==flagCount&&flags?.Length==flagCount&&flagCases.Distinct(StringComparer.OrdinalIgnoreCase).Count()==flagCount,"Incomplete run flag roster.");
        var runFlags=flagCases!.Where((_,i)=>flags![i]).ToArray();
        Require(before==ReportSource.Read(_model),"Model capture changed.");
        return new(before.Path,before.Units,before.DiskSha256,before.Locked,modal,setupDigest,NamedMassPlanning.Digest(md),staticLoads,s,u,runFlags,selectedCases.ToArray(),finished.ToArray());
    }
    private sealed class SpectrumNativePort: SpectrumApplyWorkflow.Port
    {
        private readonly SetupReviewForm _owner;private readonly SpectrumIterationPlanning.Observation _o;
        public SpectrumNativePort(SetupReviewForm owner,SpectrumIterationPlanning.Observation o){_owner=owner;_o=o;}
        public SpectrumApplyWorkflow.State Read()=>_owner.ReadSpectrumState(_o.StaticCase,_o.ScaledCase,_o.UnscaledCase,_o.MassName);
        public string BackupHash(string path){using var stream=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(stream));}
        public string Backup(string path,string expectedHash)
        {
            if(Path.GetFullPath(path).Equals(Path.GetFullPath(_o.Model),StringComparison.OrdinalIgnoreCase)||!Path.GetExtension(path).Equals(".edb",StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Choose a distinct .edb backup path.");
            Require(BackupHash(_o.Model)==expectedHash,"Saved model changed before backup.");
            File.Copy(_o.Model,path,false);
            Require(BackupHash(_o.Model)==expectedHash,"Saved model changed during backup.");
            return BackupHash(path);
        }
        public void Unlock()=>Check(_owner._model.SetModelIsLocked(false),"Unlock approved working copy");
        public void WriteScaled(SpectrumIterationPlanning.Term term)=>_owner.ApplyExcitation(_o.ScaledCase,[new Excitation(term.Direction,term.Function,term.Factor,term.System,term.Angle)]);
        public void SaveWorkingCopy()=>Check(_owner._model.File.Save(_o.Model),"Save exact approved working copy");
        public void RunAnalysis()=>Check(_owner._model.Analyze.RunAnalysis(),"Run exact flagged cases and dependencies");
    }
    private static DataTable IterationRegister(IEnumerable<SpectrumIterationPlanning.Iteration> history)
    {
        var t=Table("Response-spectrum measured iterations • reviewed working-copy changes only","Iteration","Model","Units","Saved SHA256","Run evidence","Static","Static loads","Scaled","Unscaled","Modal","Mass source","Mass SHA","Mass tonnes","Association basis","Target/code basis","Exact reaction row evidence","Axis","Target %","Static kN","Scaled kN","Unscaled kN","Target kN","Target achieved ratio","Direction","Function","System","Angle","Setup/curve SHA","Unscaled factor","Measured scaled factor","Multiplier","Proposed factor","Review");
        foreach(var item in history){var o=item.Observed;t.Rows.Add(item.Index,o.Model,o.Units,o.SavedHash,o.AnalysisWitness,o.StaticCase,o.StaticLoads,o.ScaledCase,o.UnscaledCase,o.Modal,o.MassName,o.MassDigest,o.MassTonnes,o.AssociationBasis,o.ReferenceBasis,o.ReactionEvidence,o.Axis,o.TargetPercent,o.StaticKn,o.ScaledKn,o.UnscaledKn,item.TargetKn,item.ObservedRatio,o.Scaled.Direction,o.Scaled.Function,o.Scaled.System,o.Scaled.Angle,o.SetupDigest,o.Unscaled.Factor,o.Scaled.Factor,item.Multiplier,item.ProposedFactor,item.Status);}
        return t;
    }
}
