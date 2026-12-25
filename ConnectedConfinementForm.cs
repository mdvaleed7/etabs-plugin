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
    private ConnectedAciSmfReview.Result? aciResult;
    private ConnectedIsPmEnvelope.Result? isEnvelope;
    private readonly TextBox isRoster=new(){Dock=DockStyle.Fill,Multiline=true,AcceptsTab=true,WordWrap=false,ScrollBars=ScrollBars.Both},isRows=new(){Dock=DockStyle.Fill,Multiline=true,AcceptsTab=true,WordWrap=false,ScrollBars=ScrollBars.Both},isTarget=new(){Width=70},isAdopted=new(){Width=450};
    private readonly CheckBox isReviewed=new(){Text="Reviewed complete applicable IS combinations, adopted code/edition/amendments, concurrent signed axial sources and design P-M capacities; no ACI factors",AutoSize=true};
    private readonly DataGridView isAll=Grid(),isGov=Grid(),isBasis=Grid();
    private readonly TextBox aciGeo=new(){Dock=DockStyle.Fill,Multiline=true,AcceptsTab=true,WordWrap=false,ScrollBars=ScrollBars.Both},aciCases=new(){Dock=DockStyle.Fill,Multiline=true,AcceptsTab=true,WordWrap=false,ScrollBars=ScrollBars.Both},aciFc=new(){Width=75},aciScope=new(){Width=380};
    private readonly CheckBox aciReviewed=new(){Text="Reviewed adopted ACI 318-19(22), no local modifications to selected provisions; normalweight Grade 60 interior SMF, centered continuous identical columns, four centered continuous beams, actual transverse reinforcement/anchorage and exact nominal/probable evidence",AutoSize=true};
    private readonly DataGridView aciChecks=Grid(),aciBasis=Grid();
    private readonly CheckBox calculatePm=new(){Text="Calculate column Mn from reviewed bars (ACI only)",AutoSize=true},pmReviewed=new(){Text="Reviewed same actual global face orientation, bar coordinates/areas, material, Grade60 tied uniaxial section scope and common-rotation signs",AutoSize=true};
    private readonly TextBox pmMaterial=new(){Dock=DockStyle.Fill,Multiline=true,AcceptsTab=true,WordWrap=false,ScrollBars=ScrollBars.Both},pmBars=new(){Dock=DockStyle.Fill,Multiline=true,AcceptsTab=true,WordWrap=false,ScrollBars=ScrollBars.Both},pmDirection=new(){Dock=DockStyle.Fill,Multiline=true,AcceptsTab=true,WordWrap=false,ScrollBars=ScrollBars.Both};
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
        var isTop=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,WrapContents=true};isTop.Controls.AddRange([new Label{Text="Reviewed IS ratio target",AutoSize=true},isTarget,new Label{Text="Adopted IS clause/edition check evidence",AutoSize=true},isAdopted,isReviewed]);
        var isStart=new TabPage("IS all-case P-M roster"){Controls={isRoster,new Label{Dock=DockStyle.Top,Height=80,Text="Primary Indian-code review: one TSV row per required combination/direction/sense = axis X/Y | sense +/- | exact native/load-combination ID | evidence of applicability and complete roster. All axes and senses; include the captured selected case. The same declared roster is required at both I/J joints. No default ratio, formula or unverified clause value."},isTop}};
        tab.TabPages.Add(isStart);
        tab.TabPages.Add(new TabPage("IS P-M capacities per case TSV"){Controls={isRows,new Label{Dock=DockStyle.Top,Height=86,Text="Each declared case and BOTH joint ends: I/J | axis X/Y | sense +/- | exact case ID | below column ID | above column ID | signed below Pu kN (compression +) | signed above Pu kN | below design MR kNm | above design MR kNm | exact saved SHA256 | original axial source evidence | independent actual IS design P-M and developed beam capacity evidence. Selected case must match captured native axial and any nonplaceholder capacity; other cases require reviewed source."}}});
        var isCaseTab=new TabPage("IS all declared ratios"){Controls={isAll}};tab.TabPages.Add(isCaseTab);
        var isGovTab=new TabPage("IS governing concurrent cases"){Controls={isGov}};tab.TabPages.Add(isGovTab);tab.TabPages.Add(new TabPage("IS complete source basis"){Controls={isBasis}});
        foreach(var t in new[]{isRoster,isRows,isTarget,isAdopted})t.TextChanged+=(_,_)=>{isReviewed.Checked=false;ClearIs();};isReviewed.CheckedChanged+=(_,_)=>ClearIs();
        var aciTop=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,WrapContents=true};aciTop.Controls.AddRange([new Label{Text="Actual joint cylinder f'c psi",AutoSize=true},aciFc,new Label{Text="Scope / adopted code / axial envelope & reinforcement evidence",AutoSize=true},aciScope,aciReviewed]);
        tab.TabPages.Add(new TabPage("ACI geometry TSV"){Controls={aciGeo,new Label{Dock=DockStyle.Top,Height=90,Text="Eight rows: endpoint I/J | side -X/+X/-Y/+Y | exact beam ID | actual width mm | depth mm | clear extension from joint face mm | largest Grade60 longitudinal diameter mm | geometry and continuity evidence. All four beams centered, continuous, transverse width/extension/rebar requirements verified; explicitly review two continuous top/bottom bars, required stirrups, joint confinement, development and material basis."},aciTop}});
        tab.TabPages.Add(new TabPage("ACI face mechanics TSV"){Controls={aciCases,new Label{Dock=DockStyle.Top,Height=80,Text="Eight rows: end I/J | axis X/Y | sense +/- | exact below compression kN | exact above compression kN | developed negative beam tensile As mm² | developed positive beam tensile As mm² | negative beam probable Mpr kNm | positive beam probable Mpr kNm | opposing probable column shear kN (positive magnitude) | nominal face Mn and lowest axial/slab review evidence | compatible Mpr/column shear distribution, zero beam axial, force projection and probable face basis. Capture nominal capacities using target 1.2, not phiMn or Mpr. Optional calculated column Mn: captured column input rows may be zero placeholders; original retained, beam nominal capacities remain explicit."}}});
        tab.TabPages.Add(new TabPage("ACI selected-case inequalities"){Controls={aciChecks}});tab.TabPages.Add(new TabPage("ACI exact source basis"){Controls={aciBasis}});
        tab.TabPages.Add(new TabPage("ACI column Mn material TSV"){Controls={pmMaterial,new Label{Dock=DockStyle.Top,Height=77,Text="Optional calculated Mn (selected-case only): four rows = selected endpoint I/J | exact column ID | native I/J end | actual f'c psi | reviewed minimum clear cover mm | reviewed clear bar gap mm | actual material and section evidence. Same assigned rectangular section and global orientation; normalweight tied Grade60 only."},pmReviewed}});
        pmReviewed.Dock=DockStyle.Bottom;
        tab.TabPages.Add(new TabPage("ACI column Mn bars TSV"){Controls={pmBars,new Label{Dock=DockStyle.Top,Height=70,Text="One row per actual developed bar: selected endpoint I/J | exact column ID | native I/J end | bar ID | center X mm from negative global-X face | center Y mm from negative global-Y face | nominal area mm². Use actual reviewed cage coordinates, not an inferred uniform cage. Four physical column-end sets; no inferred or missing bars."}}});
        tab.TabPages.Add(new TabPage("ACI column Mn sign TSV"){Controls={pmDirection,new Label{Dock=DockStyle.Top,Height=65,Text="Eight rows (each exact column end × X/Y): endpoint | column ID | native end | frame-plane axis X/Y | compression face for positive joint rotation (+/- global face along axis) | independent sign evidence. Negative rotation uses opposite compression face."}}});
        foreach(var t in new[]{pmMaterial,pmBars,pmDirection})t.TextChanged+=(_,_)=>{pmReviewed.Checked=false;ClearAci();};
        calculatePm.CheckedChanged+=(_,_)=>{pmReviewed.Checked=false;ClearAci();};pmReviewed.CheckedChanged+=(_,_)=>ClearAci();
        foreach(var t in new[]{aciGeo,aciCases,aciFc,aciScope})t.TextChanged+=(_,_)=>{aciReviewed.Checked=false;ClearAci();};
        aciReviewed.CheckedChanged+=(_,_)=>ClearAci();
        worksheet.TextChanged+=(_,_)=>{codeResult=null;code.DataSource=null;};
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Padding=new(6)};
        var family=new ComboBox{Width=220,DropDownStyle=ComboBoxStyle.DropDownList};family.Items.AddRange(["IS (primary / reviewed code)","ACI (optional / bounded code)","Eurocode (not implemented)"]);family.SelectedIndex=0;bar.Controls.Add(family);
        tab.SelectedTab=isStart;
        family.SelectedIndexChanged+=(_,_)=>{if(family.SelectedIndex==0)tab.SelectedTab=isStart;else if(family.SelectedIndex==1)tab.SelectedTab=tab.TabPages.Cast<TabPage>().Single(x=>x.Text=="ACI geometry TSV");else status.Text="Eurocode design not implemented; supply adopted code/National Annex and independently verify before any extension.";};
        void Btn(string title,Action work){var b=new Button{Text=title,AutoSize=true};b.Click+=(_,_)=>{try{work();}catch(Exception ex){status.Text=ex.Message;}};bar.Controls.Add(b);}
        Btn("Capture I joint…",()=>Read("I"));Btn("Capture J joint…",()=>Read("J"));bar.Controls.Add(reviewed);Btn("Review IS transfer and trial",()=>{if(family.SelectedIndex!=0)throw new InvalidDataException("Choose IS primary review first.");BuildTrial();});Btn("Build reviewed IS resistance worksheet",()=>{if(family.SelectedIndex!=0)throw new InvalidDataException("Choose IS primary review first.");BuildCode();});Btn("Worksheet + basis to report",()=>{if(codeResult==null||result==null)throw new InvalidDataException("Build worksheet first.");Verify();ScheduleExport.Save(this,codeResult,result.Basis);});
        Btn("Build IS P-M combination ledger",()=>{if(family.SelectedIndex!=0)throw new InvalidDataException("Choose IS primary review first.");BuildIs();tab.SelectedTab=isGovTab;});
        Btn("IS complete register HTML…",()=>{if(isEnvelope==null)throw new InvalidDataException("Build reviewed IS ledger first.");Verify();using var dlg=new SaveFileDialog{Filter="Reviewed HTML|*.html",FileName="is-scwb-combination-review.html"};if(dlg.ShowDialog(this)!=DialogResult.OK)return;var text=new StringBuilder("<!doctype html><html><meta charset='utf-8'><title>IS all-case reviewed SCWB</title><h1>IS all-case SCWB — NOT FOR CONSTRUCTION</h1>");using var writer=new StringWriter(text,CultureInfo.InvariantCulture);foreach(var t in new[]{isEnvelope.Governing,isEnvelope.Cases,isEnvelope.Basis})ScheduleExport.WriteReportTable(writer,t.TableName,ScheduleExport.Rows(t),"Reviewed design P-M evidence; no complete code approval.");File.WriteAllText(dlg.FileName,text.Append("</html>").ToString(),new UTF8Encoding(false));});
        Btn("Build ACI interior SMF worksheet",()=>{if(family.SelectedIndex!=1)throw new InvalidDataException("Choose optional ACI review first; IS inputs are separate.");BuildAci();tab.SelectedTab=tab.TabPages.Cast<TabPage>().Single(x=>x.Text=="ACI selected-case inequalities");});Btn("ACI worksheet + basis report…",()=>{if(aciResult==null)throw new InvalidDataException("Build bounded ACI worksheet first.");Verify();ScheduleExport.Save(this,aciResult.Checks,aciResult.Basis);});
        bar.Controls.AddRange([calculatePm,export,report]);export.Click+=(_,_)=>Save();report.Click+=(_,_)=>{if(result==null)return;try{Verify();ScheduleExport.Save(this,result.Demand,result.Basis);}catch(Exception e){Clear();status.Text=e.Message;}};
        reviewed.CheckedChanged+=(_,_)=>{if(!reviewed.Checked)Clear(false);};
        Controls.AddRange([tab,properties,status,bar]);status.Text="Capture the same column I and J for one exact Finished selected static output case. The approved code basis and actual uniform cage are required. No SCWB or joint shear approval.";
    }
    private void ClearIs(){isEnvelope=null;isAll.DataSource=isGov.DataSource=isBasis.DataSource=null;}
    private void ClearAci(){aciResult=null;aciChecks.DataSource=aciBasis.DataSource=null;}
    private void Clear(bool uncheck=true){if(uncheck){reviewed.Checked=false;aciReviewed.Checked=false;pmReviewed.Checked=false;isReviewed.Checked=false;}ClearIs();ClearAci();result=null;section=null;codeResult=null;demand.DataSource=trial.DataSource=basis.DataSource=code.DataSource=null;export.Enabled=report.Enabled=false;}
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
    private void BuildIs()
    {
        ClearIs();Verify();if(i==null||j==null)throw new InvalidDataException("Capture both exact ends first.");
        static double N(string x)=>double.TryParse(x,NumberStyles.Float,CultureInfo.InvariantCulture,out var n)&&double.IsFinite(n)?n:throw new InvalidDataException("Use finite dot-decimal worksheet values.");
        static string[][] Rows(string text,int count){var lines=text.Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries).Select(x=>x.Split('\t').Select(y=>y.Trim()).ToArray()).ToArray();if(lines.Length==0||lines.Any(x=>x.Length!=count||x.Any(string.IsNullOrWhiteSpace)))throw new InvalidDataException("Complete exact TSV rows required.");return lines;}
        var roster=Rows(isRoster.Text,4).Select(x=>new ConnectedIsPmEnvelope.RequiredCase(x[0],x[1],x[2],x[3])).ToArray();
        var rows=Rows(isRows.Text,13).Select(x=>new ConnectedIsPmEnvelope.CaseRow(x[0],x[1],x[2],x[3],x[4],x[5],N(x[6]),N(x[7]),N(x[8]),N(x[9]),x[10],x[11],x[12])).ToArray();
        isEnvelope=ConnectedIsPmEnvelope.Build(i,j,roster,rows,N(isTarget.Text),isAdopted.Text,isReviewed.Checked);
        isAll.DataSource=isEnvelope.Cases;isGov.DataSource=isEnvelope.Governing;isBasis.DataSource=isEnvelope.Basis;
        status.Text="IS-primary reviewed P-M ledger: each declared same-case ratio and governing ties; no cross-case maxima. Complete engineering and missing code/amendments NOT CHECKED.";
    }
    private void BuildAci()
    {
        ClearAci();Verify();if(i==null||j==null)throw new InvalidDataException("Capture both ends first.");
        section=ReadSection(i.Column);
        static double N(string x)=>double.TryParse(x,NumberStyles.Float,CultureInfo.InvariantCulture,out var n)&&double.IsFinite(n)?n:throw new InvalidDataException("Use finite dot-decimal worksheet values.");
        static string[][] Rows(string text,int count,int expected=8){var lines=text.Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries).Select(x=>x.Split('\t').Select(y=>y.Trim()).ToArray()).ToArray();if((expected>0&&lines.Length!=expected)||lines.Length==0||lines.Any(x=>x.Length!=count||x.Any(string.IsNullOrWhiteSpace)))throw new InvalidDataException("Complete exact TSV rows required.");return lines;}
        var g=Rows(aciGeo.Text,8).Select(x=>new ConnectedAciSmfReview.BeamGeometry(x[0],x[1],x[2],N(x[3]),N(x[4]),N(x[5]),N(x[6]),x[7])).ToArray();
        var c=Rows(aciCases.Text,12).Select(x=>new ConnectedAciSmfReview.CaseRow(x[0],x[1],x[2],N(x[3]),N(x[4]),N(x[5]),N(x[6]),N(x[7]),N(x[8]),N(x[9]),x[10],x[11])).ToArray();
        if(calculatePm.Checked)
        {
            var m=Rows(pmMaterial.Text,7,4).Select(x=>new AciColumnNominalReview.Material(x[0],x[1],x[2],N(x[3]),N(x[4]),N(x[5]),x[6])).ToArray();
            var b=Rows(pmBars.Text,7,0).Select(x=>new AciColumnNominalReview.BarRow(x[0],x[1],x[2],x[3],N(x[4]),N(x[5]),N(x[6]))).ToArray();
            var d=Rows(pmDirection.Text,6).Select(x=>new AciColumnNominalReview.Direction(x[0],x[1],x[2],x[3],x[4],x[5])).ToArray();
            var replacement=AciColumnNominalReview.Apply(i,j,section,m,b,d,pmReviewed.Checked&&aciReviewed.Checked);
            aciResult=ConnectedAciSmfReview.Build(replacement.I,replacement.J,section,g,c,N(aciFc.Text),aciScope.Text,aciReviewed.Checked);
            foreach(System.Data.DataRow row in replacement.Basis.Rows)aciResult.Basis.Rows.Add(row.ItemArray);
        }
        else aciResult=ConnectedAciSmfReview.Build(i,j,section,g,c,N(aciFc.Text),aciScope.Text,aciReviewed.Checked);
        aciChecks.DataSource=aciResult.Checks;aciBasis.DataSource=aciResult.Basis;status.Text="Selected-case ACI nominal SCWB and bounded probable-mechanism joint shear inequalities calculated; full code design NOT CHECKED. No IS factors applied.";
    }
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
