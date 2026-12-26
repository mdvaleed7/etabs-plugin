using ETABSv1;

namespace CSiNET8PluginExample1;

internal sealed class StagedGeometryForm : Form
{
    private readonly cSapModel model;
    private readonly ComboBox cases=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=180},
        stages=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=75};
    private readonly NumericUpDown factor=new(){DecimalPlaces=3,Minimum=-10,Maximum=10,Value=1,Width=75};
    private readonly TextBox log=new(){Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Both};
    private readonly Button modify=new(){Text="Apply Geometry Modification to ETABS…",AutoSize=true,MinimumSize=new Size(220,32),Enabled=false,Font=new Font("Segoe UI",9f,FontStyle.Bold)},
        restore=new(){Text="Restore Original Geometry in ETABS…",AutoSize=true,MinimumSize=new Size(210,32)};
    private ReportSource? source;
    internal StagedGeometryForm(cSapModel model)
    {
        this.model=model;Text="Staged geometry adjustment";Size=new(940,560);MinimumSize=new(760,440);StartPosition=FormStartPosition.CenterParent;
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Padding=new(8)};
        var read=new Button{Text="1. Read finished staged cases",AutoSize=true};
        var preview=new Button{Text="2. Preview selected stage",AutoSize=true};
        bar.Controls.AddRange([read,cases,new Label{Text="Stage",AutoSize=true,Margin=new(6,8,2,0)},stages,
            new Label{Text="Scale",AutoSize=true,Margin=new(6,8,2,0)},factor,preview]);
        var bottom=new FlowLayoutPanel{Dock=DockStyle.Bottom,AutoSize=true,Padding=new(8,6,8,6)};
        var closeBtn=new Button{Text="Close",AutoSize=true,MinimumSize=new Size(80,32)};closeBtn.Click+=(_,_)=>Close();
        bottom.Controls.AddRange([modify,restore,closeBtn]);
        Controls.AddRange([log,bar,bottom]);
        log.Text="Native ETABS geometry adjustment uses the selected case displacement vector at the stage. It can change X, Y and Z for the whole model. Review floor offsets separately. Work on a backed-up model copy.";
        void Reset(){source=null;modify.Enabled=false;}
        cases.SelectedIndexChanged+=(_,_)=>Run(()=>
        {
            Reset();stages.Items.Clear();if(cases.SelectedIndex<0)return;
            string name=cases.Text;int n=0;double[] d=[];bool[] o=[];string[] l=[],c=[];bool timed=false;
            ModelWriteGuard.Check(model.LoadCases.StaticNonlinearStaged.GetStageDefinitions_2(name,ref n,ref d,ref o,ref l,ref c),"Read stages");
            ModelWriteGuard.Check(model.LoadCases.StaticNonlinearStaged.GetMaterialNonlinearity(name,ref timed),"Read time effects");
            ModelWriteGuard.Require(timed&&n>0&&o.Length==n,"Select a time-dependent staged case with output.");
            for(int i=0;i<n;i++)if(o[i])stages.Items.Add(i+1);
            if(stages.Items.Count>0)stages.SelectedIndex=stages.Items.Count-1;
            log.Text=$"{name}: {n} stages. Native adjustment applies all displacement components to the whole model.";
        });
        stages.SelectedIndexChanged+=(_,_)=>Reset();factor.ValueChanged+=(_,_)=>Reset();
        read.Click+=(_,_)=>Run(()=>
        {
            Reset();cases.Items.Clear();RequireResults();
            int n=0;string[] names=[];int[] states=[];
            ModelWriteGuard.Check(model.Analyze.GetCaseStatus(ref n,ref names,ref states),"Read case status");
            ModelWriteGuard.Require(names.Length==n&&states.Length==n,"Incomplete case status.");
            for(int i=0;i<n;i++)
            {
                eLoadCaseType type=default;int sub=0;
                if(states[i]!=4||model.LoadCases.GetTypeOAPI(names[i],ref type,ref sub)!=0||type!=eLoadCaseType.NonlinearStatic)continue;
                bool timed=false;
                if(model.LoadCases.StaticNonlinearStaged.GetMaterialNonlinearity(names[i],ref timed)==0&&timed)cases.Items.Add(names[i]);
            }
            if(cases.Items.Count>0)cases.SelectedIndex=0;
            else log.Text="No finished time-dependent staged case found.";
        });
        preview.Click+=(_,_)=>Run(()=>
        {
            Reset();RequireStage(cases.Text,stages.SelectedItem is int i?i:0);
            ModelWriteGuard.Require(factor.Value!=0,"Use a nonzero scale.");
            source=ReportSource.Read(model);modify.Enabled=true;
            log.Text=$"Model {source.Path}\r\nCase {cases.Text}, stage {stages.Text}, scale {factor.Value}.\r\n"+
                "All global displacement components may alter undeformed geometry. ETABS may invalidate results. Verify a backup exists before applying.";
        });
        UiTheme.Apply(this);
        modify.Click+=(_,_)=>Run(()=>
        {
            var s=source??throw new InvalidOperationException("Review the stage first.");
            RequireStage(cases.Text,(int)stages.SelectedItem!);
            ModelWriteGuard.Require(s==ReportSource.Read(model),"Model changed. Review again.");
            if(MessageBox.Show(this,"Apply the selected displacement vector to the entire model? This may invalidate analysis results. Continue only on a backed-up copy.",
                Text,MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            Reset();ModelWriteGuard.Require(s==ReportSource.Read(model),"Model changed after confirmation.");
            var before=Coordinates();
            ModelWriteGuard.Check(model.Analyze.ModifyUndeformedGeometry(cases.Text,(double)factor.Value,(int)stages.SelectedItem!,false),"Modify undeformed geometry");
            Describe(before,"Modification");
        });
        restore.Click+=(_,_)=>Run(()=>
        {
            string path=model.GetModelFilename(true);
            ModelWriteGuard.Require(Path.IsPathFullyQualified(path),"Use a saved model.");
            if(MessageBox.Show(this,"Restore ETABS original undeformed geometry? This can discard the current geometry adjustment.",
                Text,MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            ModelWriteGuard.Require(model.GetModelFilename(true)==path,"Model changed.");
            var before=Coordinates();Reset();
            ModelWriteGuard.Check(model.Analyze.ModifyUndeformedGeometry("",1,-1,true),"Restore original geometry");
            Describe(before,"Restore");
        });
    }
    private void RequireResults()
    {
        ModelWriteGuard.Require(model.GetModelIsLocked()&&Path.IsPathFullyQualified(model.GetModelFilename(true)),
            "Use a saved, analysed, locked model.");
    }
    private void RequireStage(string name,int stage)
    {
        RequireResults();int n=0;string[] names=[];int[] status=[];
        ModelWriteGuard.Check(model.Analyze.GetCaseStatus(ref n,ref names,ref status),"Read status");
        ModelWriteGuard.Require(names.Length==n&&status.Length==n&&Enumerable.Range(0,n).Any(i=>names[i]==name&&status[i]==4),"Case must be finished.");
        bool timed=false;double[] d=[];bool[] output=[];string[] l=[],c=[];
        ModelWriteGuard.Check(model.LoadCases.StaticNonlinearStaged.GetMaterialNonlinearity(name,ref timed),"Read time effects");
        ModelWriteGuard.Check(model.LoadCases.StaticNonlinearStaged.GetStageDefinitions_2(name,ref n,ref d,ref output,ref l,ref c),"Read stages");
        ModelWriteGuard.Require(timed&&output.Length==n&&stage>=1&&stage<=n&&output[stage-1],"Choose a time-dependent stage with saved output.");
    }
    private Dictionary<string,(double X,double Y,double Z)> Coordinates()
    {
        int n=0;string[] points=[];ModelWriteGuard.Check(model.PointObj.GetNameList(ref n,ref points),"List points");
        ModelWriteGuard.Require(n>0&&points.Length==n,"Incomplete point list.");
        var result=new Dictionary<string,(double,double,double)>();
        foreach(string p in points)
        {
            double x=0,y=0,z=0;ModelWriteGuard.Check(model.PointObj.GetCoordCartesian(p,ref x,ref y,ref z),"Read point "+p);
            ModelWriteGuard.Require(double.IsFinite(x)&&double.IsFinite(y)&&double.IsFinite(z),"Invalid point coordinates.");
            result.Add(p,(x,y,z));
        }
        return result;
    }
    private void Describe(Dictionary<string,(double X,double Y,double Z)> before,string operation)
    {
        var after=Coordinates();int changed=before.Count(p=>after.TryGetValue(p.Key,out var q)&&
            (!ModelWriteGuard.Near(p.Value.X,q.X)||!ModelWriteGuard.Near(p.Value.Y,q.Y)||!ModelWriteGuard.Near(p.Value.Z,q.Z)));
        log.Text=$"{operation}: API returned success. {changed} of {before.Count} object coordinates changed on readback. "+
            "Review geometry in ETABS before saving or analysing. No automatic save was performed.";
    }
    private void Run(Action action)
    {
        try{action();}
        catch(Exception ex){source=null;modify.Enabled=false;log.Text="Stopped. Inspect ETABS geometry before retrying. "+ex.Message;
            MessageBox.Show(this,log.Text,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
    }
}
