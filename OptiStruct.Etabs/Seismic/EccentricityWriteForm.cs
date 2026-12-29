using System.Globalization;
using ETABSv1;

namespace CSiNET8PluginExample1;

internal sealed class EccentricityWriteForm : Form
{
    internal sealed record Table(int Version,string[] Fields,string[] Units,bool[] Importable,string[][] Rows);
    internal sealed record Mapping(int Target,int Story,int Diaphragm,int Length);
    internal sealed record Edit(string Target,string Story,string Diaphragm,double Metres);
    private readonly cSapModel model;
    private readonly ComboBox tables=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=310};
    private readonly ComboBox target=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=130},
        story=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=130},diaph=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=130},
        length=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=130};
    private readonly DataGridView grid=new(){Dock=DockStyle.Fill,AllowUserToAddRows=true,AllowUserToDeleteRows=true,
        RowHeadersVisible=true,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill};
    private readonly TextBox previewText=new(){Dock=DockStyle.Bottom,Height=155,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Both};
    private readonly Button apply=new(){Text="Apply Reviewed Overwrites to ETABS…",AutoSize=true,MinimumSize=new Size(225,32),Enabled=false,Font=new Font("Segoe UI",9f,FontStyle.Bold)};
    private readonly Label status=new(){Dock=DockStyle.Bottom,Height=38,TextAlign=ContentAlignment.MiddleLeft};
    private Table? snapshot;
    private Mapping? mapping;
    private Edit[] edits=[];
    private ReportSource? source;
    private string key="";
    private bool loading;
    internal EccentricityWriteForm(cSapModel model)
    {
        this.model=model;Text="Floor-wise eccentricity overwrites";Size=new(1080,670);MinimumSize=new(850,500);
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Padding=new(8)};
        void Field(string name,Control c){bar.Controls.Add(new Label{Text=name,AutoSize=true,Margin=new(6,8,2,0)});bar.Controls.Add(c);}
        Field("ETABS overwrite table",tables);var read=new Button{Text="Read schema",AutoSize=true};bar.Controls.Add(read);
        Field("Target field",target);Field("Story",story);Field("Diaphragm",diaph);Field("Length",length);
        var preview=new Button{Text="Preview edits",AutoSize=true};bar.Controls.Add(preview);
        var bottom=new FlowLayoutPanel{Dock=DockStyle.Bottom,AutoSize=true,Padding=new(8,6,8,6)};
        var closeBtn=new Button{Text="Close",AutoSize=true,MinimumSize=new Size(80,32)};closeBtn.Click+=(_,_)=>Close();
        bottom.Controls.AddRange([apply,closeBtn]);
        foreach(string c in new[]{"Pattern or case","Story","Diaphragm","Eccentricity length (m)"})grid.Columns.Add(c,c);
        Controls.AddRange([grid,previewText,status,bar,bottom]);
        void Reset(){snapshot=null;mapping=null;edits=[];source=null;apply.Enabled=false;previewText.Clear();}
        grid.CellValueChanged+=(_,_)=>Reset();grid.CellBeginEdit+=(_,_)=>Reset();grid.RowsRemoved+=(_,_)=>Reset();
        tables.SelectedIndexChanged+=(_,_)=>Reset();
        foreach(var c in new[]{target,story,diaph,length})c.SelectedIndexChanged+=(_,_)=>{if(!loading)Reset();};
        Shown+=(_,_)=>Run(()=>
        {
            int n=0;string[] keys=[],names=[];int[] types=[];bool[] empty=[];
            ModelWriteGuard.Check(model.DatabaseTables.GetAllTables(ref n,ref keys,ref names,ref types,ref empty),"List tables");
            ModelWriteGuard.Require(n>=0&&keys.Length==n&&names.Length==n,"Incomplete table list.");
            tables.Items.AddRange(keys.Where(IsOverwrite).Cast<object>().ToArray());
            if(tables.Items.Count>0)tables.SelectedIndex=0;
            status.Text=tables.Items.Count==0?"No eccentricity overwrite table is exposed by this model.":"Choose a table and read its schema.";
        });
        read.Click+=(_,_)=>Run(()=>
        {
            Reset();key=tables.Text;if(!IsOverwrite(key))throw new InvalidOperationException("Choose an overwrite table.");
            var data=ReadTable(model,key);loading=true;
            try
            {
                foreach(var c in new[]{target,story,diaph,length})
                {c.Items.Clear();c.Items.AddRange(data.Fields.Where((_,i)=>data.Importable[i]).Cast<object>().ToArray());}
                Select(target,"name","loadpattern","loadcase","case","pattern");
                Select(story,"story","storey","overstory");Select(diaph,"diaphragm","diaph","overdiaph");
                Select(length,"ecclength","eccentricitylength","ecc","eccentricity","overecc","overeccen");
            }finally{loading=false;}
            previewText.Text=string.Join(Environment.NewLine,data.Fields.Select((f,i)=>$"{f} [{data.Units[i]}] importable={data.Importable[i]}"));
            status.Text="Confirm the four field keys. Enter exact targets, stories, diaphragms and nonnegative lengths in metres.";
        });
        preview.Click+=(_,_)=>Run(()=>
        {
            grid.EndEdit();Reset();key=tables.Text;source=ReportSource.Read(model);ModelWriteGuard.Model(model,source);
            var data=ReadTable(model,key);var m=new Mapping(Index(data,target.Text),Index(data,story.Text),Index(data,diaph.Text),Index(data,length.Text));
            if(new[]{m.Target,m.Story,m.Diaphragm,m.Length}.Distinct().Count()!=4)throw new InvalidDataException("Choose four distinct fields.");
            string Normal(int i)=>new string(data.Fields[i].Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
            if(!new[]{"name","loadpattern","loadcase","case","pattern"}.Contains(Normal(m.Target))||
               !(Normal(m.Story).Contains("story")||Normal(m.Story).Contains("storey"))||
               !Normal(m.Diaphragm).Contains("diaph")||!Normal(m.Length).Contains("ecc")||
               Normal(m.Length).Contains("ratio")||Normal(m.Length).Contains("type"))
                throw new InvalidDataException("Select the target, story, diaphragm and eccentricity length fields by their meanings.");
            double unit=MetresPerUnit(data.Units[m.Length]);
            edits=grid.Rows.Cast<DataGridViewRow>().Where(r=>!r.IsNewRow).Select(r=>
            {
                string S(int i)=>r.Cells[i].Value?.ToString()?.Trim()??"";
                if(!double.TryParse(S(3),NumberStyles.Float,CultureInfo.InvariantCulture,out double v)||!double.IsFinite(v)||v<0)
                    throw new InvalidDataException("Enter finite nonnegative lengths in metres.");
                return new Edit(S(0),S(1),S(2),v);
            }).ToArray();
            ValidateTargets(edits);_ = Merge(data,m,edits,unit);
            snapshot=data;mapping=m;
            previewText.Text=string.Join(Environment.NewLine,edits.Select(e=>$"{e.Target} / {e.Story} / {e.Diaphragm} = {e.Metres:G9} m"))+
                $"\r\nTable {key}; length field {length.Text} [{data.Units[m.Length]}]. Other rows are preserved.";
            apply.Enabled=true;status.Text="Review the table, units and target mapping. ETABS applies all pending table edits together.";
        });
        apply.Click+=(_,_)=>Run(()=>
        {
            var s=source??throw new InvalidOperationException("Preview first.");var old=snapshot!;var m=mapping!;
            ModelWriteGuard.Model(model,s);ModelWriteGuard.Require(s==ReportSource.Read(model),"Saved model changed. Preview again.");
            var current=ReadTable(model,key);ModelWriteGuard.Require(Same(old,current),"Table changed. Preview again.");ValidateTargets(edits);
            var rows=Merge(current,m,edits,MetresPerUnit(current.Units[m.Length]));
            if(MessageBox.Show(this,"Apply the reviewed eccentricity lengths? ETABS may also apply other pending table edits. Ensure no other table editing session is pending. Partial changes may remain on failure.",
                Text,MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            apply.Enabled=false;snapshot=null;ModelWriteGuard.Model(model,s);
            ModelWriteGuard.Require(Same(current,ReadTable(model,key)),"Table changed after confirmation.");
            int version=current.Version;string[] fields=(string[])current.Fields.Clone(),flat=rows.SelectMany(r=>r).ToArray();
            bool applied=false;
            try
            {
                ModelWriteGuard.Check(model.DatabaseTables.SetTableForEditingArray(key,ref version,ref fields,rows.Length,ref flat),"Stage table edits");
                int fatal=0,errors=0,warnings=0,info=0;string log="";
                int code=model.DatabaseTables.ApplyEditedTables(true,ref fatal,ref errors,ref warnings,ref info,ref log);
                applied=code==0;
                ModelWriteGuard.Require(code==0&&fatal==0&&errors==0&&warnings==0,$"Table import requires review: {log}");
            }
            finally{if(!applied)ModelWriteGuard.Check(model.DatabaseTables.CancelTableEditing(),"Cancel table editing");}
            var actual=ReadTable(model,key);double scale=MetresPerUnit(actual.Units[Index(actual,length.Text)]);
            var ai=new Mapping(Index(actual,target.Text),Index(actual,story.Text),Index(actual,diaph.Text),Index(actual,length.Text));
            foreach(var e in edits)
            {
                var found=actual.Rows.Where(r=>Equal(r[ai.Target],e.Target)&&Equal(r[ai.Story],e.Story)&&Equal(r[ai.Diaphragm],e.Diaphragm)).ToArray();
                ModelWriteGuard.Require(found.Length==1&&double.TryParse(found[0][ai.Length],NumberStyles.Float,CultureInfo.InvariantCulture,out double v)&&
                    ModelWriteGuard.Near(v*scale,e.Metres),"Eccentricity readback mismatch. Inspect ETABS.");
            }
            status.Text="Eccentricity lengths read back. Review ETABS definitions and reanalyse explicitly.";
        });
        UiTheme.Apply(this);
    }
    private static bool IsOverwrite(string s)=>
        s.Equals("Load Case Definitions - Response Spectrum",StringComparison.OrdinalIgnoreCase)||
        s.Contains("Auto Seismic - IS 1893 2016",StringComparison.OrdinalIgnoreCase)||
        (s.Contains("ecc",StringComparison.OrdinalIgnoreCase)&&
        (s.Contains("overwrit",StringComparison.OrdinalIgnoreCase)||s.Contains("overrid",StringComparison.OrdinalIgnoreCase)));
    private static bool Equal(string a,string b)=>string.Equals(a,b,StringComparison.OrdinalIgnoreCase);
    private static void Select(ComboBox c,params string[] candidates)
    {
        foreach(string s in c.Items.Cast<string>())if(candidates.Contains(new string(s.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray())))
        {c.SelectedItem=s;return;}
    }
    private static int Index(Table t,string field)
    {
        int i=Array.IndexOf(t.Fields,field);
        if(i<0||!t.Importable[i])throw new InvalidDataException("Select an importable field for each mapping.");return i;
    }
    internal static double MetresPerUnit(string unit)=>unit.Trim().ToLowerInvariant() switch
    { "m"=>1,"mm"=>.001,"cm"=>.01,"in"=>.0254,"ft"=>.3048,_=>throw new InvalidDataException($"Unsupported table length unit '{unit}'.") };
    internal static string[][] Merge(Table table,Mapping m,Edit[] edits,double metresPerUnit)
    {
        var indices=new[]{m.Target,m.Story,m.Diaphragm,m.Length};
        if(!double.IsFinite(metresPerUnit)||metresPerUnit<=0||indices.Distinct().Count()!=4||
            indices.Any(i=>i<0||i>=table.Fields.Length)||table.Rows.Any(r=>r.Length!=table.Fields.Length))
            throw new InvalidDataException("Invalid table mapping or units.");
        if(edits.Length==0||edits.Any(e=>string.IsNullOrWhiteSpace(e.Target)||string.IsNullOrWhiteSpace(e.Story)||
            string.IsNullOrWhiteSpace(e.Diaphragm)||!double.IsFinite(e.Metres)||e.Metres<0)||
            edits.Select(e=>(e.Target.ToUpperInvariant(),e.Story.ToUpperInvariant(),e.Diaphragm.ToUpperInvariant())).Distinct().Count()!=edits.Length)
            throw new InvalidDataException("Use unique, complete overwrite rows.");
        var rows=table.Rows.Select(r=>(string[])r.Clone()).ToList();
        foreach(var e in edits)
        {
            var found=rows.Where(r=>Equal(r[m.Target],e.Target)&&Equal(r[m.Story],e.Story)&&Equal(r[m.Diaphragm],e.Diaphragm)).ToArray();
            if(found.Length>1)throw new InvalidDataException("Duplicate existing overwrite.");
            string[] row;
            if(found.Length==1)row=found[0];
            else
            {
                bool Empty(string s)=>string.IsNullOrWhiteSpace(s)||Equal(s,"None");
                var placeholders=rows.Where(r=>Equal(r[m.Target],e.Target)&&
                    Empty(r[m.Story])&&Empty(r[m.Diaphragm])).ToArray();
                if(placeholders.Length==1)
                {row=placeholders[0];row[m.Story]=e.Story;row[m.Diaphragm]=e.Diaphragm;}
                else
                {
                    bool embedded=table.Fields[m.Story].Equals("OverStory",StringComparison.OrdinalIgnoreCase)&&
                        table.Fields[m.Diaphragm].Equals("OverDiaph",StringComparison.OrdinalIgnoreCase)&&
                        (table.Fields[m.Length].Equals("OverEcc",StringComparison.OrdinalIgnoreCase)||
                         table.Fields[m.Length].Equals("OverEccen",StringComparison.OrdinalIgnoreCase));
                    var sameTarget=rows.Where(r=>Equal(r[m.Target],e.Target)).ToArray();
                    if(embedded&&sameTarget.Length>0)
                    {
                        // Repeated rows describe one target with separate diaphragm overwrites.
                        var other=Enumerable.Range(0,table.Fields.Length).Except(indices).ToArray();
                        if(sameTarget.Any(r=>other.Any(i=>!Equal(r[i],sameTarget[0][i]))))
                            throw new InvalidDataException("Target definitions differ between rows. Review the table in ETABS.");
                        row=(string[])sameTarget[0].Clone();
                    }
                    else if(table.Fields.Length==4)row=new string[4];
                    else throw new InvalidDataException("No safe target row exists for this overwrite.");
                    row[m.Target]=e.Target;row[m.Story]=e.Story;row[m.Diaphragm]=e.Diaphragm;rows.Add(row);
                }
            }
            double value=e.Metres/metresPerUnit;if(!double.IsFinite(value))throw new InvalidDataException("Length overflow.");
            row[m.Length]=value.ToString("R",CultureInfo.InvariantCulture);
        }
        return rows.ToArray();
    }
    private void ValidateTargets(Edit[] data)
    {
        var names=ModelWriteGuard.Names(model);var floors=GravityInventory.Floors(model).Select(f=>f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach(var e in data)
        {
            ModelWriteGuard.Require(names.Contains(e.Target)&&floors.Contains(e.Story),"Unknown case/pattern or story.");
            if(key.Contains("pattern",StringComparison.OrdinalIgnoreCase)||key.Contains("seismic",StringComparison.OrdinalIgnoreCase))
            {
                eLoadPatternType kind=default;ModelWriteGuard.Check(model.LoadPatterns.GetLoadType(e.Target,ref kind),"Read target pattern");
                ModelWriteGuard.Require(kind==eLoadPatternType.Quake,"The target must be a quake load pattern.");
            }
            else if(key.Contains("case",StringComparison.OrdinalIgnoreCase))
            {
                eLoadCaseType kind=default;int sub=0;
                ModelWriteGuard.Check(model.LoadCases.GetTypeOAPI(e.Target,ref kind,ref sub),"Read target case");
                ModelWriteGuard.Require(kind==eLoadCaseType.ResponseSpectrum,"The target must be a response-spectrum case.");
            }
            else throw new InvalidOperationException("The table does not identify a supported target type.");
            bool semi=false;ModelWriteGuard.Check(model.Diaphragm.GetDiaphragm(e.Diaphragm,ref semi),"Read diaphragm");
            int n=0;string[] areas=[];ModelWriteGuard.Check(model.AreaObj.GetNameListOnStory(e.Story,ref n,ref areas),"Read floor areas");
            ModelWriteGuard.Require(n==areas.Length&&areas.Any(a=>{string d="";return model.AreaObj.GetDiaphragm(a,ref d)==0&&Equal(d,e.Diaphragm);}),
                "Cannot verify diaphragm on the requested story.");
        }
    }
    internal static Table ReadTable(cSapModel model,string table,bool canBeEmpty=false)
    {
        int version=0,n=0;string[] fields=[],labels=[],desc=[],units=[],flat=[];bool[] imp=[];
        ModelWriteGuard.Check(model.DatabaseTables.GetAllFieldsInTable(table,ref version,ref n,ref fields,ref labels,ref desc,ref units,ref imp),"Read field metadata");
        ModelWriteGuard.Require(n>0&&fields.Length==n&&units.Length==n&&imp.Length==n,"Incomplete field metadata.");
        var meta=fields.Select((f,i)=>(f,i)).ToDictionary(x=>x.f,x=>x.i);
        string[] included=[];int records=0,v=0;
        ModelWriteGuard.Check(model.DatabaseTables.GetTableForEditingArray(table,"",ref v,ref included,ref records,ref flat),"Read table for editing");
        if(canBeEmpty&&records==0&&included is not{Length:>0}){included=fields.Where((_,i)=>imp[i]).ToArray();flat=[];}
        ModelWriteGuard.Require(included.Length>0&&records>=0&&flat.Length==checked(records*included.Length)&&included.All(meta.ContainsKey),"Incomplete table.");
        var indices=included.Select(f=>meta[f]).ToArray();
        return new(v,included,indices.Select(i=>units[i]).ToArray(),indices.Select(i=>imp[i]).ToArray(),
            Enumerable.Range(0,records).Select(i=>flat.Skip(i*included.Length).Take(included.Length).ToArray()).ToArray());
    }
    internal static void Import(cSapModel model,string key,Table t,string[][] rows)
    {
        int version=t.Version;string[] f=(string[])t.Fields.Clone(),flat=rows.SelectMany(x=>x).ToArray();bool applied=false;
        try
        {
            ModelWriteGuard.Check(model.DatabaseTables.SetTableForEditingArray(key,ref version,ref f,rows.Length,ref flat),"Stage "+key);
            int fatal=0,errors=0,warnings=0,info=0;string log="";
            int code=model.DatabaseTables.ApplyEditedTables(true,ref fatal,ref errors,ref warnings,ref info,ref log);
            applied=code==0;ModelWriteGuard.Require(code==0&&fatal==0&&errors==0&&warnings==0,"Import requires review: "+log);
        }
        finally{if(!applied)ModelWriteGuard.Check(model.DatabaseTables.CancelTableEditing(),"Cancel table editing");}
    }
    internal static bool Same(Table a,Table b)=>a.Version==b.Version&&a.Fields.SequenceEqual(b.Fields)&&a.Units.SequenceEqual(b.Units)&&
        a.Importable.SequenceEqual(b.Importable)&&a.Rows.Length==b.Rows.Length&&a.Rows.Zip(b.Rows,(x,y)=>x.SequenceEqual(y)).All(x=>x);
    private void Run(Action action)
    {
        try{UseWaitCursor=true;action();}
        catch(Exception ex){apply.Enabled=false;status.Text="Stopped. Inspect ETABS if an import was attempted. "+ex.Message;MessageBox.Show(this,status.Text,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
        finally{UseWaitCursor=false;}
    }
}
