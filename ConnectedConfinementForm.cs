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
    private readonly DataGridView demand=Grid(),trial=Grid(),basis=Grid(),code=Grid();
    private readonly TextBox worksheet=new(){Dock=DockStyle.Fill,Multiline=true,AcceptsTab=true,WordWrap=false,ScrollBars=ScrollBars.Both};
    private DataTable? codeResult;
    private readonly Button export=new(){Text="Export all evidence HTML…",AutoSize=true,Enabled=false},report=new(){Text="Demand and basis to report…",AutoSize=true,Enabled=false};
    private JointCapture? i,j;private Result? result;private Section? section;
    private static DataGridView Grid()=>new(){Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells};
    internal ConnectedConfinementForm(cSapModel model)
    {
        this.model=model;Text="Connected column — beam-hinge demand and confinement trial (review only)";Size=new(1320,800);MinimumSize=new(900,600);
        var properties=new PropertyGrid{Dock=DockStyle.Left,Width=410,ToolbarVisible=false,SelectedObject=input};properties.PropertyValueChanged+=(_,_)=>Clear();
        var tab=new TabControl{Dock=DockStyle.Fill};
        foreach(var t in new[]{("Selected-case demand",demand),("Unqualified legacy trial",trial),("Actual source and inputs",basis),("Code worksheet results",code)})tab.TabPages.Add(new TabPage(t.Item1){Controls={t.Item2}});
        tab.TabPages.Add(new TabPage("Reviewed face resistance TSV"){Controls={worksheet,new Label{Dock=DockStyle.Top,Height=105,Text="Eight rows (I/J × X/Y × +/-), exactly 21 tab-separated fields (no header): end | axis | sense | negative beam ID | positive beam ID | below column ID | above column ID | below compression kN | above compression kN | signed negative beam face force kN | signed positive beam face force kN | signed column contribution kN | effective breadth mm | effective depth mm | reviewed joint stress factor | SCWB target | reviewed column shear resistance kN | adopted clause evidence | face + axial basis | joint geometry/confinement basis | column shear basis. Supplied capacities/forces must use adopted clause basis and concurrent column axial loads. Not automatic code certification."}}});
        worksheet.TextChanged+=(_,_)=>{codeResult=null;code.DataSource=null;};
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Padding=new(6)};
        void Btn(string title,Action work){var b=new Button{Text=title,AutoSize=true};b.Click+=(_,_)=>{try{work();}catch(Exception ex){status.Text=ex.Message;}};bar.Controls.Add(b);}
        Btn("Capture I joint…",()=>Read("I"));Btn("Capture J joint…",()=>Read("J"));bar.Controls.Add(reviewed);Btn("Review transfer and trial",BuildTrial);Btn("Build reviewed resistance worksheet",BuildCode);Btn("Worksheet + basis to report",()=>{if(codeResult==null||result==null)throw new InvalidDataException("Build worksheet first.");Verify();ScheduleExport.Save(this,codeResult,result.Basis);});
        bar.Controls.AddRange([export,report]);export.Click+=(_,_)=>Save();report.Click+=(_,_)=>{if(result==null)return;try{Verify();ScheduleExport.Save(this,result.Demand,result.Basis);}catch(Exception e){Clear();status.Text=e.Message;}};
        reviewed.CheckedChanged+=(_,_)=>{if(!reviewed.Checked)Clear(false);};
        Controls.AddRange([tab,properties,status,bar]);status.Text="Capture the same column I and J for one exact Finished selected static output case. The approved code basis and actual uniform cage are required. No SCWB or joint shear approval.";
    }
    private void Clear(bool uncheck=true){if(uncheck)reviewed.Checked=false;result=null;section=null;codeResult=null;demand.DataSource=trial.DataSource=basis.DataSource=code.DataSource=null;export.Enabled=report.Enabled=false;}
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
        result=Build(ci,cj,section,ReadSettings());
        demand.DataSource=result.Demand;trial.DataSource=result.Trial;basis.DataSource=result.Basis;export.Enabled=report.Enabled=true;
        status.Text="Transferred actual column section, height, signed selected-case forces and independently reviewed opposed beam pairs. Demand component and trial only: full design NOT CHECKED.";
    }
    private Settings ReadSettings()=>new(input.AdoptedAmendmentEvidence,input.GeometryAndCaseReview,input.SwayEvidence,input.ClearHeightMm,input.CoverMm,input.FckMPa,input.FyMainMPa,input.FyHoopMPa,input.BarsB,input.BarsD,input.MainDiaMm,input.HoopDiaMm,input.FullHeight,reviewed.Checked);
    private void BuildCode()
    {
        codeResult=null;code.DataSource=null;
        if(result==null||section==null||i==null||j==null)throw new InvalidDataException("Build reviewed transfer with both exact ends first.");
        Verify();
        double Num(string x)=>double.TryParse(x,NumberStyles.Float,CultureInfo.InvariantCulture,out var n)&&double.IsFinite(n)?n:throw new InvalidDataException("Use finite dot-decimal worksheet values.");
        var lines=worksheet.Text.Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries).Select(x=>x.Split('\t').Select(y=>y.Trim()).ToArray()).ToArray();
        if(lines.Length!=8||lines.Any(x=>x.Length!=21||x.Any(string.IsNullOrWhiteSpace)))throw new InvalidDataException("Eight complete 21-field TSV rows required.");
        var f=lines.Select(x=>new ConnectedCodeChecks.Face(x[0],x[1],x[2],x[3],x[4],x[5],x[6],Num(x[7]),Num(x[8]),Num(x[9]),Num(x[10]),Num(x[11]),Num(x[12]),Num(x[13]),Num(x[14]),Num(x[15]),Num(x[16]),x[17],x[18],x[19],x[20])).ToArray();
        codeResult=ConnectedCodeChecks.Build(i,j,section,ReadSettings(),f,reviewed.Checked);
        code.DataSource=codeResult;
        status.Text="Reviewed resistance worksheet calculated: supplied clause factors and selected-case face evidence only. Full code and detailing NOT CHECKED.";
    }
    private void Save()
    {
        if(result==null)return;
        try{Verify();using var dlg=new SaveFileDialog{Filter="Reviewed HTML|*.html",FileName="connected-column-confinement-review.html"};if(dlg.ShowDialog(this)!=DialogResult.OK)return;
            var text=new StringBuilder("<!doctype html><html><meta charset='utf-8'><title>Connected column trial</title><h1>Connected column demand and unqualified confinement trial — NOT FOR CONSTRUCTION</h1>");
            using var writer=new StringWriter(text,CultureInfo.InvariantCulture);foreach(var t in new[]{result.Demand,result.Trial,result.Basis,codeResult}.OfType<DataTable>())ScheduleExport.WriteReportTable(writer,t.TableName,ScheduleExport.Rows(t),"Single selected case; demand and trial only.");
            File.WriteAllText(dlg.FileName,text.Append("</html>").ToString(),new UTF8Encoding(false));}catch(Exception e){Clear();status.Text=e.Message;}
    }
}
