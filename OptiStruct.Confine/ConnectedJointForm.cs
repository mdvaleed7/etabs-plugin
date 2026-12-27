using System.Data;
using System.Globalization;
using System.Text;
using System.Text.Json;
using ETABSv1;

namespace CSiNET8PluginExample1;
internal sealed class ConnectedJointForm : Form
{
    private readonly cSapModel _model;
    private readonly ComboBox _column=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=145};
    private readonly ComboBox _end=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=48};
    private readonly ComboBox _case=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=160};
    private readonly TextBox _target=new(){Width=85},_basis=new(){Width=430},_scope=new(){Width=430},_terminal=new(){Width=430};
    private readonly CheckBox _review=new(){AutoSize=true,Text="I reviewed compatible common-rotation face capacities and exclusions independently"};
    private readonly Label _status=new(){Dock=DockStyle.Bottom,Height=54,Padding=new(6)};
    private readonly TabControl _tabs=new(){Dock=DockStyle.Fill};
    private readonly DataGridView _geometry=Grid(),_capacities=Grid(false),_summary=Grid(),_actions=Grid();
    private ConnectedJointReview.Roster? _roster;
    private ReportSource? _source;
    private string _selectedColumn="",_selectedEnd="";
    internal ConnectedConfinementReview.JointCapture? Accepted {get;private set;}
    private static DataGridView Grid(bool ro=true)=>new(){Dock=DockStyle.Fill,ReadOnly=ro,AllowUserToAddRows=false,AllowUserToDeleteRows=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.AllCells};
    public ConnectedJointForm(cSapModel model,bool acceptForConfinement=false)
    {
        _model=model;Text="Connected beam-column joint evidence — review only";Size=new(1260,820);MinimumSize=new(960,650);StartPosition=FormStartPosition.CenterParent;
        var controls=new FlowLayoutPanel{Dock=DockStyle.Top,Height=155,AutoScroll=true,Padding=new(5),WrapContents=true};
        void Labelled(string label,Control c){controls.Controls.Add(new Label{Text=label,AutoSize=true,Padding=new(0,8,0,0)});controls.Controls.Add(c);}
        void Button(string title,Action work){var b=new Button{Text=title,AutoSize=true};b.Click+=(_,_)=>{try{work();}catch(Exception ex){_status.Text=ex.Message;MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}};controls.Controls.Add(b);}
        Labelled("Exact column object ID",_column);_end.Items.AddRange(["I","J"]);_end.SelectedIndex=0;Labelled("Native end",_end);
        Button("Refresh IDs",RefreshIds);Button("Read physical joint",Read);
        Labelled("Single static output case",_case);Button("Read local end actions",ReadActions);
        Labelled("Reviewed ratio target",_target);Labelled("Code / target reference",_basis);
        Labelled("Frame scope + slab / area exclusions",_scope);Labelled("Terminal condition (if one column)",_terminal);controls.Controls.Add(_review);
        Button("Review independent capacities",()=>{var r=Build();_summary.DataSource=r.Summary;_tabs.SelectedIndex=2;_status.Text="Frame-only arithmetic reference; code compliance, joint shear and effective slab contribution NOT CHECKED.";});
        Button("Export full HTML…",()=>{var r=Build();using var d=new SaveFileDialog{Filter="HTML report|*.html",FileName="connected-joint-review.html"};if(d.ShowDialog(this)==DialogResult.OK)File.WriteAllText(d.FileName,ConnectedJointReview.Html(r),new UTF8Encoding(false));});
        Button("Summary to report…",()=>{var r=Build();var basis=r.Basis.Clone();basis.Merge(r.Basis);foreach(DataRow row in r.CapacityRows.Rows)basis.Rows.Add("Reviewed member capacity",string.Join(" | ",row.ItemArray.Select(v=>v?.ToString())));foreach(DataRow row in r.Geometry.Rows)basis.Rows.Add("Physical roster",string.Join(" | ",row.ItemArray.Select(v=>v?.ToString())));if(r.Actions!=null)foreach(DataRow row in r.Actions.Rows)basis.Rows.Add("Local actions",string.Join(" | ",row.ItemArray.Select(v=>v?.ToString())));ScheduleExport.Save(this,r.Summary,basis);});
        if(acceptForConfinement)Button("Accept joint for column confinement",()=>{var r=Current();var caps=ReadCaps();var actions=CaptureActions(r,_case.Text,_source!);_ = ConnectedJointReview.Build(r,caps,Number(_target.Text),_basis.Text,_scope.Text,_terminal.Text,_review.Checked,ConnectedJointReview.ActionTable(r,_case.Text,actions));Accepted=new(r,_selectedColumn,_selectedEnd,_case.Text,caps,actions,Number(_target.Text),_basis.Text,_scope.Text,_terminal.Text);DialogResult=DialogResult.OK;Close();});
        foreach(var item in new[]{("Physical connection roster",_geometry),("Independent end capacities",_capacities),("Opposed capacity sums",_summary),("Original local actions",_actions)})
        {var tab=new TabPage(item.Item1);tab.Controls.Add(item.Item2);_tabs.TabPages.Add(tab);}
        Controls.AddRange([_tabs,_status,controls]);
        _column.SelectedIndexChanged+=(_,_)=>Clear();_end.SelectedIndexChanged+=(_,_)=>Clear();_case.SelectedIndexChanged+=(_,_)=>{_actions.DataSource=null;_summary.DataSource=null;};
        _capacities.CellValueChanged+=(_,_)=>_summary.DataSource=null;
        foreach(var c in new[]{_target,_basis,_scope,_terminal})c.TextChanged+=(_,_)=>_summary.DataSource=null;
        _review.CheckedChanged+=(_,_)=>_summary.DataSource=null;
        RefreshIds();_status.Text="Read a physical joint first, then enter independent capacities for each axis/member. No ETABS settings or model assignments are changed.";
    }
    private static void Check(int code,string msg){if(code!=0)throw new InvalidDataException(msg+" (CSI "+code+").");}
    private static void Need(bool condition,string msg){if(!condition)throw new InvalidDataException(msg);}
    private void Clear(){_roster=null;_source=null;_geometry.DataSource=null;_capacities.DataSource=null;_summary.DataSource=null;_actions.DataSource=null;_review.Checked=false;}
    private string[] Frames()
    {
        int n=0;string[] ids=[];Check(_model.FrameObj.GetNameList(ref n,ref ids),"Read exact frame list");
        Need(n>0&&ids.Length==n&&ids.All(x=>!string.IsNullOrWhiteSpace(x))&&ids.Distinct(StringComparer.OrdinalIgnoreCase).Count()==n,"Incomplete frame list.");return ids;
    }
    private void RefreshIds()
    {
        Clear();var cs=new List<string>();foreach(var id in Frames()){eFrameDesignOrientation kind=default;Check(_model.FrameObj.GetDesignOrientation(id,ref kind),"Frame orientation "+id);if(kind==eFrameDesignOrientation.Column)cs.Add(id);}
        _column.Items.Clear();_column.Items.AddRange(cs.OrderBy(x=>x,StringComparer.Ordinal).ToArray());if(_column.Items.Count>0)_column.SelectedIndex=0;
        int n=0;string[] cases=[];Check(_model.LoadCases.GetNameList(ref n,ref cases,eLoadCaseType.LinearStatic),"Read linear-static cases");Need(n>=0&&cases.Length==n&&cases.Distinct(StringComparer.OrdinalIgnoreCase).Count()==n,"Incomplete static case list.");
        _case.Items.Clear();_case.Items.AddRange(cases);if(n>0)_case.SelectedIndex=0;
    }
    private ConnectedJointReview.Roster CaptureRoster(string column,string end,ReportSource source)
    {
        Need(source.DiskSha256.Length==64,"Save the model before reading its exact joint roster.");
        string ci="",cj="";Check(_model.FrameObj.GetPoints(column,ref ci,ref cj),"Selected column endpoints");Need(ci!=cj&&end is "I" or "J","Invalid exact column end.");
        eFrameDesignOrientation ck=default;Check(_model.FrameObj.GetDesignOrientation(column,ref ck),"Selected column kind");Need(ck==eFrameDesignOrientation.Column,"Exact selection is not a column.");
        string joint=end=="I"?ci:cj,label="",story="";Check(_model.PointObj.GetLabelFromName(joint,ref label,ref story),"Joint name and story");
        int n=0;int[] types=[],numbers=[];string[] ids=[];Check(_model.PointObj.GetConnectivity(joint,ref n,ref types,ref ids,ref numbers),"Exact native joint connectivity");
        Need(n>0&&types.Length==n&&ids.Length==n&&numbers.Length==n&&ids.Select((id,i)=>(types[i],id)).Distinct().Count()==n,"Incomplete/duplicate native connectivity.");
        var topology=new GeometricTopologyAnalyzer(_model,GravityUnits.From(_model.GetPresentUnits()));
        ConnectedJointReview.Point Point(string id){var p=topology.ReadPoint(id);return new(p.Id,p.X*1000,p.Y*1000,p.Z*1000);}
        var point=Point(joint);var frames=new List<ConnectedJointReview.End>();var others=new List<ConnectedJointReview.Other>();
        var independent=new HashSet<string>(StringComparer.Ordinal);
        foreach(var id in Frames()){string i="",j="";Check(_model.FrameObj.GetPoints(id,ref i,ref j),"Corroborate frame endpoint "+id);if(i==joint||j==joint)independent.Add(id);}
        for(int k=0;k<n;k++)
        {
            string id=ids[k];if(types[k]!=2){others.Add(new(types[k],id,numbers[k]));continue;}
            string i="",j="",fl="",fs="",sec="",auto="";eFrameDesignOrientation kind=default;
            Check(_model.FrameObj.GetPoints(id,ref i,ref j),"Connected frame endpoints "+id);Need(i!=j&&(i==joint||j==joint)&&numbers[k]==(i==joint?1:2),"Native connectivity/end numbering contradicts object points for "+id);
            Check(_model.FrameObj.GetDesignOrientation(id,ref kind),"Connected frame orientation "+id);Check(_model.FrameObj.GetLabelFromName(id,ref fl,ref fs),"Connected frame label "+id);Check(_model.FrameObj.GetSection(id,ref sec,ref auto),"Connected frame section "+id);
            Need(!string.IsNullOrWhiteSpace(sec)&&(string.IsNullOrWhiteSpace(auto)||auto.Equals("None",StringComparison.OrdinalIgnoreCase)),"Unresolved auto section on "+id);
            frames.Add(new(id,fl,fs,sec,kind==eFrameDesignOrientation.Column?"Column":kind==eFrameDesignOrientation.Beam?"Beam":"Unsupported",i==joint?"I":"J",point,Point(i==joint?j:i)));
        }
        Need(independent.SetEquals(frames.Select(f=>f.Id))&&independent.Contains(column),"Independent endpoint scan disagrees with native connectivity.");
        var roster=new ConnectedJointReview.Roster(source.Path,source.Units,source.DiskSha256,joint,label,story,frames.OrderBy(f=>f.Id,StringComparer.Ordinal).ToArray(),others.OrderBy(o=>o.Type).ThenBy(o=>o.Id,StringComparer.Ordinal).ToArray());
        ConnectedJointReview.Validate(roster);Need(source==ReportSource.Read(_model),"Model source changed during joint read.");return roster;
    }
    private void Read()
    {
        Clear();string col=_column.Text,end=_end.Text;var source=ReportSource.Read(_model);var r=CaptureRoster(col,end,source);_roster=r;_source=source;_selectedColumn=col;_selectedEnd=end;
        _geometry.DataSource=ConnectedJointReview.GeometryTable(r);
        var t=new DataTable("Independent end capacities");foreach(var name in new[]{"Member ID","Native end","Lateral axis","Positive kNm","Negative kNm","Independent source / sign / axial basis"})t.Columns.Add(name);
        foreach(var row in ConnectedJointReview.Expected(r))t.Rows.Add(row.Member,row.NativeEnd,row.Axis,"","","");
        _capacities.DataSource=t;for(int i=0;i<3;i++)_capacities.Columns[i].ReadOnly=true;
        _tabs.SelectedIndex=0;_status.Text=$"Exact joint {r.Joint}: {r.Ends.Length} connected frames, {r.Others.Length} other connections. Review scope and independent capacities. No native design capacity inferred.";
    }
    private ConnectedJointReview.Roster Current()
    {
        var r=_roster??throw new InvalidOperationException("Read physical joint first.");var s=_source??throw new InvalidOperationException("Read source first.");
        Need(s==ReportSource.Read(_model)&&_selectedColumn==_column.Text&&_selectedEnd==_end.Text,"Model/selection changed. Read joint again.");
        var now=CaptureRoster(_selectedColumn,_selectedEnd,s);
        Need(JsonSerializer.Serialize(r)==JsonSerializer.Serialize(now),"Physical roster changed. Read joint again.");return r;
    }
    private void CheckStatic(string name)
    {
        Need(_model.GetModelIsLocked()&&!string.IsNullOrWhiteSpace(name),"Need a locked analyzed model and selected static case.");
        int n=0,sub=0;string[] names=[];int[] states=[];eLoadCaseType kind=default;bool selected=false;
        Check(_model.LoadCases.GetTypeOAPI(name,ref kind,ref sub),"Read exact case type");
        Check(_model.Analyze.GetCaseStatus(ref n,ref names,ref states),"Read case status");
        Check(_model.Results.Setup.GetCaseSelectedForOutput(name,ref selected),"Read case output selection");
        Need(kind==eLoadCaseType.LinearStatic&&TallLiveEvidence.Finished(n,names,states).Contains(name)&&selected,"Select a Finished linear-static output case in ETABS. Reader does not change output selection.");
    }
    private void ReadActions()
    {
        _actions.DataSource=null;_summary.DataSource=null;var r=Current();
        var table=ReadStationTable(r,_case.Text,_source!);
        Current();_actions.DataSource=table;_tabs.SelectedIndex=3;
        _status.Text="Actual local actions at the reported end stations. Offset faces are not joint centrelines. No conversion to joint shear or capacity.";
    }

    private DataTable ReadStationTable(ConnectedJointReview.Roster r,string selected,ReportSource source)
    {
        double mm=GravityUnits.From(_model.GetPresentUnits()).Metres*1000;
        double Station(ConnectedJointReview.End e)
        {
            double i=double.NaN,j=double.NaN,rigid=double.NaN;bool auto=false;
            Check(_model.FrameObj.GetEndLengthOffset(e.Id,ref auto,ref i,ref j,ref rigid),"Read frame end offsets "+e.Id);
            Need(double.IsFinite(i)&&double.IsFinite(j)&&i>=0&&j>=0&&(i+j)*mm<e.Length,"Invalid end offsets on "+e.Id);
            return e.NativeEnd=="I"?i*mm:e.Length-j*mm;
        }
        var stations=r.Ends.ToDictionary(e=>e.Id,Station,StringComparer.Ordinal);
        var rows=ReadAtStations(r,selected,source,stations);
        Need(r.Ends.All(e=>Station(e)==stations[e.Id]),"End offsets changed during capture.");
        return ConnectedJointReview.StationTable(r,selected,rows,stations);
    }

    // Confinement still requires the original centreline stations and its separate review.
    private ConnectedJointReview.ActionRow[] CaptureActions(ConnectedJointReview.Roster r,string selected,ReportSource source)
    {
        var rows=ReadAtStations(r,selected,source,null);
        _=ConnectedJointReview.ActionTable(r,selected,rows);
        return rows;
    }

    private ConnectedJointReview.ActionRow[] ReadAtStations(ConnectedJointReview.Roster r,string selected,
        ReportSource source,IReadOnlyDictionary<string,double>? stations)
    {
        CheckStatic(selected);
        var u=GravityUnits.From(_model.GetPresentUnits());var rows=new List<ConnectedJointReview.ActionRow>();
        foreach(var e in r.Ends)
        {
            int n=0;string[] objects=[],elements=[],cases=[],steps=[];double[] x=[],y=[],step=[],p=[],v2=[],v3=[],t=[],m2=[],m3=[];
            Check(_model.Results.FrameForce(e.Id,eItemTypeElm.ObjectElm,ref n,ref objects,ref x,ref elements,ref y,ref cases,ref steps,ref step,ref p,ref v2,ref v3,ref t,ref m2,ref m3),"Read frame force "+e.Id);
            Need(n>0&&new Array[]{objects,x,elements,y,cases,steps,step,p,v2,v3,t,m2,m3}.All(a=>a!=null&&a.Length==n)&&objects.All(id=>id==e.Id)&&x.All(double.IsFinite),"Incomplete exact frame force arrays.");
            double mm=u.Metres*1000,f=u.Kilonewtons,m=f*u.Metres;
            double station=stations==null?e.Station:stations[e.Id];
            for(int i=0;i<n;i++)if(cases[i]==selected&&Math.Abs(x[i]*mm-station)<=.001)rows.Add(new(e.Id,e.NativeEnd,cases[i],steps[i]??"",step[i],x[i]*mm,p[i]*f,v2[i]*f,v3[i]*f,t[i]*m,m2[i]*m,m3[i]*m));
        }
        CheckStatic(selected);Need(source==ReportSource.Read(_model),"Model state changed during action capture.");return rows.ToArray();
    }
    internal void VerifyCapture(ConnectedConfinementReview.JointCapture c)
    {
        var s=ReportSource.Read(_model);Need(s.Path==c.Roster.Model&&s.Units==c.Roster.Units&&s.DiskSha256==c.Roster.SavedHash&&s.Locked,"Captured model/source changed.");
        var fresh=CaptureRoster(c.Column,c.End,s);Need(JsonSerializer.Serialize(fresh)==JsonSerializer.Serialize(c.Roster),"Joint roster changed.");
        var actions=CaptureActions(fresh,c.Case,s);
        Need(JsonSerializer.Serialize(actions)==JsonSerializer.Serialize(c.Actions),"Selected concurrent end result changed.");
    }
    private static double Number(string s){if(!double.TryParse(s,NumberStyles.Float,CultureInfo.CurrentCulture,out var x))throw new InvalidDataException("All numeric inputs must be explicitly supplied.");return x;}
    private ConnectedJointReview.Capacity[] ReadCaps()
    {
        _capacities.EndEdit();Need(_capacities.DataSource is DataTable,"Read joint first.");var table=(DataTable)_capacities.DataSource!;
        return table.Rows.Cast<DataRow>().Select(row=>new ConnectedJointReview.Capacity(row[0].ToString()!,row[1].ToString()!,row[2].ToString()!,Number(row[3].ToString()!),Number(row[4].ToString()!),row[5].ToString()!)).ToArray();
    }
    private ConnectedJointReview.Result Build()
    {
        var r=Current();var list=ReadCaps();
        // Re-read any previously selected native output rather than exporting stale in-memory values.
        if(_actions.DataSource is DataTable)ReadActions();
        return ConnectedJointReview.Build(r,list,Number(_target.Text),_basis.Text,_scope.Text,_terminal.Text,_review.Checked,_actions.DataSource as DataTable);
    }
}
