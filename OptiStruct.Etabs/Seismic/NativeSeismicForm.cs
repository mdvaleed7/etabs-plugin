using System.Globalization;
using ETABSv1;
using Table=CSiNET8PluginExample1.EccentricityWriteForm.Table;

namespace CSiNET8PluginExample1;

internal sealed class NativeSeismicForm : Form
{
    private sealed record Request(string Template,string Name,Dictionary<int,string> Values);
    private readonly cSapModel model;
    private readonly ComboBox tables=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=330};
    private readonly DataGridView grid=new(){Dock=DockStyle.Top,Height=180,AllowUserToAddRows=true,
        AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill};
    private readonly TextBox fields=new(){Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Both};
    private readonly Button apply=new(){Text="Apply Native Seismic Patterns to ETABS…",AutoSize=true,MinimumSize=new Size(235,32),Enabled=false,Font=new Font("Segoe UI",9f,FontStyle.Bold)};
    private readonly Label status=new(){Dock=DockStyle.Bottom,Height=45,TextAlign=ContentAlignment.MiddleLeft};
    private readonly CheckBox convertPeriods=new(){AutoSize=true,Text="Convert selected automatic periods to user defined"};
    private Table? native,definitions;
    private ReportSource? source;
    private Request[] requests=[];
    private string table="",definitionKey="";
    internal NativeSeismicForm(cSapModel model)
    {
        this.model=model;Text="Native IS 1893 seismic patterns";Size=new(1100,700);MinimumSize=new(850,550);
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Padding=new(8)};
        bar.Controls.Add(new Label{Text="Native IS 1893:2016 table",AutoSize=true,Margin=new(5,8,2,0)});
        bar.Controls.Add(tables);
        var inspect=new Button{Text="Read template fields",AutoSize=true};var preview=new Button{Text="Preview patterns",AutoSize=true};
        var periods=new Button{Text="Apply Existing Period Edits to ETABS…",AutoSize=true,MinimumSize=new Size(220,32)};
        periods.Click+=(_,_)=>Run(()=>{grid.EndEdit();Reset();EditPeriods();});
        bar.Controls.AddRange([inspect,preview,convertPeriods]);
        var bottom=new FlowLayoutPanel{Dock=DockStyle.Bottom,AutoSize=true,Padding=new(8,6,8,6)};
        var closeBtn=new Button{Text="Close",AutoSize=true,MinimumSize=new Size(80,32)};closeBtn.Click+=(_,_)=>Close();
        bottom.Controls.AddRange([apply,periods,closeBtn]);
        Controls.AddRange([fields,grid,status,bar,bottom]);
        foreach(string c in new[]{"Existing template pattern","New pattern and case","Overrides (field=value) or existing period (s)"})grid.Columns.Add(c,c);
        void Reset(){native=null;definitions=null;source=null;requests=[];apply.Enabled=false;}
        grid.CellBeginEdit+=(_,_)=>Reset();grid.CellValueChanged+=(_,_)=>Reset();grid.RowsRemoved+=(_,_)=>Reset();
        tables.SelectedIndexChanged+=(_,_)=>{convertPeriods.Checked=false;Reset();};
        Shown+=(_,_)=>Run(()=>
        {
            var keys=Keys();definitionKey=keys.Single(k=>k.Equals("Load Pattern Definitions",StringComparison.OrdinalIgnoreCase));
            tables.Items.AddRange(keys.Where(k=>k.Contains("seismic",StringComparison.OrdinalIgnoreCase)&&k.Contains("1893")&&k.Contains("2016")).Cast<object>().ToArray());
            if(tables.Items.Count>0)tables.SelectedIndex=0;
            status.Text=tables.Items.Count==0?"No native IS 1893:2016 table is exposed. Configure a template in ETABS first.":
                "Use existing reviewed IS 1893:2016 patterns as templates. Each new pattern retains its template direction.";
        });
        inspect.Click+=(_,_)=>Run(()=>
        {
            var t=EccentricityWriteForm.ReadTable(model,tables.Text);int name=NameField(t);
            fields.Text=string.Join(Environment.NewLine,t.Fields.Select((f,i)=>$"{f} [{t.Units[i]}] importable={t.Importable[i]}"))+
                "\r\n\r\nTemplates: "+string.Join(", ",t.Rows.Select(r=>r[name]));
            status.Text="Use exact template names. Numeric overrides accept the displayed field keys in native table units.";
        });
        preview.Click+=(_,_)=>Run(()=>
        {
            grid.EndEdit();Reset();table=tables.Text;source=ReportSource.Read(model);ModelWriteGuard.Model(model,source);
            native=EccentricityWriteForm.ReadTable(model,table);definitions=EccentricityWriteForm.ReadTable(model,definitionKey);
            requests=Parse(native,grid.Rows.Cast<DataGridViewRow>().Where(r=>!r.IsNewRow).Select(r=>
                new[]{0,1,2}.Select(i=>r.Cells[i].Value?.ToString()?.Trim()??"").ToArray()).ToArray());
            var names=ModelWriteGuard.Names(model);int name=NameField(native),dn=NameField(definitions),auto=AutoField(definitions);
            foreach(var r in requests)
            {
                ModelWriteGuard.Require(!names.Contains(r.Name)&&native.Rows.Any(x=>Equal(x[name],r.Template))&&
                    definitions.Rows.Count(x=>Equal(x[dn],r.Template))==1,"Check unique new names and template rows.");
                var template=TemplateRow(native,name,r.Template);
                string code="";ModelWriteGuard.Check(model.LoadPatterns.GetAutoSeismicCode(r.Template,ref code),"Read template auto code");
                var row=definitions.Rows.Single(x=>Equal(x[dn],r.Template));
                ModelWriteGuard.Require(code.Contains("1893")&&code.Contains("2016")&&row[auto].Contains("1893")&&row[auto].Contains("2016"),
                    "Template must have an IS 1893:2016 automatic definition.");
                int period=Array.IndexOf(native.Fields,"PeriodType");
                if(r.Values.Keys.Any(i=>Normal(native.Fields[i]) is "usert" or "userperiod")&&
                    (period<0||!template[period].Contains("user",StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException("Use a template with a user-defined period before overriding UserT.");
            }
            fields.Text=string.Join(Environment.NewLine,requests.Select(r=>$"{r.Name} <- {r.Template} | "+
                string.Join(", ",native.Fields.Select((f,i)=>
                    Normal(f) is "overstory" or "overdiaph" or "overecc"?"overwrites retained from new pattern":
                    $"{f}={r.Values.GetValueOrDefault(i,TemplateRow(native,name,r.Template)[i])}"))));
            ModelWriteGuard.Require(source==ReportSource.Read(model),"Saved model changed during preview.");
            apply.Enabled=true;status.Text="Review all template values and overrides. ETABS table import may apply other pending table edits.";
        });
        apply.Click+=(_,_)=>Run(Write);
        UiTheme.Apply(this);
    }
    private string[] Keys()
    {
        int n=0;string[] keys=[],names=[];int[] types=[];bool[] empty=[];
        ModelWriteGuard.Check(model.DatabaseTables.GetAllTables(ref n,ref keys,ref names,ref types,ref empty),"List tables");
        ModelWriteGuard.Require(n==keys.Length,"Incomplete table list.");return keys;
    }
    private static bool Equal(string a,string b)=>string.Equals(a,b,StringComparison.OrdinalIgnoreCase);
    private static string Normal(string s)=>new(s.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
    private static int NameField(Table t)=>Array.FindIndex(t.Fields,f=>Normal(f) is "name" or "loadpattern");
    private static int AutoField(Table t)=>Array.FindIndex(t.Fields,f=>Normal(f) is "autoload" or "auto");
    private static string[] TemplateRow(Table t,int name,string pattern)
    {
        var rows=t.Rows.Where(x=>Equal(x[name],pattern)).ToArray();
        var fields=Enumerable.Range(0,t.Fields.Length).Where(i=>Normal(t.Fields[i]) is not ("overstory" or "overdiaph" or "overecc")).ToArray();
        if(rows.Length==0||rows.Any(r=>fields.Any(i=>!Equal(r[i],rows[0][i]))))
            throw new InvalidDataException("Template rows have inconsistent definitions.");
        return rows[0];
    }
    private static bool NumericField(string s)=>Normal(s) is "z" or "zonefactor" or "i" or "importancefactor" or
        "r" or "responsereductionfactor" or "usert" or "userperiod" or "eccratio" or "eccentricityratio";
    private static Request[] Parse(Table t,string[][] rows)
    {
        int name=NameField(t);
        if(name<0||!t.Importable[name]||rows.Length==0)throw new InvalidDataException("Select a native table and enter at least one template and new name.");
        var result=new List<Request>();var used=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var row in rows)
        {
            if(row[0].Length==0||row[1].Length==0||row[1].Length>40||
                row[1].Any(c=>!char.IsLetterOrDigit(c)&&c!='_'&&c!='-')||!used.Add(row[1]))
                throw new InvalidDataException("Use unique, short pattern names with letters, digits, underscores or hyphens.");
            var values=new Dictionary<int,string>();
            foreach(string term in row[2].Split(';',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries))
            {
                var p=term.Split('=',StringSplitOptions.TrimEntries);int i=p.Length==2?Array.IndexOf(t.Fields,p[0]):-1;
                if(i<0||!t.Importable[i]||!NumericField(t.Fields[i])||
                    !double.TryParse(p[1],NumberStyles.Float,CultureInfo.InvariantCulture,out double v)||!double.IsFinite(v)||v<0||
                    (v==0&&!Normal(t.Fields[i]).Contains("ecc"))||!values.TryAdd(i,v.ToString("R",CultureInfo.InvariantCulture)))
                    throw new InvalidDataException("Use unique numeric seismic fields from the displayed schema.");
            }
            result.Add(new(row[0],row[1],values));
        }
        return result.ToArray();
    }
    internal static Table PeriodChanges(Table t,(string Name,double Seconds)[] edits,bool convertAutomatic=false)
    {
        int name=NameField(t),kind=Array.IndexOf(t.Fields,"PeriodType"),period=Array.IndexOf(t.Fields,"UserT");
        if(name<0||kind<0||period<0||t.Importable.Length!=t.Fields.Length||t.Units.Length!=t.Fields.Length||
           t.Fields.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=t.Fields.Length||
           t.Fields.Count(f=>Normal(f) is "name" or "loadpattern")!=1||t.Rows.Any(r=>r.Length!=t.Fields.Length)||
           !t.Importable[period]||t.Units[period]?.Trim().ToLowerInvariant() is not ("sec" or "s" or "seconds")||
           edits.Length==0||edits.Select(e=>e.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=edits.Length)
            throw new InvalidDataException("Need an editable UserT in seconds and one exact name per selected pattern.");
        static bool UserMode(string value)=>Normal(value??"") is "user" or "userdefined" or "userperiod" or "userspecified";
        var userModes=t.Rows.Select(r=>r[kind]).Where(UserMode).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var rows=t.Rows.Select(r=>(string[])r.Clone()).ToArray();
        foreach(var e in edits)
        {
            var template=TemplateRow(t,name,e.Name);
            if(string.IsNullOrWhiteSpace(e.Name)||rows.Any(r=>Equal(r[name],e.Name)&&r[name]!=e.Name)||
                !double.IsFinite(e.Seconds)||e.Seconds<=0)
                throw new InvalidDataException("Use an exact existing pattern and positive finite seconds.");
            bool convert=!UserMode(template[kind]);
            if(convert&&(!convertAutomatic||!t.Importable[kind]||userModes.Length>1||
                Normal(template[kind]??"") is not ("approximate" or "approximateperiod" or "programcalculated" or "calculated" or "automatic")))
                throw new InvalidDataException("Automatic periods require explicit conversion, known period modes and an editable PeriodType.");
            foreach(var r in rows.Where(r=>r[name]==e.Name))
            {
                if(convert)r[kind]=userModes.FirstOrDefault()??"User Defined";
                r[period]=e.Seconds.ToString("R",CultureInfo.InvariantCulture);
            }
        }
        return t with{Rows=rows};
    }
    private void EditPeriods()
    {
        string key=tables.Text;
        if(key!="Load Pattern Definitions - Auto Seismic - IS 1893 2016")throw new InvalidDataException("Select the IS 1893 2016 seismic table.");
        var saved=ReportSource.Read(model);ModelWriteGuard.Model(model,saved);
        var before=EccentricityWriteForm.ReadTable(model,key);
        var changes=grid.Rows.Cast<DataGridViewRow>().Where(r=>!r.IsNewRow).Select(r=>{
            string Cell(int i)=>r.Cells[i].Value?.ToString()?.Trim()??"";
            if(Cell(1)!=""||!double.TryParse(Cell(2),NumberStyles.Float,CultureInfo.InvariantCulture,out double seconds))
                throw new InvalidDataException("Enter existing pattern in column one, leave column two empty and enter period in seconds in column three.");
            return (Name:Cell(0),Seconds:seconds);
        }).ToArray();
        var after=PeriodChanges(before,changes,convertPeriods.Checked);
        convertPeriods.Checked=false;
        int p=Array.IndexOf(before.Fields,"UserT"),k=Array.IndexOf(before.Fields,"PeriodType");
        fields.Text=string.Join(Environment.NewLine,changes.Select(e=>
        {
            var from=TemplateRow(before,NameField(before),e.Name);
            var to=TemplateRow(after,NameField(after),e.Name);
            return $"{e.Name}   {from[k]} {from[p]} → {to[k]} {to[p]} s";
        }));
        if(MessageBox.Show(this,fields.Text+"\n\nApply these period modes and values? Other pending table edits may apply. Partial changes can remain on failure.",
            "Confirm period changes",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        ModelWriteGuard.Model(model,saved);
        ModelWriteGuard.Require(saved==ReportSource.Read(model)&&EccentricityWriteForm.Same(before,EccentricityWriteForm.ReadTable(model,key)),"Source or table changed.");
        EccentricityWriteForm.Import(model,key,before,after.Rows);
        ModelWriteGuard.Require(EccentricityWriteForm.Same(after,EccentricityWriteForm.ReadTable(model,key)),"Period table readback differs. Inspect ETABS.");
        status.Text="Period table matched on readback. Reanalyse before using results.";
    }
    private void Write()
    {
        var s=source??throw new InvalidOperationException("Preview first.");var old=native!;var defs=definitions!;
        ModelWriteGuard.Model(model,s);ModelWriteGuard.Require(s==ReportSource.Read(model)&&
            EccentricityWriteForm.Same(old,EccentricityWriteForm.ReadTable(model,table))&&
            EccentricityWriteForm.Same(defs,EccentricityWriteForm.ReadTable(model,definitionKey)),"Model tables changed. Preview again.");
        var names=ModelWriteGuard.Names(model);ModelWriteGuard.Require(requests.All(r=>!names.Contains(r.Name)),"A new name already exists.");
        int dn=NameField(defs),da=AutoField(defs),nn=NameField(old);
        ModelWriteGuard.Require(dn>=0&&da>=0&&nn>=0&&defs.Importable[dn]&&defs.Importable[da],"Unsupported load pattern schema.");
        if(MessageBox.Show(this,"Create new quake patterns and linear cases, then copy the reviewed native IS 1893 definitions? Other pending table edits may also be applied. Partial changes can remain on failure.",
            Text,MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        apply.Enabled=false;source=null;
        foreach(var r in requests)
        {
            ModelWriteGuard.Model(model,s);ModelWriteGuard.Check(model.LoadPatterns.Add(r.Name,eLoadPatternType.Quake,0,true),"Create "+r.Name);
        }
        var current=EccentricityWriteForm.ReadTable(model,definitionKey);
        ModelWriteGuard.Require(current.Fields.SequenceEqual(defs.Fields),"Pattern schema changed. Inspect partial edits.");
        var rows=current.Rows.Select(x=>(string[])x.Clone()).ToArray();
        foreach(var r in requests)
        {
            var template=rows.Single(x=>Equal(x[dn],r.Template));var dest=rows.Single(x=>Equal(x[dn],r.Name));
            dest[da]=template[da];
        }
        EccentricityWriteForm.Import(model,definitionKey,current,rows);
        foreach(var r in requests)
        {
            string code="";ModelWriteGuard.Check(model.LoadPatterns.GetAutoSeismicCode(r.Name,ref code),"Read new auto code");
            ModelWriteGuard.Require(code.Contains("1893")&&code.Contains("2016"),"Native auto code was not accepted. Inspect partial edits.");
        }
        current=EccentricityWriteForm.ReadTable(model,table);
        ModelWriteGuard.Require(current.Fields.SequenceEqual(old.Fields)&&current.Importable.SequenceEqual(old.Importable),"Native schema changed.");
        rows=current.Rows.Select(x=>(string[])x.Clone()).ToArray();
        foreach(var r in requests)
        {
            var template=TemplateRow(old,nn,r.Template);var dest=rows.Single(x=>Equal(x[nn],r.Name));
            for(int i=0;i<old.Fields.Length;i++)
            {
                string key=Normal(old.Fields[i]);
                if(i==nn||!old.Importable[i]||key.Contains("guid")||key is "id" or "uniqueid"||
                    key is "overstory" or "overdiaph" or "overecc")continue;
                dest[i]=r.Values.GetValueOrDefault(i,template[i]);
            }
        }
        EccentricityWriteForm.Import(model,table,current,rows);
        var actual=EccentricityWriteForm.ReadTable(model,table);
        ModelWriteGuard.Require(actual.Fields.SequenceEqual(old.Fields),"Native readback schema changed.");
        foreach(var r in requests)
        {
            var dest=rows.Single(x=>Equal(x[nn],r.Name));var got=actual.Rows.Single(x=>Equal(x[nn],r.Name));
            for(int i=0;i<old.Fields.Length;i++)
            {
                string k=Normal(old.Fields[i]);if(i==nn||!old.Importable[i]||k.Contains("guid")||k is "id" or "uniqueid"||
                    k is "overstory" or "overdiaph" or "overecc")continue;
                bool numeric=double.TryParse(dest[i],NumberStyles.Float,CultureInfo.InvariantCulture,out double a)&&
                    double.TryParse(got[i],NumberStyles.Float,CultureInfo.InvariantCulture,out double b)&&ModelWriteGuard.Near(a,b);
                ModelWriteGuard.Require(Equal(dest[i],got[i])||numeric,"Native definition readback mismatch. Inspect ETABS.");
            }
        }
        status.Text="Native patterns and definitions read back. Review cases and analyse explicitly in ETABS.";
    }
    private void Run(Action action)
    {
        try{UseWaitCursor=true;action();}
        catch(Exception ex){apply.Enabled=false;status.Text="Stopped. Inspect any partial ETABS edits. "+ex.Message;MessageBox.Show(this,status.Text,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
        finally{UseWaitCursor=false;}
    }
}
