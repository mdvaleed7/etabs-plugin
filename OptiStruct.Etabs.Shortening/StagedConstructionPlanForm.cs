using System.Data;
using System.Globalization;
using ETABSv1;
using static CSiNET8PluginExample1.StagedConstructionPlanning;
namespace CSiNET8PluginExample1;
internal sealed class StagedConstructionPlanForm:Form
{
    private readonly cSapModel _model;
    private readonly TextBox _names=new(){Width=260},_elastic=new(){Width=110},_timed=new(){Width=110},_basis=new(){Width=330};
    private readonly CheckBox _review=new(){Text="Reviewed plan inputs",AutoSize=true};
    private readonly Label _status=new(){Dock=DockStyle.Bottom,Height=65,AutoEllipsis=true};
    private readonly TabControl _tabs=new(){Dock=DockStyle.Fill};
    private readonly DataTable _materials=Table("Material settings","Material","Strength MPa","E28 MPa","Strength basis (cube/cylinder)","Time model","Cement","RH %","h0 mm","Creep factor","Shrink factor","Drying start age d","Minimum load age d","Strength gain (Yes/No)","Evidence");
    private readonly DataTable _stages=Table("Stages","Number","Label","Duration days","Output (Yes/No)");
    private readonly DataTable _operations=Table("Operations","Stage","Sequence","Operation (Add/Load/Remove/Wait)","Group","Pattern","Increment factor","Cast day (Add only)","Evidence");
    private readonly DataGridView _mapped=Grid(true),_pairRead=Grid(true),_created=Grid(true);
    private readonly DataGridView _materialGrid=Grid(false),_stageGrid=Grid(false),_opGrid=Grid(false),_inventory=Grid(true),_result=Grid(true),_raw=Grid(true);
    private readonly Button _export=new(){Text="Export staged plan HTML…",AutoSize=true,MinimumSize=new Size(165,32),Enabled=false},
        _schedule=new(){Text="Export register…",AutoSize=true,MinimumSize=new Size(120,32),Enabled=false},
        _applyElastic=new(){Text="Apply Reviewed Elastic Case to ETABS…",AutoSize=true,MinimumSize=new Size(235,32),Enabled=false,Font=new Font("Segoe UI",9f,FontStyle.Bold)},
        _receipt=new(){Text="Export elastic receipt…",AutoSize=true,MinimumSize=new Size(145,32),Enabled=false};
    private ReportSource? _source;
    private Group[] _groups=[];
    private HashSet<string> _patterns=new(StringComparer.Ordinal),_existingCases=new(StringComparer.OrdinalIgnoreCase);
    private Plan? _plan;
    private bool _invalid;
    internal StagedConstructionPlanForm(cSapModel model)
    {
        _model=model;Text="Staged construction • reviewed material and case plans";
        Width=1360;Height=790;MinimumSize=new(940,620);StartPosition=FormStartPosition.CenterParent;
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Padding=new(8)};
        void Field(string label,Control c){bar.Controls.Add(new Label{Text=label,AutoSize=true,Padding=new(3,6,0,0)});bar.Controls.Add(c);c.TextChanged+=(_,_)=>{_review.Checked=false;ClearPlan();};}
        Field("Exact concrete groups (comma separated)",_names);Field("Elastic case (new / existing)",_elastic);Field("Timed case (new / existing)",_timed);Field("Adopted plan basis",_basis);
        var read=new Button{Text="Read group/material roster",AutoSize=true};bar.Controls.Add(read);
        var raw=new Button{Text="Read native time-dependent fields",AutoSize=true};bar.Controls.Add(raw);
        var readPair=new Button{Text="Read existing staged pair…",AutoSize=true};bar.Controls.Add(readPair);
        var build=new Button{Text="Review paired plan",AutoSize=true};
        bar.Controls.AddRange([_review,build]);
        var bottom=new FlowLayoutPanel{Dock=DockStyle.Bottom,AutoSize=true,Padding=new(8,6,8,6)};
        var closeBtn=new Button{Text="Close",AutoSize=true,MinimumSize=new Size(80,32)};closeBtn.Click+=(_,_)=>Close();
        bottom.Controls.AddRange([_applyElastic,_schedule,_export,_receipt,closeBtn]);
        void Page(string name,DataGridView grid,DataTable? data=null){if(data!=null)grid.DataSource=data;_tabs.TabPages.Add(new TabPage(name){Controls={grid}});}
        Page("1 Exact source groups",_inventory);Page("2 Reviewed material settings",_materialGrid,_materials);
        Page("3 Stage durations / output",_stageGrid,_stages);Page("4 Ordered operations",_opGrid,_operations);
        Page("5 Paired plan",_result);Page("Native material fields (read-only)",_raw);Page("CSI authoring map (no write)",_mapped);Page("Existing paired setup readback",_pairRead);Page("Created elastic case receipt",_created);
        foreach(var grid in new[]{_materialGrid,_stageGrid,_opGrid})
        {
            grid.CellBeginEdit+=(_,_)=>{_review.Checked=false;ClearPlan();};
            grid.DataError+=(_,e)=>{e.ThrowException=false;_invalid=true;ClearPlan();_status.Text="Correct invalid input row.";};
        }
        _materials.Columns["Material"]!.ReadOnly=true;
        foreach(var t in new[]{_materials,_stages,_operations})
        {t.RowChanged+=(_,_)=>{_invalid=false;_review.Checked=false;ClearPlan();};t.RowDeleted+=(_,_)=>{_review.Checked=false;ClearPlan();};}
        _review.CheckedChanged+=(_,_)=>ClearPlan();
        _names.TextChanged+=(_,_)=>{_source=null;_inventory.DataSource=null;};
        read.Click+=(_,_)=>Guard(ReadInventory);
        raw.Click+=(_,_)=>Guard(ReadRaw);
        readPair.Click+=(_,_)=>Guard(()=>{_pairRead.DataSource=null;var pair=StagedAssignmentNative.ReadPair(_model,_elastic.Text.Trim(),_timed.Text.Trim());_pairRead.DataSource=pair.Detail;_tabs.SelectedIndex=7;_status.Text="Compared native stage setup and options only; actual time material properties and engineering analysis NOT CHECKED.";ScheduleExport.Save(this,pair.Detail);});
        build.Click+=(_,_)=>Guard(BuildPlan);
        _applyElastic.Click+=(_,_)=>Guard(ApplyElastic);
        _receipt.Click+=(_,_)=>{if(_created.DataSource is DataTable t)ScheduleExport.Save(this,t);};
        _export.Click+=(_,_)=>Guard(()=>{
            if(_plan==null)throw new InvalidOperationException("Build current plan.");
            using var f=new SaveFileDialog{Filter="Printable HTML (*.html)|*.html",FileName="Staged-Construction-Plan.html"};
            if(f.ShowDialog(this)==DialogResult.OK){if(!Path.GetExtension(f.FileName).Equals(".html",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Use HTML extension.");File.WriteAllText(f.FileName,Html(_plan),new System.Text.UTF8Encoding(false));}
        });
        _schedule.Click+=(_,_)=>Guard(()=>{if(_plan!=null)ScheduleExport.Save(this,Register(_plan),StagedAssignmentEvidence.PlanMapping(_plan));});
        Controls.AddRange([_tabs,bar,_status,bottom]);
        UiTheme.Apply(this);
        _status.Text="Select existing nonoverlapping concrete-only groups. Material parameters and operation times are independently reviewed inputs. No model assignments.";
    }
    private static DataGridView Grid(bool readOnly)=>new(){Dock=DockStyle.Fill,ReadOnly=readOnly,AllowUserToAddRows=!readOnly,AllowUserToDeleteRows=!readOnly,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells};
    private static DataTable Table(string name,params string[] fields){var t=new DataTable(name);foreach(var key in fields)t.Columns.Add(key);return t;}
    private static string Cell(DataRow row,string key)=>row.IsNull(key)?"":row[key].ToString()!.Trim();
    private static double? Optional(DataRow r,string key){string s=Cell(r,key);if(s.Length==0)return null;if(!double.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out var d)||!double.IsFinite(d))throw new InvalidDataException("Invalid "+key);return d;}
    private static double Number(DataRow r,string key)=>Optional(r,key)??throw new InvalidDataException("Missing "+key);
    private static int Integer(DataRow r,string key){double n=Number(r,key);if(n!=Math.Truncate(n)||n<1||n>int.MaxValue)throw new InvalidDataException("Invalid integer "+key);return (int)n;}
    private static bool Flag(DataRow r,string key)=>Cell(r,key).ToLowerInvariant() switch{"yes" or "true"=>true,"no" or "false"=>false,_=>throw new InvalidDataException("Explicit Yes/No required: "+key)};
    private static void Check(int code,string scope){if(code!=0)throw new InvalidDataException(scope+" (ETABS "+code+")");}
    private void ClearPlan(){_plan=null;_mapped.DataSource=null;_pairRead.DataSource=null;_result.DataSource=null;_export.Enabled=_schedule.Enabled=_applyElastic.Enabled=false;}
    private void Guard(Action action){try{UseWaitCursor=true;action();}catch(Exception ex){ClearPlan();_status.Text="NOT CHECKED: "+ex.Message;}finally{UseWaitCursor=false;}}
    private string EffectiveMaterial(int type,string id,ref bool? emptyFrame)
    {
        string material="",prop="",overwrite=MaterialOverrideEvidence.Sentinel;
        int rc;
        if(type==2)
        {
            string auto="";Check(_model.FrameObj.GetSection(id,ref prop,ref auto),"Read frame section "+id);
            if(string.IsNullOrWhiteSpace(prop)||!string.IsNullOrWhiteSpace(auto)&&!auto.Equals("None",StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Unresolved/auto-select frame "+id);
            Check(_model.PropFrame.GetMaterial(prop,ref material),"Read frame section material "+id);
            rc=_model.FrameObj.GetMaterialOverwrite(id,ref overwrite);
            if(rc==1&&overwrite==MaterialOverrideEvidence.Sentinel&&emptyFrame==null)emptyFrame=MaterialOverrideEvidence.NativeEmptyFrameTable(_model);
        }
        else if(type==5)
        {
            bool opening=false;Check(_model.AreaObj.GetOpening(id,ref opening),"Read opening "+id);
            if(opening)throw new InvalidDataException("Stage group contains opening "+id);
            eAreaDesignOrientation kind=default;Check(_model.AreaObj.GetDesignOrientation(id,ref kind),"Read area type "+id);
            Check(_model.AreaObj.GetProperty(id,ref prop),"Read shell property "+id);
            string notes="",guid="";int color=0;double thickness=0;eShellType shell=default;
            if(kind==eAreaDesignOrientation.Wall)
            {eWallPropType wall=default;Check(_model.PropArea.GetWall(prop,ref wall,ref shell,ref material,ref thickness,ref color,ref notes,ref guid),"Read wall material "+id);}
            else if(kind==eAreaDesignOrientation.Floor)
            {eSlabType slab=default;Check(_model.PropArea.GetSlab(prop,ref slab,ref shell,ref material,ref thickness,ref color,ref notes,ref guid),"Read slab material "+id);}
            else throw new InvalidDataException("Unsupported shell orientation "+id);
            if(shell is not(eShellType.ShellThin or eShellType.ShellThick or eShellType.Membrane))throw new InvalidDataException("Unsupported shell formulation "+id);
            rc=_model.AreaObj.GetMaterialOverwrite(id,ref overwrite);
        }
        else throw new InvalidDataException("Only frame and area group memberships supported.");
        if(!MaterialOverrideEvidence.Resolve(rc,overwrite,type==2,emptyFrame==true,out string actual,out _))
            throw new InvalidDataException("Unresolved material overwrite "+id);
        if(!actual.Equals("None",StringComparison.OrdinalIgnoreCase))material=actual;
        eMatType mt=default;int symmetry=0;
        Check(_model.PropMaterial.GetTypeOAPI(material,ref mt,ref symmetry),"Read material type "+material);
        if(mt!=eMatType.Concrete)throw new InvalidDataException("Nonconcrete or unverified material "+material);
        return material;
    }
    private (ReportSource Source,Group[] Groups,HashSet<string> Patterns,HashSet<string> Cases) ReadScope()
    {
        var source=ReportSource.Read(_model);
        if(source.DiskSha256.Length!=64)throw new InvalidDataException("Save exact model before stage planning.");
        var selected=_names.Text.Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        if(selected.Length==0||selected.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=selected.Length||selected.Any(s=>s.Equals("ALL",StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Select explicit concrete group names, not ALL.");
        int n=0;string[] names=[];
        Check(_model.GroupDef.GetNameList(ref n,ref names),"Read available group names");
        if(n<1||names?.Length!=n||names.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=n||selected.Any(g=>!names.Contains(g,StringComparer.Ordinal)))throw new InvalidDataException("Missing or ambiguous exact named groups.");
        var groups=new List<Group>();bool? empty=null;
        foreach(var name in selected)
        {
            int[] types=[];string[] ids=[];
            Check(_model.GroupDef.GetAssignments(name,ref n,ref types,ref ids),"Read exact group assignments "+name);
            if(n<1||types?.Length!=n||ids?.Length!=n)throw new InvalidDataException("Incomplete group roster "+name);
            var members=Enumerable.Range(0,n).Select(i=>new Member(types![i]==2?"Frame":types[i]==5?"Area":"Unsupported",ids![i],EffectiveMaterial(types[i],ids[i],ref empty))).ToArray();
            groups.Add(new(name,members));
        }
        if(groups.SelectMany(g=>g.Members).Select(m=>m.Type+":"+m.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=groups.Sum(g=>g.Members.Length))
            throw new InvalidDataException("Selected activation groups overlap; split into independent groups.");
        string[] pats=[],cases=[],combos=[];
        Check(_model.LoadPatterns.GetNameList(ref n,ref pats),"Read exact patterns");if(n<1||pats?.Length!=n||pats.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=n)throw new InvalidDataException("Invalid load pattern roster.");
        Check(_model.LoadCases.GetNameList(ref n,ref cases),"Read exact case names");if(n<0||n>0&&cases?.Length!=n)throw new InvalidDataException("Invalid case roster.");if(n==0)cases=[];
        Check(_model.RespCombo.GetNameList(ref n,ref combos),"Read exact combination names");if(n<0||n>0&&combos?.Length!=n)throw new InvalidDataException("Invalid combination roster.");if(n==0)combos=[];
        if(source!=ReportSource.Read(_model))throw new InvalidDataException("Model source changed during group capture.");
        return (source,groups.ToArray(),pats.ToHashSet(StringComparer.Ordinal),cases.Concat(combos).ToHashSet(StringComparer.OrdinalIgnoreCase));
    }
    private void ReadInventory()
    {
        _source=null;ClearPlan();var scope=ReadScope();
        _source=scope.Source;_groups=scope.Groups;_patterns=scope.Patterns;_existingCases=scope.Cases;
        var t=Table("Verified concrete groups","Group","Object type","Object ID","Effective material","Available load pattern");
        foreach(var g in _groups)foreach(var m in g.Members)t.Rows.Add(g.Name,m.Type,m.Id,m.Material,null);
        foreach(var p in _patterns.Order())t.Rows.Add(null,null,null,null,p);
        _inventory.DataSource=t;
        _materials.Rows.Clear();
        _materials.Columns["Material"]!.ReadOnly=false;
        foreach(var m in _groups.SelectMany(g=>g.Members).Select(m=>m.Material).Distinct().Order())_materials.Rows.Add(m,null,null,null,"CEB-FIP 2010");
        _materials.Columns["Material"]!.ReadOnly=true;
        _review.Checked=false;_tabs.SelectedIndex=0;
        _status.Text=$"{_groups.Length} nonoverlapping concrete groups. Fill reviewed material properties, stages and explicit load operations; no self-weight is implied.";
    }
    private void ReadRaw()
    {
        var table=Table("Observed material table fields","Table","Source row","Field","Observed value");
        foreach(string key in new[]{"Material Properties - Concrete Data","Material Properties - Time Dependence - CEB-FIP 2010"})
        {
            try{var data=ModelTablesTab.Read(_model,key);int index=0;foreach(DataRow r in data.Rows){index++;foreach(DataColumn c in data.Columns)if(!r.IsNull(c))table.Rows.Add(key,index.ToString(CultureInfo.InvariantCulture),c.ColumnName,r[c].ToString());}}
            catch(Exception ex){table.Rows.Add(key,null,"NOT CHECKED",ex.Message);}
        }
        _raw.DataSource=table;_tabs.SelectedIndex=5;
    }
    private void BuildPlan()
    {
        ClearPlan();
        if(!_materialGrid.EndEdit()||!_stageGrid.EndEdit()||!_opGrid.EndEdit()||_invalid||!_review.Checked||_source==null)
            throw new InvalidDataException("Read exact source and review all current inputs first.");
        var scope=ReadScope();
        string Fingerprint(Group[] g)=>System.Text.Json.JsonSerializer.Serialize(g.OrderBy(x=>x.Name).Select(x=>new{x.Name,Members=x.Members.OrderBy(m=>m.Type).ThenBy(m=>m.Id)}));
        if(scope.Source!=_source||Fingerprint(scope.Groups)!=Fingerprint(_groups)||!scope.Patterns.SetEquals(_patterns)||!scope.Cases.SetEquals(_existingCases))
            throw new InvalidDataException("Source groups/materials/patterns/cases changed; reload.");
        var materials=_materials.AsEnumerable().Select(r=>new Material(Cell(r,"Material"),Number(r,"Strength MPa"),Number(r,"E28 MPa"),Cell(r,"Strength basis (cube/cylinder)"),Cell(r,"Time model"),Cell(r,"Cement"),
            Number(r,"RH %"),Number(r,"h0 mm"),Number(r,"Creep factor"),Number(r,"Shrink factor"),Number(r,"Drying start age d"),Number(r,"Minimum load age d"),Flag(r,"Strength gain (Yes/No)"),Cell(r,"Evidence"))).ToArray();
        var stages=_stages.AsEnumerable().Select(r=>new Stage(Integer(r,"Number"),Cell(r,"Label"),Number(r,"Duration days"),Flag(r,"Output (Yes/No)"))).ToArray();
        var ops=_operations.AsEnumerable().Select(r=>new Operation(Integer(r,"Stage"),Integer(r,"Sequence"),Cell(r,"Operation (Add/Load/Remove/Wait)"),Cell(r,"Group"),Cell(r,"Pattern"),Optional(r,"Increment factor"),Optional(r,"Cast day (Add only)"),Cell(r,"Evidence"))).ToArray();
        _plan=Build(new Basis(scope.Source.Path,scope.Source.Units,scope.Source.DiskSha256,_elastic.Text.Trim(),_timed.Text.Trim(),_basis.Text.Trim(),DateTimeOffset.UtcNow.ToString("O")),
            materials,scope.Groups,stages,ops,scope.Cases,scope.Patterns);
        _result.DataSource=Register(_plan);_mapped.DataSource=StagedAssignmentEvidence.PlanMapping(_plan);_tabs.SelectedIndex=4;_export.Enabled=_schedule.Enabled=_applyElastic.Enabled=true;
        _status.Text="Paired plan ready for export. Guarded fresh elastic case authoring available; timed case/material mapping, native runtime, analysis and compliance NOT CHECKED.";
    }
    private void ApplyElastic()
    {
        var plan=_plan??throw new InvalidDataException("Review exact current plan first.");
        var scope=ReadScope();var stamp=scope.Source;
        if(stamp!=_source||stamp.Locked||!scope.Cases.SetEquals(_existingCases)||!scope.Patterns.SetEquals(_patterns))throw new InvalidDataException("Open a separately saved disposable EDB, unlock it yourself and rebuild the reviewed plan. Original case/pattern roster must also match preview. No automatic unlock.");
        using var original=new OpenFileDialog{Filter="Original ETABS model (*.edb)|*.edb",Title="Select original model to preserve (NOT the current disposable working copy)",CheckFileExists=true};
        if(original.ShowDialog(this)!=DialogResult.OK)return;
        using var backup=new SaveFileDialog{Filter="New backup EDB (*.edb)|*.edb",Title="Select new unused backup of current disposable EDB",FileName="staged-elastic-before.edb",OverwritePrompt=false};
        if(backup.ShowDialog(this)!=DialogResult.OK)return;
        if(File.Exists(backup.FileName))throw new InvalidDataException("Use an unused backup path, not overwrite.");
        var delta=MessageBox.Show(this,"Include reviewed P-Delta effects in this new elastic staged case? Yes = P-Delta, No = none, Cancel = abort.","Reviewed geometric nonlinearity",MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question);
        if(delta==DialogResult.Cancel)return;
        int geom=delta==DialogResult.Yes?1:0;
        if(MessageBox.Show(this,$"Create ONLY fresh elastic case {plan.Basis.ElasticCase} in saved, unlocked disposable working copy?\n{stamp.Path}\nSHA256 {stamp.DiskSha256}\nOriginal model: {original.FileName}\nNew backup: {backup.FileName}\nExact plan digest {plan.OperationDigest}\nConfirm there are no unsaved edits and that existing concrete elastic properties have been independently reviewed in ETABS. No material properties will be edited, no timed case, save, unlock or analysis. On failure only the single new case may be removed if exact source and original case roster are retained; otherwise stop and restore backup manually. Native runtime NOT CHECKED.","Approve bounded elastic case creation",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        StagedElasticApplyWorkflow.State State()
        {
            var r=ReadScope();return new(r.Source.Path,r.Source.Units,r.Source.DiskSha256,r.Source.Locked,r.Groups,r.Patterns.Order(StringComparer.Ordinal).ToArray(),r.Cases.Order(StringComparer.Ordinal).ToArray());
        }
        var before=State();
        var receipt=StagedElasticApplyWorkflow.Apply(new StagedElasticNativePort(_model,stamp,State),new(plan,before,original.FileName,backup.FileName,geom,true,true));
        var t=StagedAssignmentEvidence.Table("Created elastic staged case — verified definition readback only");
        t.Rows.Add(receipt.CaseName,null,null,null,null,null,null,null,null,null,null,null,null,"Saved working copy "+stamp.Path+" | pre-write SHA "+stamp.DiskSha256+" | backup "+backup.FileName+" SHA "+receipt.BackupHash+" | preserved original "+original.FileName+" SHA "+receipt.OriginalHash+" | mapped stages digest "+receipt.StagedDigest);
        t.Rows.Add(receipt.CaseName,null,null,null,null,null,null,null,null,null,null,null,null,"Actual controls "+System.Text.Json.JsonSerializer.Serialize(receipt.Readback.Options));
        foreach(var stage in receipt.Readback.Stages){t.Rows.Add(receipt.CaseName,stage.Number,stage.Duration,stage.Output,stage.OutputName,stage.Comment,null,null,null,null,null,null,null,"Native definition fields");foreach(var o in stage.Operations)t.Rows.Add(receipt.CaseName,stage.Number,null,null,null,null,o.Code,o.ObjectType,o.ObjectName,o.Age,o.LoadType,o.LoadName,o.Factor,"Native operation fields");}
        t.Rows.Add(null,null,null,null,null,null,null,null,null,null,null,null,null,"No native material changes, timed case, save or solver run; current in-memory changes are not saved. Review property and solver settings before use. Engineering compliance NOT CHECKED.");
        _review.Checked=false;ClearPlan();_created.DataSource=t;_receipt.Enabled=true;_tabs.SelectedIndex=8;_status.Text="New elastic case definition read back, unsaved disposable model only. Timed case and material assignment still held; no analysis or engineering approval.";
    }
}
