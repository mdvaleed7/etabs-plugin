using System.Data;
using System.Globalization;
using ETABSv1;

namespace CSiNET8PluginExample1;

internal static class ModelWriteGuard
{
    internal static void Check(int code,string operation)
    {
        if(code!=0)throw new InvalidOperationException($"{operation} failed (ETABS {code}).");
    }
    internal static void Require(bool ok,string message)
    {
        if(!ok)throw new InvalidOperationException(message);
    }
    internal static void Model(cSapModel model,ReportSource source)
    {
        Require(Path.IsPathFullyQualified(source.Path)&&!model.GetModelIsLocked()&&
            ReportSource.ModelFile(model)==source.Path&&model.GetPresentUnits().ToString()==source.Units,
            "Use the same saved, unlocked model and display units as the preview.");
    }
    internal static HashSet<string> Names(cSapModel model)
    {
        int n=0;string[] names=[];var set=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(int code)
        {
            Check(code,"List names");Require(n>=0&&(n==0||names.Length==n),"Incomplete name list.");
            if(n>0)set.UnionWith(names);
        }
        Add(model.LoadPatterns.GetNameList(ref n,ref names));
        Add(model.LoadCases.GetNameList(ref n,ref names));
        Add(model.RespCombo.GetNameList(ref n,ref names));
        return set;
    }
    internal static bool Near(double a,double b)=>double.IsFinite(a)&&double.IsFinite(b)&&
        Math.Abs(a-b)<=1e-8*Math.Max(1,Math.Abs(b));
}

