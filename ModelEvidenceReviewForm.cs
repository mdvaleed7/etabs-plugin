using System.Data;
using System.Globalization;
using ETABSv1;

namespace CSiNET8PluginExample1;

internal sealed class ModelEvidenceReviewForm : Form
{
    private readonly cSapModel? model;
    private readonly ComboBox review=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=175};
    private readonly TextBox modal=new(){Width=120,PlaceholderText="Exact modal case"};
    private readonly TextBox staticShear=new(){Text="1000",Width=80},dynamicShear=new(){Text="800",Width=80},target=new(){Text="100",Width=65};
    private readonly DataGridView grid=new(){Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells};
    private readonly Label status=new(){Dock=DockStyle.Bottom,Height=54,TextAlign=ContentAlignment.MiddleLeft};
    private readonly Button read=new(){Text="Read / calculate",AutoSize=true},export=new(){Text="Export table…",AutoSize=true,Enabled=false};
    private DataTable? result;
    private readonly CheckBox issues=new(){Text="Flagged items only (view)",AutoSize=true};

    internal ModelEvidenceReviewForm(cSapModel? model)
    {
        this.model=model;Text="Model evidence review";Size=new(1050,650);MinimumSize=new(720,420);
        review.Items.AddRange(["Mass source","Effective modifiers","Modal results","Base-shear scale"]);
        review.SelectedIndex=0;
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Padding=new Padding(8),WrapContents=true};
        bar.Controls.Add(review);bar.Controls.Add(modal);
        void Field(string text,Control box){bar.Controls.Add(new Label{Text=text,AutoSize=true,Margin=new Padding(8,7,2,0)});bar.Controls.Add(box);}
        Field("Static shear",staticShear);Field("Dynamic shear",dynamicShear);Field("Target %",target);
        bar.Controls.Add(read);bar.Controls.Add(issues);bar.Controls.Add(export);
        void Display()
        {
            if(result==null)return;
            var shown=issues.Checked?(review.SelectedIndex is 0 or 1?EvidencePreviewExport.Issues(result):ReviewItems(result)):result;
            grid.DataSource=shown;export.Enabled=result.Rows.Count>0;
            status.Text=issues.Checked
                ?$"{shown.Rows.Count} of {result.Rows.Count} flagged row(s) shown; export retains full capture and provenance. No hidden rows treated as code-approved."
                :$"Review only. No model changes, analysis or code approval. {result.Rows.Count} row(s).";
        }
        issues.CheckedChanged+=(_,_)=>Display();
        Controls.Add(grid);Controls.Add(status);Controls.Add(bar);
        void Reset(){result=null;grid.DataSource=null;export.Enabled=false;status.Text="Read-only screening. Verify project applicability and results independently.";}
        void Scope(){issues.Enabled=review.SelectedIndex is 0 or 1 or 3;issues.Checked=false;modal.Enabled=review.SelectedIndex==2;staticShear.Enabled=dynamicShear.Enabled=target.Enabled=review.SelectedIndex==3;
            read.Enabled=model!=null||review.SelectedIndex==3;Reset();}
        review.SelectedIndexChanged+=(_,_)=>Scope();
        foreach(var box in new[]{modal,staticShear,dynamicShear,target})box.TextChanged+=(_,_)=>Reset();
        read.Click+=(_,_)=>{
            Reset();
            try{
                if(review.SelectedIndex==3){
                    double Number(TextBox b)=>double.TryParse(b.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double v)?v:throw new ArgumentException("Use finite numbers with a decimal point.");
                    double factor=SetupReviewMath.ScaleUp(Number(staticShear),Number(dynamicShear),Number(target));
                    result=new DataTable("Advisory base-shear scale");foreach(string c in new[]{"Static shear","Dynamic shear","Target percent","Scale-up only"})result.Columns.Add(c,typeof(double));
                    result.Columns.Add("Review");
                    result.Rows.Add(Number(staticShear),Number(dynamicShear),Number(target),factor,factor>1?"REVIEW: scale-up indicated":"Observed only");
                }else{
                    if(model==null)throw new InvalidOperationException("Connect to ETABS first.");
                    var before=ReportSource.Read(model);
                    result=review.SelectedIndex switch{
                        0=>ModelAssignmentReview.NamedMassEvidence(model),
                        1=>ModelAssignmentReview.EffectiveModifiers(model),
                        2=>ReadModal(model,modal.Text.Trim()),
                        _=>throw new InvalidOperationException("Select a review.")};
                    ReportSource.Stamp(result,before,ReportSource.Read(model),DateTimeOffset.Now,review.Text+(review.SelectedIndex==2?" / "+modal.Text.Trim():""));
                }
                Display();
            }catch(Exception ex){Reset();status.Text="NOT CHECKED: "+ex.Message;}
        };
        export.Click+=(_,_)=>{if(result!=null){var b=new DataTable("Evidence capture basis");b.Columns.Add("Item");b.Columns.Add("Value");b.Rows.Add("Scope",review.Text);b.Rows.Add("Provenance",review.SelectedIndex==3?"Manual advisory shears in consistent units; no ETABS source.":ReportSource.Describe(result));b.Rows.Add("Full capture",result.Rows.Count+" rows; display filter does not remove export evidence.");ScheduleExport.Save(this,result,b);}};
        Scope();UiTheme.Apply(this);
    }

    internal static DataTable ReviewItems(DataTable source)
    {
        var filtered=source.Clone();
        filtered.TableName+=" - review items only";
        foreach(DataRow row in source.Rows)
        {
            string state=Convert.ToString(row[source.Columns.Contains("Status")?"Status":"Review"])??"";
            if((state!="REVIEW_ONLY"&&state.Contains("review",StringComparison.OrdinalIgnoreCase))||
                state.Replace('_',' ').Contains("not checked",StringComparison.OrdinalIgnoreCase))
                filtered.ImportRow(row);
        }
        return filtered;
    }

    private static DataTable ReadModal(cSapModel model,string name)
    {
        bool selected=false;int n=0,sub=0;string[] cases=[];int[] states=[];eLoadCaseType type=default;
        if(string.IsNullOrWhiteSpace(name)||!model.GetModelIsLocked()||
           model.Analyze.GetCaseStatus(ref n,ref cases,ref states)!=0||!TallLiveEvidence.Finished(n,cases,states).Contains(name)||
           model.LoadCases.GetTypeOAPI(name,ref type,ref sub)!=0||type!=eLoadCaseType.Modal||
           model.Results.Setup.GetCaseSelectedForOutput(name,ref selected)!=0||!selected)
            throw new InvalidDataException("Choose an exact finished modal case selected for output in ETABS.");
        var table=AnalysisTables.Read(model,"Modal Participating Mass Ratios");
        var modes=SeismicReviewEngine.Modes(table,name);
        var result=new DataTable("Modal evidence");foreach(string c in new[]{"Case","Mode","Period (s)","UX","UY","RZ","Sum UX","Sum UY","Review"})result.Columns.Add(c);
        double x=0,y=0;
        foreach(var m in modes){
            x+=m.X;y+=m.Y;
            if(Math.Abs(x-m.SumX)>.001||Math.Abs(y-m.SumY)>.001)throw new InvalidDataException("Cumulative modal ratios disagree.");
            result.Rows.Add(name,m.Number,m.Period,m.X,m.Y,m.R,m.SumX,m.SumY,"Observed only; participation requirements and case applicability need review.");
        }
        if(model.Results.Setup.GetCaseSelectedForOutput(name,ref selected)!=0||!selected||!model.GetModelIsLocked())
            throw new InvalidDataException("ETABS output state changed during review.");
        return result;
    }
}
