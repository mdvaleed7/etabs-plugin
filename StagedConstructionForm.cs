using System.Globalization;
using ETABSv1;
using Stage=CSiNET8PluginExample1.SeismicConstructionPlans.Stage;

namespace CSiNET8PluginExample1;

internal sealed class StagedConstructionForm : Form
{
    private sealed record GroupPlan(string Name,(int Type,string Name)[] Members,bool Create);
    private readonly cSapModel model;
    private readonly DataGridView grid=new(){Dock=DockStyle.Fill,AllowUserToAddRows=false,AllowUserToDeleteRows=false,
        RowHeadersVisible=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill};
    private readonly TextBox prefix=new(){Text="STAGE_REVIEW",Width=130};
    private readonly TextBox loads=new(){Width=180,PlaceholderText="DEAD=1;SDL=1"};
    private readonly CheckBox existing=new(){Text="Use existing groups",AutoSize=true};
    private readonly CheckBox pDelta=new(){Text="Include P–Delta",AutoSize=true};
    private readonly CheckBox reviewed=new(){Text="Reviewed groups, loads, ages and time-dependent material settings",AutoSize=true,Margin=new(6,7,8,2)};
    private readonly Button apply=new(){Text="Apply Elastic & Timed Cases to ETABS…",AutoSize=true,MinimumSize=new Size(235,32),Enabled=false,Font=new Font("Segoe UI",9f,FontStyle.Bold)};
    private readonly Button view=new(){Text="Stage views…",AutoSize=true,Enabled=false};
    private readonly TextBox report=new(){Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Both,WordWrap=false};
    private readonly Label status=new(){Dock=DockStyle.Bottom,Height=42,TextAlign=ContentAlignment.MiddleLeft};
    private Stage[]? stages;
    private GroupPlan[] groups=[];
    private ReportSource? source;
    private string stem="";
    internal StagedConstructionForm(cSapModel model)
    {
        this.model=model;Text="Staged construction · case creation";Size=new(1150,730);MinimumSize=new(900,550);
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Padding=new(8)};
        void Field(string title,Control c){bar.Controls.Add(new Label{Text=title,AutoSize=true,Margin=new(6,8,2,0)});bar.Controls.Add(c);}
        Field("New case/group prefix",prefix);Field("Loads for each new floor",loads);bar.Controls.Add(existing);
        var seed=new Button{Text="Load storeys",AutoSize=true};var preview=new Button{Text="Preview stages",AutoSize=true};
        var generate=new Button{Text="Generate sequence…",AutoSize=true};
        var material=new Button{Text="Time materials…",AutoSize=true};var geometry=new Button{Text="Native geometry…",AutoSize=true};
        var combinations=new Button{Text="Design combinations…",AutoSize=true};
        material.Click+=(_,_)=>{using var f=new TimeMaterialForm(model);f.ShowDialog(this);};
        geometry.Click+=(_,_)=>{using var f=new StagedGeometryForm(model);f.ShowDialog(this);};
        combinations.Click+=(_,_)=>{using var f=new StagedCombinationForm(model);f.ShowDialog(this);};
        bar.Controls.AddRange([seed,generate,pDelta,preview,view,material,geometry,combinations]);
        var bottom=new FlowLayoutPanel{Dock=DockStyle.Bottom,AutoSize=true,Padding=new(8,6,8,6)};
        var closeBtn=new Button{Text="Close",AutoSize=true,MinimumSize=new Size(80,32)};closeBtn.Click+=(_,_)=>Close();
        bottom.Controls.AddRange([reviewed,apply,closeBtn]);
        var tabs=new TabControl{Dock=DockStyle.Fill};var p=new TabPage("Stage inputs");p.Controls.Add(grid);
        var q=new TabPage("Review groups and operations");q.Controls.Add(report);tabs.TabPages.AddRange([p,q]);
        Controls.AddRange([tabs,status,bar,bottom]);
        foreach(string c in new[]{"Storey","Group","Duration days","Age at add days","New group loads (name=factor;...)",
            "Earlier group loads (group|name=factor;...)","Objects (All / V / H)"})grid.Columns.Add(c,c);
        void Reset(){stages=null;source=null;groups=[];apply.Enabled=false;view.Enabled=false;reviewed.Checked=false;report.Clear();}
        grid.CellBeginEdit+=(_,_)=>Reset();grid.CellValueChanged+=(_,_)=>Reset();
        prefix.TextChanged+=(_,_)=>Reset();loads.TextChanged+=(_,_)=>Reset();existing.CheckedChanged+=(_,_)=>Reset();
        pDelta.CheckedChanged+=(_,_)=>Reset();
        reviewed.CheckedChanged+=(_,_)=>apply.Enabled=reviewed.Checked&&stages!=null;
        seed.Click+=(_,_)=>Run(()=>
        {
            Reset();grid.Rows.Clear();int i=0;
            foreach(var f in GravityInventory.Floors(model).OrderBy(f=>f.ElevationM))
                grid.Rows.Add(f.Name,$"{prefix.Text.Trim()}_G{++i:D2}",7,7,loads.Text.Trim(),"","All");
            status.Text="Illustrative 7-day durations and ages. Edit each row and review actual group membership.";
        });
        generate.Click+=(_,_)=>Run(()=>
        {
            using var dialog=new ConstructionSequenceDialog();
            if(dialog.ShowDialog(this)!=DialogResult.OK)return;
            var floors=GravityInventory.Floors(model).OrderBy(f=>f.ElevationM).Select(f=>f.Name).ToArray();
            var rows=ConstructionSequence.Build(floors,prefix.Text.Trim(),dialog.Settings);
            Reset();existing.Checked=false;grid.Rows.Clear();
            foreach(var r in rows)
                grid.Rows.Add(r.Story,r.Group,r.Duration,dialog.Settings.Age,r.Loads,
                    string.Join(";",r.Earlier.Select(l=>$"{l.Group}|{l.Pattern}={l.Factor.ToString("R",CultureInfo.InvariantCulture)}")),r.Part);
            status.Text="Generated illustrative timing. Review object classifications, loads and ages before preview.";
        });
        preview.Click+=(_,_)=>Run(()=>
        {
            grid.EndEdit();Reset();source=ReportSource.Read(model);ModelWriteGuard.Model(model,source);stem=prefix.Text.Trim();
            if(stem.Length==0||stem.Length>25||stem.Any(c=>!char.IsLetterOrDigit(c)&&c!='_'&&c!='-'))
                throw new InvalidDataException("Enter a short valid prefix.");
            stages=ReadStages();SeismicConstructionPlans.ValidateStages(stages);groups=ReadGroups(stages,!existing.Checked);
            CheckNames();
            report.Text=string.Join(Environment.NewLine,stages.Select((s,i)=>
                $"Stage {i+1}: {s.Group} | duration {s.Duration:G} d | age {s.Age:G} d | "+
                $"{groups[i].Members.Length} objects | "+string.Join(", ",s.Patterns.Zip(s.Factors,(n,f)=>$"{n}={f:G}"))+
                " | later loads "+string.Join(", ",(s.LaterLoads??[]).Select(l=>$"{l.Group}/{l.Pattern}={l.Factor:G}"))))+
                "\r\n\r\nCases: "+stem+"_EL and "+stem+"_TD. P–Delta "+(pDelta.Checked?"on":"off")+
                "; output at end of each stage. Material properties are not changed.\r\n"+
                string.Join("\r\n",groups.Select(g=>$"{g.Name}: "+string.Join(", ",g.Members.Select(m=>$"{m.Type}:{m.Name}"))));
            tabs.SelectedIndex=1;status.Text="Review each object and operation. Earlier-group loads apply at the start of the selected stage.";
            view.Enabled=true;
        });
        view.Click+=(_,_)=>Run(()=>
        {
            ModelWriteGuard.Require(stages!=null&&source==ReportSource.Read(model),"Preview the current stages again.");
            using var f=new StagedSequenceView(model,stages!,groups.Select(g=>(g.Name,g.Members)).ToArray());f.ShowDialog(this);
        });
        apply.Click+=(_,_)=>Run(()=>
        {
            var s=source??throw new InvalidOperationException("Preview first.");var recipe=stages??throw new InvalidOperationException("Preview first.");
            ModelWriteGuard.Model(model,s);ModelWriteGuard.Require(s==ReportSource.Read(model),"Model changed. Preview again.");
            var current=ReadGroups(recipe,!existing.Checked);
            ModelWriteGuard.Require(current.Length==groups.Length&&current.Zip(groups,(a,b)=>a.Name==b.Name&&a.Create==b.Create&&a.Members.SequenceEqual(b.Members)).All(x=>x),
                "Group membership changed. Preview again.");
            CheckNames();
            if(MessageBox.Show(this,"Create the reviewed groups and two staged cases? Partial edits can remain on failure. No material edits, unlock, analysis or save will run.",
                Text,MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            apply.Enabled=false;stages=null;reviewed.Checked=false;
            Write(s,recipe,current);status.Text="Staged cases and operations read back. Review time-dependent materials and run analysis in ETABS.";
        });
        UiTheme.Apply(this);
    }
    private Stage[] ReadStages()
    {
        return grid.Rows.Cast<DataGridViewRow>().Select(row=>
        {
            string S(int i)=>row.Cells[i].Value?.ToString()?.Trim()??"";
            double D(string v)=>double.TryParse(v,NumberStyles.Float,CultureInfo.InvariantCulture,out double d)&&double.IsFinite(d)
                ?d:throw new InvalidDataException("Enter finite stage numbers.");
            var terms=S(4).Split(';',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries)
                .Select(t=>t.Split('=',StringSplitOptions.TrimEntries)).ToArray();
            if(terms.Any(t=>t.Length!=2||t[0].Length==0))throw new InvalidDataException("Use pattern=factor;pattern=factor.");
            var later=S(5).Split(';',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries)
                .Select(t=>t.Split('=',StringSplitOptions.TrimEntries)).ToArray();
            if(later.Any(t=>t.Length!=2))throw new InvalidDataException("Use group|pattern=factor for earlier loads.");
            var late= later.Select(t=>
            {
                var pair=t[0].Split('|',StringSplitOptions.TrimEntries);
                if(pair.Length!=2||pair.Any(string.IsNullOrWhiteSpace))throw new InvalidDataException("Use group|pattern=factor for earlier loads.");
                return new SeismicConstructionPlans.StageLoad(pair[0],pair[1],D(t[1]));
            }).ToArray();
            return new Stage(S(1),D(S(2)),D(S(3)),terms.Select(t=>t[0]).ToArray(),terms.Select(t=>D(t[1])).ToArray(),late);
        }).ToArray();
    }
    private GroupPlan[] ReadGroups(Stage[] recipe,bool create)
    {
        int n=0;string[] names=[];
        ModelWriteGuard.Check(model.GroupDef.GetNameList(ref n,ref names),"List groups");
        ModelWriteGuard.Require(n==0||names.Length==n,"Incomplete group list.");
        var used=new HashSet<(int,string)>();
        var patterns=new HashSet<string>(StringComparer.OrdinalIgnoreCase);names=names??[];
        ModelWriteGuard.Check(model.LoadPatterns.GetNameList(ref n,ref names),"List load patterns");
        if(n>0)patterns.UnionWith(names);
        var result=new List<GroupPlan>();
        for(int i=0;i<recipe.Length;i++)
        {
            var s=recipe[i];ModelWriteGuard.Require(s.Patterns.All(patterns.Contains)&&
                (s.LaterLoads??[]).All(l=>patterns.Contains(l.Pattern)),"A load pattern does not exist.");
            if(s.Group.Length==0){result.Add(new("",[],false));continue;}
            (int,string)[] members;
            if(create)
            {
                string story=grid.Rows[i].Cells[0].Value?.ToString()?.Trim()??"";
                string part=grid.Rows[i].Cells[6].Value?.ToString()?.Trim().ToUpperInvariant()??"ALL";
                ModelWriteGuard.Require(story.Length>0&&part is "ALL" or "V" or "H","Enter a storey and All, V or H.");
                int nf=0,na=0;string[] frames=[],areas=[];
                ModelWriteGuard.Check(model.FrameObj.GetNameListOnStory(story,ref nf,ref frames),"List frames");
                ModelWriteGuard.Check(model.AreaObj.GetNameListOnStory(story,ref na,ref areas),"List areas");
                ModelWriteGuard.Require((nf==0||frames.Length==nf)&&(na==0||areas.Length==na),"Incomplete storey objects.");
                var list=new List<(int,string)>();
                foreach(string frame in frames.Take(nf))
                {
                    eFrameDesignOrientation orientation=default;
                    ModelWriteGuard.Check(model.FrameObj.GetDesignOrientation(frame,ref orientation),"Read frame orientation");
                    ModelWriteGuard.Require(part=="ALL"||orientation is eFrameDesignOrientation.Column or eFrameDesignOrientation.Beam,
                        "Split sequence encountered an unclassified frame. Use reviewed existing groups.");
                    if(part=="ALL"||part=="V"&&orientation==eFrameDesignOrientation.Column||
                        part=="H"&&orientation==eFrameDesignOrientation.Beam)list.Add((2,frame));
                }
                foreach(string area in areas.Take(na))
                {
                    bool opening=false;ModelWriteGuard.Check(model.AreaObj.GetOpening(area,ref opening),"Read opening");
                    if(opening)continue;
                    eAreaDesignOrientation orientation=default;
                    ModelWriteGuard.Check(model.AreaObj.GetDesignOrientation(area,ref orientation),"Read area orientation");
                    ModelWriteGuard.Require(part=="ALL"||orientation is eAreaDesignOrientation.Wall or eAreaDesignOrientation.Floor,
                        "Split sequence encountered an unclassified area. Use reviewed existing groups.");
                    if(part=="ALL"||part=="V"&&orientation==eAreaDesignOrientation.Wall||
                        part=="H"&&orientation==eAreaDesignOrientation.Floor)list.Add((5,area));
                }
                if(part is "ALL" or "H")
                {
                    int np=0;string[] points=[];
                    ModelWriteGuard.Check(model.PointObj.GetNameListOnStory(story,ref np,ref points),"List storey points");
                    ModelWriteGuard.Require(np==0||points.Length==np,"Incomplete storey points.");
                    list.AddRange(points.Take(np).Select(p=>(1,p)));
                }
                ModelWriteGuard.Require(part!="ALL"||list.Count>0,"No objects found on the selected storey.");
                members=list.ToArray();
            }
            else members=ReadGroup(s.Group);
            ModelWriteGuard.Require(members.Length>0&&members.All(m=>used.Add(m)),"Empty or overlapping stage groups.");
            result.Add(new(s.Group,members.OrderBy(m=>m.Item1).ThenBy(m=>m.Item2,StringComparer.Ordinal).ToArray(),create));
        }
        return result.ToArray();
    }
    private (int,string)[] ReadGroup(string group)
    {
        int n=0;int[] types=[];string[] names=[];
        ModelWriteGuard.Check(model.GroupDef.GetAssignments(group,ref n,ref types,ref names),"Read group "+group);
        ModelWriteGuard.Require(n>0&&types.Length==n&&names.Length==n,"Empty or incomplete group.");
        return types.Zip(names,(t,s)=>(t,s)).OrderBy(x=>x.t).ThenBy(x=>x.s,StringComparer.Ordinal).ToArray();
    }
    private void CheckNames()
    {
        var names=ModelWriteGuard.Names(model);ModelWriteGuard.Require(!names.Contains(stem+"_EL")&&!names.Contains(stem+"_TD"),"Case name already exists.");
        int n=0;string[] groups=[];
        ModelWriteGuard.Check(model.GroupDef.GetNameList(ref n,ref groups),"List groups");
        foreach(var g in this.groups.Where(g=>g.Name.Length>0))
            ModelWriteGuard.Require(g.Create?!groups.Take(n).Contains(g.Name,StringComparer.OrdinalIgnoreCase):groups.Take(n).Contains(g.Name,StringComparer.OrdinalIgnoreCase),
                $"Check group name {g.Name}.");
    }
    private void Write(ReportSource s,Stage[] recipe,GroupPlan[] roster)
    {
        try
        {
            foreach(var g in roster.Where(g=>g.Create))
            {
                ModelWriteGuard.Model(model,s);ModelWriteGuard.Check(model.GroupDef.SetGroup(g.Name),"Create group "+g.Name);
                foreach(var (type,name) in g.Members)
                    ModelWriteGuard.Check(type switch
                    {
                        1=>model.PointObj.SetGroupAssign(name,g.Name,false,eItemType.Objects),
                        2=>model.FrameObj.SetGroupAssign(name,g.Name,false,eItemType.Objects),
                        5=>model.AreaObj.SetGroupAssign(name,g.Name,false,eItemType.Objects),
                        _=>throw new InvalidDataException("Unsupported group member.")
                    },"Assign group member "+name);
                ModelWriteGuard.Require(ReadGroup(g.Name).SequenceEqual(g.Members),"Group readback mismatch.");
            }
            var api=model.LoadCases.StaticNonlinearStaged;
            foreach(bool timed in new[]{false,true})
            {
                string name=stem+(timed?"_TD":"_EL");ModelWriteGuard.Model(model,s);
                ModelWriteGuard.Check(api.SetCase(name),"Create "+name);
                ModelWriteGuard.Check(api.SetMaterialNonlinearity(name,timed),"Set time effects");
                ModelWriteGuard.Check(api.SetGeometricNonlinearity(name,pDelta.Checked?1:0),"Set geometric nonlinearity");
                ModelWriteGuard.Check(api.SetResultsSaved(name,1,1,1),"Save end-of-stage results");
                double[] durations=recipe.Select(x=>x.Duration).ToArray();bool[] outputs=recipe.Select(_=>true).ToArray();
                string[] labels=recipe.Select((x,i)=>$"Stage {i+1}").ToArray(),comments=recipe.Select(x=>x.Group).ToArray();
                ModelWriteGuard.Check(api.SetStageDefinitions_2(name,recipe.Length,ref durations,ref outputs,ref labels,ref comments),"Set stages");
                for(int i=0;i<recipe.Length;i++)
                {
                    var stage=recipe[i];var later=stage.LaterLoads??[];bool add=stage.Group.Length>0;
                    int[] op=[..(add?new[]{1}:Array.Empty<int>()),..stage.Patterns.Select(_=>3),..later.Select(_=>4)];
                    if(op.Length==0)
                    {
                        int timeIndex=i+1,timeCount=0;int[] timeOp=[];string[] timeType=[],timeName=[],timeMt=[],timeMn=[];double[] timeAge=[],timeSf=[];
                        ModelWriteGuard.Check(api.GetStageData_2(name,ref timeIndex,ref timeCount,ref timeOp,ref timeType,ref timeName,ref timeAge,ref timeMt,ref timeMn,ref timeSf),"Read time-only stage");
                        ModelWriteGuard.Require(timeIndex==i+1&&timeCount==0,"Time-only stage contains unexpected operations.");
                        continue;
                    }
                    string[] types=op.Select(_=>"Group").ToArray(),
                        objects=[..(add?new[]{stage.Group}:Array.Empty<string>()),..stage.Patterns.Select(_=>stage.Group),..later.Select(l=>l.Group)];
                    double[] ages=[..(add?new[]{stage.Age}:Array.Empty<double>()),..stage.Patterns.Select(_=>0d),..later.Select(_=>0d)],
                        sf=[..(add?new[]{0d}:Array.Empty<double>()),..stage.Factors,..later.Select(l=>l.Factor)];
                    string[] mt=[..(add?new[]{""}:Array.Empty<string>()),..stage.Patterns.Select(_=>"Load"),..later.Select(_=>"Load")],
                        mn=[..(add?new[]{""}:Array.Empty<string>()),..stage.Patterns,..later.Select(l=>l.Pattern)];
                    ModelWriteGuard.Check(api.SetStageData_2(name,i+1,op.Length,ref op,ref types,ref objects,ref ages,ref mt,ref mn,ref sf),"Set stage operations");
                    int index=i+1,count=0;int[] ro=[];string[] rt=[],rn=[],rmt=[],rmn=[];double[] ra=[],rs=[];
                    ModelWriteGuard.Check(api.GetStageData_2(name,ref index,ref count,ref ro,ref rt,ref rn,ref ra,ref rmt,ref rmn,ref rs),"Read stage operations");
                    ModelWriteGuard.Require(index==i+1&&count==op.Length&&ro.SequenceEqual(op)&&rt.SequenceEqual(types)&&rn.SequenceEqual(objects)&&
                        ra.Length==count&&(!add||ModelWriteGuard.Near(ra[0],stage.Age))&&
                        Enumerable.Range(add?1:0,count-(add?1:0)).All(j=>rmt.Length==count&&rmn.Length==count&&rs.Length==count&&rmt[j]=="Load"&&
                            rmn[j]==mn[j]&&ModelWriteGuard.Near(rs[j],sf[j])),"Stage operation readback mismatch.");
                }
                int n=0;double[] d=[];bool[] o=[];string[] l=[],c=[];bool t=false;
                int geom=-1,save=-1,min=0,minTd=0;
                ModelWriteGuard.Check(api.GetStageDefinitions_2(name,ref n,ref d,ref o,ref l,ref c),"Read stage definitions");
                ModelWriteGuard.Check(api.GetGeometricNonlinearity(name,ref geom),"Read geometric nonlinearity");
                ModelWriteGuard.Check(api.GetResultsSaved(name,ref save,ref min,ref minTd),"Read results settings");
                ModelWriteGuard.Require(api.GetMaterialNonlinearity(name,ref t)==0&&t==timed&&n==recipe.Length&&
                    geom==(pDelta.Checked?1:0)&&save==1&&d.Length==n&&d.Zip(recipe,(a,b)=>ModelWriteGuard.Near(a,b.Duration)).All(x=>x)&&o.Length==n&&o.All(x=>x),
                    "Stage definition readback mismatch.");
            }
        }
        catch(Exception ex){throw new InvalidOperationException("Stopped. Inspect partial groups and cases in ETABS before retrying. "+ex.Message,ex);}
    }
    private void Run(Action action)
    {
        try{UseWaitCursor=true;action();}
        catch(Exception ex){apply.Enabled=false;status.Text=ex.Message;MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
        finally{UseWaitCursor=false;}
    }
}