internal sealed class SeismicWriteForm : Form
{
    private readonly cSapModel model;
    private readonly DataGridView input=new(){Dock=DockStyle.Fill,AllowUserToAddRows=false,AllowUserToDeleteRows=false,
        AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells,RowHeadersVisible=false};
    private readonly DataGridView output=new(){Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,
        AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells,RowHeadersVisible=false};
    private readonly ComboBox zone=Choice<SeismicZone>(),soil=Choice<SiteClass>(),importance=Choice<ImportanceFactor>();
    private readonly NumericUpDown r=Number(5,.1m,100),tx=Number(1,.001m,100),ty=Number(1,.001m,100);
    private readonly TextBox prefix=new(){Text="EQ_REVIEW_",Width=130};
    private readonly CheckBox reviewed=new(){Text="Reviewed weights, diaphragms, centres, periods and code applicability",AutoSize=true,Margin=new(6,7,8,2)};
    private readonly Button apply=new(){Text="Apply Seismic Patterns & Cases to ETABS…",AutoSize=true,MinimumSize=new Size(240,32),Enabled=false,Font=new Font("Segoe UI",9f,FontStyle.Bold)};
    private readonly Label status=new(){Dock=DockStyle.Bottom,Height=46,TextAlign=ContentAlignment.MiddleLeft};
    private SeismicConstructionPlans.Action[]? plan;
    private SeismicConstructionPlans.Floor[] floors=[];
    /// <summary>Per receiving joint: its floor diaphragm and place in metres. SemiRigid decides how the forces are written.</summary>
    internal sealed record Spot(string Diaphragm,double X,double Y,bool SemiRigid);
    private readonly Dictionary<string,Spot> spots=[];
    private ReportSource? source;
    private string stem="";
    private static ComboBox Choice<T>() where T:struct,Enum
    {
        var c=new ComboBox{Width=135,DropDownStyle=ComboBoxStyle.DropDownList};c.Items.AddRange(Enum.GetNames<T>());c.SelectedIndex=0;return c;
    }
    private static NumericUpDown Number(decimal v,decimal min,decimal max)=>new(){Value=v,Minimum=min,Maximum=max,DecimalPlaces=3,Width=76};
    internal SeismicWriteForm(cSapModel model)
    {
        this.model=model;Text="Equivalent static seismic generation";Size=new(1180,720);MinimumSize=new(900,550);
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Padding=new(8)};
        void Field(string title,Control c){bar.Controls.Add(new Label{Text=title,AutoSize=true,Margin=new(6,8,2,0)});bar.Controls.Add(c);}
        Field("Zone",zone);Field("Soil",soil);Field("Importance",importance);Field("R",r);Field("Tx (s)",tx);Field("Ty (s)",ty);
        Field("New prefix",prefix);var preview=new Button{Text="Preview forces",AutoSize=true};
        bar.Controls.Add(preview);
        var bottom=new FlowLayoutPanel{Dock=DockStyle.Bottom,AutoSize=true,Padding=new(8,6,8,6)};
        var closeBtn=new Button{Text="Close",AutoSize=true,MinimumSize=new Size(80,32)};closeBtn.Click+=(_,_)=>Close();
        bottom.Controls.AddRange([reviewed,apply,closeBtn]);
        var tabs=new TabControl{Dock=DockStyle.Fill};var a=new TabPage("Floor inputs");a.Controls.Add(input);
        var b=new TabPage("Force and moment preview");b.Controls.Add(output);tabs.TabPages.AddRange([a,b]);
        Controls.AddRange([tabs,status,bar,bottom]);
        status.Text="Enter reviewed floor weights, global centres and widths in metres, and one receiving joint per floor. No model edits during preview.";
        foreach(var h in new[]{"Story","Height above base (m)","Weight (kN)","CM X (m)","CM Y (m)","CR X (m)","CR Y (m)","Width X (m)","Width Y (m)","Joint ID"})
            input.Columns.Add(h,h);
        input.Columns[0].ReadOnly=input.Columns[1].ReadOnly=true;
        void Reset(){plan=null;source=null;output.DataSource=null;output.Rows.Clear();apply.Enabled=false;reviewed.Checked=false;}
        input.CellValueChanged+=(_,_)=>Reset();input.CellBeginEdit+=(_,_)=>Reset();
        foreach(var c in new Control[]{zone,soil,importance,r,tx,ty,prefix})c.TextChanged+=(_,_)=>Reset();
        reviewed.CheckedChanged+=(_,_)=>apply.Enabled=reviewed.Checked&&plan!=null;
        Shown+=(_,_)=>Run(()=>
        {
            var display=model.GetPresentUnits();var u=GravityUnits.From(display);
            var stories=GravityInventory.Floors(model).OrderBy(f=>f.ElevationM).ToArray();double h=0;
            ModelWriteGuard.Check(model.Story.GetHeight(stories[0].Name,ref h),"Read base storey height");
            double baseM=stories[0].ElevationM-h*u.Metres;
            foreach(var f in stories)input.Rows.Add(f.Name,f.ElevationM-baseM);
            ModelWriteGuard.Require(display==model.GetPresentUnits(),"Display units changed.");
        });
        preview.Click+=(_,_)=>Run(()=>
        {
            input.EndEdit();Reset();source=ReportSource.Read(model);ModelWriteGuard.Model(model,source);
            double D(DataGridViewRow row,int col)=>double.TryParse(row.Cells[col].Value?.ToString(),NumberStyles.Float,CultureInfo.InvariantCulture,out var x)&&double.IsFinite(x)
                ?x:throw new InvalidDataException($"Enter {input.Columns[col].HeaderText} for {row.Cells[0].Value}.");
            floors=input.Rows.Cast<DataGridViewRow>().Select(row=>new SeismicConstructionPlans.Floor(
                (string)row.Cells[0].Value,D(row,1),D(row,2),D(row,3),D(row,4),D(row,5),D(row,6),D(row,7),D(row,8),
                row.Cells[9].Value?.ToString()?.Trim()??"")).ToArray();
            var cfg=new BuildingConfig{Zone=Enum.Parse<SeismicZone>(zone.Text),SoilType=Enum.Parse<SiteClass>(soil.Text),
                Importance=Enum.Parse<ImportanceFactor>(importance.Text),R=(double)r.Value};
            double w=floors.Sum(f=>f.Weight),min=SeismicHelper.MinimumBaseShearRatio(cfg.Zone);
            double vx=w*Math.Max(min,SetupReviewMath.HorizontalCoefficient(cfg,(double)tx.Value));
            double vy=w*Math.Max(min,SetupReviewMath.HorizontalCoefficient(cfg,(double)ty.Value));
            stem=prefix.Text.Trim();plan=Build(vx,vy,stem);
            var t=new DataTable("Equivalent static seismic forces");foreach(string c in new[]{"Pattern","Story","Joint","Fx kN","Fy kN","Mz kNm"})t.Columns.Add(c);
            foreach(var p in plan)t.Rows.Add(p.Pattern,p.Story,p.Joint,p.Fx,p.Fy,p.Mz);
            output.DataSource=t;tabs.SelectedIndex=1;
            status.Text=$"Vx={vx:G8} kN, Vy={vy:G8} kN. Four positive-direction cases, two eccentricity branches each. Review before writing."+
                (spots.Values.Any(s=>s.SemiRigid)?" Semi-rigid floors: written as ETABS seismic User Loads, which spread each force over the floor. Take the centres of rigidity from a copy with rigid floors; ETABS gives none for semi-rigid ones.":"");
            ModelWriteGuard.Require(source==ReportSource.Read(model),"Model changed during preview.");
        });
        apply.Click+=(_,_)=>Run(()=>
        {
            var p=plan??throw new InvalidOperationException("Preview first.");var s=source??throw new InvalidOperationException("Preview first.");
            ModelWriteGuard.Model(model,s);ModelWriteGuard.Require(s==ReportSource.Read(model),"Saved model changed. Preview again.");
            // Recompute using the previewed forces and current joint coordinates before writing.
            double vx=p.Where(a=>a.Pattern==stem+"X1").Sum(a=>a.Fx),vy=p.Where(a=>a.Pattern==stem+"Y1").Sum(a=>a.Fy);
            ModelWriteGuard.Require(p.SequenceEqual(Build(vx,vy,stem)),"Joint geometry changed. Preview again.");
            var names=ModelWriteGuard.Names(model);string[] patterns=p.Select(a=>a.Pattern).Distinct().ToArray();
            ModelWriteGuard.Require(patterns.All(n=>!names.Contains(n)),"A target name already exists.");
            if(MessageBox.Show(this,"Create four quake patterns, linear cases and storey forces/moments? Review diaphragm assumptions and load paths. Partial edits can remain on failure. No analysis or save will run.",
                Text,MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            apply.Enabled=false;plan=null;reviewed.Checked=false;
            SeismicForceWriter.Apply(model,s,p,patterns,spots.Values.Any(q=>q.SemiRigid)?spots:null);
            status.Text="Assignments read back. Review and analyse the model in ETABS.";
        });
        UiTheme.Apply(this);
    }
    private SeismicConstructionPlans.Action[] Build(double vx,double vy,string name)
    {
        var units=GravityUnits.From(model.GetPresentUnits());
        var byStory=GravityInventory.Floors(model).ToDictionary(f=>f.Name);
        var jointStory=floors.ToLookup(f=>f.Joint,f=>f.Story,StringComparer.Ordinal); // StaticForces reports blank or repeated joints
        spots.Clear();
        return SeismicConstructionPlans.StaticForces(floors,vx,vy,name,id=>
        {
            string story=jointStory[id].Single();int n=0;string[] ids=[];
            ModelWriteGuard.Check(model.PointObj.GetNameListOnStory(story,ref n,ref ids),"List floor joints");
            double x=0,y=0,z=0;ModelWriteGuard.Check(model.PointObj.GetCoordCartesian(id,ref x,ref y,ref z,"Global"),"Read joint");
            ModelWriteGuard.Require(ids.Length==n&&ids.Contains(id)&&byStory.TryGetValue(story,out var f)&&
                Math.Abs(z*units.Metres-f.ElevationM)<=.001,"Receiving joint is not on its specified floor.");
            int count=0;string[] areas=[];
            ModelWriteGuard.Check(model.AreaObj.GetNameListOnStory(story,ref count,ref areas),"List floor areas");
            ModelWriteGuard.Require(areas.Length==count,"Incomplete floor areas.");
            var diaphragms=new HashSet<string>(StringComparer.OrdinalIgnoreCase);bool bounds=false;
            foreach(string area in areas)
            {
                eAreaDesignOrientation type=default;bool opening=false;string diaphragm="";
                ModelWriteGuard.Check(model.AreaObj.GetDesignOrientation(area,ref type),"Read area orientation");
                if(type!=eAreaDesignOrientation.Floor)continue;
                ModelWriteGuard.Check(model.AreaObj.GetOpening(area,ref opening),"Read floor opening");if(opening)continue;
                ModelWriteGuard.Check(model.AreaObj.GetDiaphragm(area,ref diaphragm),"Read floor diaphragm");
                ModelWriteGuard.Require(!string.IsNullOrWhiteSpace(diaphragm)&&!diaphragm.Equals("None",StringComparison.OrdinalIgnoreCase),
                    "Every floor area must have the same diaphragm.");
                diaphragms.Add(diaphragm);int np=0;string[] pts=[];
                ModelWriteGuard.Check(model.AreaObj.GetPoints(area,ref np,ref pts),"Read floor joints");
                ModelWriteGuard.Require(np==pts.Length,"Incomplete floor joints.");bounds|=pts.Contains(id);
            }
            ModelWriteGuard.Require(diaphragms.Count==1,"Only one diaphragm per storey is supported.");
            string expected=diaphragms.Single(),assigned="";bool semi=false; eDiaphragmOption option=default;
            ModelWriteGuard.Check(model.Diaphragm.GetDiaphragm(expected,ref semi),"Read diaphragm type");
            ModelWriteGuard.Check(model.PointObj.GetDiaphragm(id,ref option,ref assigned),"Read joint diaphragm");
            ModelWriteGuard.Require(option==eDiaphragmOption.DefinedDiaphragm&&assigned.Equals(expected,StringComparison.OrdinalIgnoreCase)||
                option==eDiaphragmOption.FromShellObject&&bounds,"The receiving joint must belong to the floor's diaphragm.");
            spots[id]=new(expected,x*units.Metres,y*units.Metres,semi);
            return(x*units.Metres,y*units.Metres);
        });
    }
    private void Run(Action action)
    {
        try{UseWaitCursor=true;action();}
        catch(Exception ex){plan=null;apply.Enabled=false;status.Text=ex.Message;MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
        finally{UseWaitCursor=false;}
    }
}

internal static class SeismicForceWriter
{
    internal static void Apply(cSapModel model,ReportSource source,SeismicConstructionPlans.Action[] plan,string[] patterns,Dictionary<string,SeismicWriteForm.Spot>? spots=null)
    {
        var u=GravityUnits.From(model.GetPresentUnits());int completed=0;
        try
        {
            foreach(string name in patterns)
            {
                ModelWriteGuard.Model(model,source);
                ModelWriteGuard.Require(!ModelWriteGuard.Names(model).Contains(name),"Target name already exists.");
                ModelWriteGuard.Check(model.LoadPatterns.Add(name,eLoadPatternType.Quake,0,true),"Create quake pattern");
                string autoCode="";
                ModelWriteGuard.Check(model.LoadPatterns.GetAutoSeismicCode(name,ref autoCode),"Read auto seismic code");
                ModelWriteGuard.Require(string.IsNullOrWhiteSpace(autoCode)||autoCode.Equals("None",StringComparison.OrdinalIgnoreCase),
                    "The new pattern has an automatic seismic definition. Inspect the partial edit before assigning explicit loads.");
                eLoadPatternType type=default;double self=double.NaN;int n=0;string[] types=[],loads=[];double[] factors=[];
                ModelWriteGuard.Require(model.LoadPatterns.GetLoadType(name,ref type)==0&&type==eLoadPatternType.Quake&&
                    model.LoadPatterns.GetSelfWTMultiplier(name,ref self)==0&&self==0&&
                    model.LoadCases.StaticLinear.GetLoads(name,ref n,ref types,ref loads,ref factors)==0&&n==1&&
                    types.Length==1&&loads.Length==1&&factors.Length==1&&types[0]=="Load"&&loads[0]==name&&factors[0]==1,"Case readback failed.");
                foreach(var a in plan.Where(a=>spots==null&&a.Pattern==name))
                {
                    ModelWriteGuard.Model(model,source);
                    double[] vector=[a.Fx/u.Kilonewtons,a.Fy/u.Kilonewtons,0,0,0,a.Mz/(u.Kilonewtons*u.Metres)];
                    ModelWriteGuard.Check(model.PointObj.SetLoadForce(a.Joint,name,ref vector,false,"Global",eItemType.Objects),"Assign joint force");
                    string[] pts=[],pats=[],systems=[];int[] steps=[];double[] x=[],y=[],z=[],mx=[],my=[],mz=[];
                    ModelWriteGuard.Check(model.PointObj.GetLoadForce(a.Joint,ref n,ref pts,ref pats,ref steps,ref systems,
                        ref x,ref y,ref z,ref mx,ref my,ref mz,eItemType.Objects),"Read joint force");
                    ModelWriteGuard.Require(n>0&&new Array[]{pts,pats,systems,x,y,z,mx,my,mz}.All(v=>v.Length==n)&&
                        pats.Count(p=>p==name)==1,"Incomplete force readback.");
                    int i=Array.IndexOf(pats,name);
                    ModelWriteGuard.Require(pts[i]==a.Joint&&systems[i].Equals("Global",StringComparison.OrdinalIgnoreCase)&&
                        new[]{x[i],y[i],z[i],mx[i],my[i],mz[i]}.Zip(vector,ModelWriteGuard.Near).All(v=>v),"Force readback mismatch.");
                    completed++;
                }
            }
            if(spots!=null){ModelWriteGuard.Model(model,source);completed=UserLoads(model,plan,patterns,spots,u);}
        }
        catch(Exception ex){throw new InvalidOperationException($"Stopped after {completed} verified loads. Inspect partial ETABS edits. {ex.Message}",ex);}
    }
    private const string UserKey="Load Pattern Definitions - Auto Seismic - User Loads";
    /// <summary>A force on one joint would strain a semi-rigid floor locally. ETABS spreads User Loads over the diaphragm.</summary>
    private static int UserLoads(cSapModel model,SeismicConstructionPlans.Action[] plan,string[] patterns,Dictionary<string,SeismicWriteForm.Spot> spots,GravityUnits u)
    {
        var table=EccentricityWriteForm.ReadTable(model,UserKey,true);
        ModelWriteGuard.Require(new[]{"Name","NumberSets","SetNumber","LoadAtCM","Story","Diaphragm","Fx","Fy","Mz","X","Y"}.All(table.Fields.Contains),"ETABS changed its table of seismic User Loads.");
        double[] Values(SeismicConstructionPlans.Action a)=>[a.Fx/u.Kilonewtons,a.Fy/u.Kilonewtons,a.Mz/(u.Kilonewtons*u.Metres),spots[a.Joint].X/u.Metres,spots[a.Joint].Y/u.Metres];
        string[] numbers=["Fx","Fy","Mz","X","Y"];
        plan=plan.GroupBy(a=>a.Pattern).SelectMany(g=>g).ToArray(); // the set is described on the first row of each pattern; repeating that starts the pattern again
        var rows=plan.Select((a,i)=>
        {
            bool first=i==0||plan[i-1].Pattern!=a.Pattern;
            var d=new Dictionary<string,string>{["Name"]=a.Pattern,["NumberSets"]=first?"1":"",["SetNumber"]="1",["LoadAtCM"]=first?"No":"",["Story"]=a.Story,["Diaphragm"]=spots[a.Joint].Diaphragm};
            foreach(var (f,v) in numbers.Zip(Values(a)))d[f]=v.ToString("R",CultureInfo.InvariantCulture);
            return table.Fields.Select(f=>d.GetValueOrDefault(f,"")).ToArray();
        });
        EccentricityWriteForm.Import(model,UserKey,table,[..table.Rows,..rows]);
        var back=EccentricityWriteForm.ReadTable(model,UserKey,true);int At(string f)=>Array.IndexOf(back.Fields,f);
        ModelWriteGuard.Require(back.Rows.Length==table.Rows.Length+plan.Length,"The seismic User Loads were not read back in full.");
        foreach(string name in patterns)
        {
            string code="";ModelWriteGuard.Check(model.LoadPatterns.GetAutoSeismicCode(name,ref code),"Read auto seismic code");
            ModelWriteGuard.Require(code=="User Loads",$"ETABS did not mark {name} as User Loads.");
        }
        foreach(var a in plan)
        {
            var row=back.Rows.Single(r=>r[At("Name")]==a.Pattern&&r[At("Story")]==a.Story);
            // ETABS returns table values with fewer digits than it holds.
            ModelWriteGuard.Require(row[At("Diaphragm")]==spots[a.Joint].Diaphragm&&numbers.Zip(Values(a)).All(p=>
                double.TryParse(row[At(p.First)],NumberStyles.Float,CultureInfo.InvariantCulture,out double v)&&Math.Abs(v-p.Second)<=Math.Max(1e-3,1e-4*Math.Abs(p.Second))),$"User Loads readback mismatch: {a.Pattern}, {a.Story}.");
        }
        return plan.Length;
    }
}
