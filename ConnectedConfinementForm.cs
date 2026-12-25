using System.Data;
using System.ComponentModel;
using System.Globalization;
using System.Text;
using ETABSv1;
using static CSiNET8PluginExample1.ConnectedConfinementReview;
namespace CSiNET8PluginExample1;
internal sealed class ConnectedConfinementForm:Form
{
    private sealed class Inputs
    {
        [Category("Reviewed source")]public string AdoptedAmendmentEvidence{get;set;}="";
        [Category("Reviewed source")]public string GeometryAndCaseReview{get;set;}="";
        [Category("Reviewed source"),Description("Confirm positive common rotation corresponds to A sagging/B hogging; opposite negative, independently reviewed moment resistance and plastic-hinge applicability, effective slab scope and adopted edition.")]public string SwayEvidence{get;set;}="";
        [Category("Actual geometry/materials")]public double ClearHeightMm{get;set;}
        [Category("Actual geometry/materials")]public double CoverMm{get;set;}
        [Category("Actual geometry/materials")]public double FckMPa{get;set;}
        [Category("Actual geometry/materials")]public double FyMainMPa{get;set;}
        [Category("Actual geometry/materials")]public double FyHoopMPa{get;set;}
        [Category("Actual uniform trial cage")]public int BarsB{get;set;}
        [Category("Actual uniform trial cage")]public int BarsD{get;set;}
        [Category("Actual uniform trial cage")]public int MainDiaMm{get;set;}
        [Category("Actual uniform trial cage")]public int HoopDiaMm{get;set;}
        [Category("Actual uniform trial cage")]public bool FullHeight{get;set;}
    }
    private readonly cSapModel model;private readonly Inputs input=new();
    private readonly CheckBox reviewed=new(){Text="Reviewed actual single-storey geometry, factored case, adopted IS clauses, sway mapping, steel and concrete",AutoSize=true};
    private readonly Label status=new(){Dock=DockStyle.Bottom,Height=65};
    private readonly DataGridView demand=Grid(),trial=Grid(),basis=Grid();
    private readonly Button export=new(){Text="Export all evidence HTML…",AutoSize=true,Enabled=false},report=new(){Text="Demand and basis to report…",AutoSize=true,Enabled=false};
    private JointCapture? i,j;private Result? result;private Section? section;
    private static DataGridView Grid()=>new(){Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells};
    internal ConnectedConfinementForm(cSapModel model)
    {
        this.model=model;Text="Connected column — beam-hinge demand and confinement trial (review only)";Size=new(1320,800);MinimumSize=new(900,600);
        var properties=new PropertyGrid{Dock=DockStyle.Left,Width=410,ToolbarVisible=false,SelectedObject=input};properties.PropertyValueChanged+=(_,_)=>Clear();
        var tab=new TabControl{Dock=DockStyle.Fill};
        foreach(var t in new[]{("Selected-case demand",demand),("Unqualified legacy trial",trial),("Actual source and inputs",basis)})tab.TabPages.Add(new TabPage(t.Item1){Controls={t.Item2}});
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Padding=new(6)};
        void Btn(string title,Action work){var b=new Button{Text=title,AutoSize=true};b.Click+=(_,_)=>{try{work();}catch(Exception ex){status.Text=ex.Message;}};bar.Controls.Add(b);}
        Btn("Capture I joint…",()=>Read("I"));Btn("Capture J joint…",()=>Read("J"));bar.Controls.Add(reviewed);Btn("Review transfer and trial",BuildTrial);
        bar.Controls.AddRange([export,report]);export.Click+=(_,_)=>Save();report.Click+=(_,_)=>{if(result==null)return;try{Verify();ScheduleExport.Save(this,result.Demand,result.Basis);}catch(Exception e){Clear();status.Text=e.Message;}};
        reviewed.CheckedChanged+=(_,_)=>{if(!reviewed.Checked)Clear(false);};
        Controls.AddRange([tab,properties,status,bar]);status.Text="Capture the same column I and J for one exact Finished selected static output case. The approved code basis and actual uniform cage are required. No SCWB or joint shear approval.";
    }
    private void Clear(bool uncheck=true){if(uncheck)reviewed.Checked=false;result=null;section=null;demand.DataSource=trial.DataSource=basis.DataSource=null;export.Enabled=report.Enabled=false;}
    private void Read(string end)
    {
        using var d=new ConnectedJointForm(model,true);
        if(d.ShowDialog(this)!=DialogResult.OK||d.Accepted==null)return;
        var c=d.Accepted;if(c.End!=end)throw new InvalidDataException("Select the requested native "+end+" end.");
        if(end=="I")i=c;else j=c;Clear();status.Text=$"I: {i?.Column??"pending"} | J: {j?.Column??"pending"}; actual source and one identical case will be rechecked before use.";
    }
    private void Verify()
    {
        if(i==null||j==null)throw new InvalidDataException("Capture both exact ends first.");
        // Use a non-shown instance solely for read-only recapture of exact roster/actions.
        using var verify=new ConnectedJointForm(model);
        verify.VerifyCapture(i);verify.VerifyCapture(j);
        if(section!=null&&System.Text.Json.JsonSerializer.Serialize(section)!=System.Text.Json.JsonSerializer.Serialize(ReadSection(i.Column)))throw new InvalidDataException("Actual section or local axes changed; rebuild.");
    }
    private Section ReadSection(string id)
    {
        var src=ReportSource.Read(model);string sec="",mat="";double b=0,d=0;double[] axes=[];
        string issue=ColumnPicker.ReadSection(model,id,GravityUnits.From(model.GetPresentUnits()).Metres*1000,ref sec,ref mat,ref b,ref d);
        if(issue!=""||model.FrameObj.GetTransformationMatrix(id,ref axes,true)!=0||src!=ReportSource.Read(model))throw new InvalidDataException("Actual rectangular concrete section/local axes unavailable: "+issue);
        return new(id,sec,mat,b,d,axes);
    }
    private void BuildTrial()
    {
        Clear(false);Verify();var ci=i!;var cj=j!;section=ReadSection(ci.Column);
        result=Build(ci,cj,section,new(input.AdoptedAmendmentEvidence,input.GeometryAndCaseReview,input.SwayEvidence,input.ClearHeightMm,input.CoverMm,input.FckMPa,input.FyMainMPa,input.FyHoopMPa,input.BarsB,input.BarsD,input.MainDiaMm,input.HoopDiaMm,input.FullHeight,reviewed.Checked));
        demand.DataSource=result.Demand;trial.DataSource=result.Trial;basis.DataSource=result.Basis;export.Enabled=report.Enabled=true;
        status.Text="Transferred actual column section, height, signed selected-case forces and independently reviewed opposed beam pairs. Demand component and trial only: full design NOT CHECKED.";
    }
    private void Save()
    {
        if(result==null)return;
        try{Verify();using var dlg=new SaveFileDialog{Filter="Reviewed HTML|*.html",FileName="connected-column-confinement-review.html"};if(dlg.ShowDialog(this)!=DialogResult.OK)return;
            var text=new StringBuilder("<!doctype html><html><meta charset='utf-8'><title>Connected column trial</title><h1>Connected column demand and unqualified confinement trial — NOT FOR CONSTRUCTION</h1>");
            using var writer=new StringWriter(text,CultureInfo.InvariantCulture);foreach(var t in new[]{result.Demand,result.Trial,result.Basis})ScheduleExport.WriteReportTable(writer,t.TableName,ScheduleExport.Rows(t),"Single selected case; demand and trial only.");
            File.WriteAllText(dlg.FileName,text.Append("</html>").ToString(),new UTF8Encoding(false));}catch(Exception e){Clear();status.Text=e.Message;}
    }
}
