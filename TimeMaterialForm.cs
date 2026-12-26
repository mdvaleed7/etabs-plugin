using System.Globalization;
using ETABSv1;
using Table=CSiNET8PluginExample1.EccentricityWriteForm.Table;

namespace CSiNET8PluginExample1;

internal sealed class TimeMaterialForm : Form
{
    internal const string Concrete="Material Properties - Concrete Data",
        Ceb="Material Properties - Time Dependence - CEB-FIP 2010";
    private readonly cSapModel model;
    private readonly CheckedListBox materials=new(){Dock=DockStyle.Fill,CheckOnClick=true};
    private readonly NumericUpDown rh=new(){Minimum=20,Maximum=99,Value=65,Width=65},
        start=new(){Minimum=1,Maximum=3650,Value=7,Width=75};
    private readonly ComboBox cement=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=85};
    private readonly TextBox review=new(){Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Both};
    private readonly Button apply=new(){Text="Apply Material Settings to ETABS…",AutoSize=true,MinimumSize=new Size(220,32),Enabled=false,Font=new Font("Segoe UI",9f,FontStyle.Bold)};
    private Table? concrete,ceb;
    private string[] chosen=[];
    private ReportSource? source;
    private string[][] cr=[],br=[];
    internal TimeMaterialForm(cSapModel model)
    {
        this.model=model;Text="Time-dependent concrete materials";Size=new(960,660);MinimumSize=new(780,500);StartPosition=FormStartPosition.CenterParent;
        cement.Items.AddRange(["42.5N","42.5R","32.5N"]);cement.SelectedIndex=0;
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Padding=new(8)};
        void Field(string label,Control c){bar.Controls.Add(new Label{Text=label,AutoSize=true,Margin=new(6,8,2,0)});bar.Controls.Add(c);}
        Field("RH (%)",rh);Field("Drying start (days)",start);Field("Cement",cement);
        var read=new Button{Text="1. Read concrete materials",AutoSize=true};var preview=new Button{Text="2. Preview selected",AutoSize=true};
        bar.Controls.AddRange([read,preview]);
        var bottom=new FlowLayoutPanel{Dock=DockStyle.Bottom,AutoSize=true,Padding=new(8,6,8,6)};
        var closeBtn=new Button{Text="Close",AutoSize=true,MinimumSize=new Size(80,32)};closeBtn.Click+=(_,_)=>Close();
        bottom.Controls.AddRange([apply,closeBtn]);
        var split=new SplitContainer{Dock=DockStyle.Fill,SplitterDistance=230};
        split.Panel1.Controls.Add(materials);split.Panel2.Controls.Add(review);Controls.AddRange([split,bar,bottom]);
        void Reset(){source=null;concrete=ceb=null;chosen=[];cr=br=[];apply.Enabled=false;review.Clear();}
        materials.ItemCheck+=(_,_)=>Reset();rh.ValueChanged+=(_,_)=>Reset();start.ValueChanged+=(_,_)=>Reset();cement.SelectedIndexChanged+=(_,_)=>Reset();
        read.Click+=(_,_)=>Run(()=>
        {
            Reset();var t=EccentricityWriteForm.ReadTable(model,Concrete);int m=Index(t,"Material");
            materials.Items.Clear();materials.Items.AddRange(t.Rows.Select(r=>r[m]).Distinct(StringComparer.OrdinalIgnoreCase).Cast<object>().ToArray());
            review.Text="Select concrete materials. Changes affect every object using each material. CEB-FIP 2010 parameters require project review.";
        });
        preview.Click+=(_,_)=>Run(()=>
        {
            Reset();source=ReportSource.Read(model);ModelWriteGuard.Model(model,source);
            chosen=materials.CheckedItems.Cast<string>().ToArray();
            concrete=EccentricityWriteForm.ReadTable(model,Concrete);ceb=EccentricityWriteForm.ReadTable(model,Ceb);
            cr=ChangeConcrete(concrete,chosen);br=ChangeCeb(ceb,chosen,(double)rh.Value,(double)start.Value,cement.Text);
            review.Text=$"Materials: {string.Join(", ",chosen)}\r\nCEB-FIP 2010, full integration, strength gain, creep and shrinkage enabled.\r\n"+
                $"RH {rh.Value}%, drying begins at {start.Value} days, cement {cement.Text}.\r\n"+
                "All other table fields and materials are retained. This affects all cases using time-dependent properties.";
            apply.Enabled=true;
        });
        apply.Click+=(_,_)=>Run(()=>
        {
            var s=source??throw new InvalidOperationException("Preview first.");var a=concrete!;var b=ceb!;
            void Guard(){ModelWriteGuard.Model(model,s);ModelWriteGuard.Require(s==ReportSource.Read(model),"Saved model changed. Preview again.");}
            Guard();ModelWriteGuard.Require(EccentricityWriteForm.Same(a,EccentricityWriteForm.ReadTable(model,Concrete))&&
                EccentricityWriteForm.Same(b,EccentricityWriteForm.ReadTable(model,Ceb)),"Material tables changed. Preview again.");
            if(MessageBox.Show(this,"Apply these model-wide material settings? ETABS may apply other pending table edits. Close other table editors and keep a backup. Partial changes can remain on failure.",
                Text,MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            apply.Enabled=false;Guard();Import(Concrete,a,cr);
            // Enabling the law can add rows to the CEB table. Re-read before editing it.
            var now=EccentricityWriteForm.ReadTable(model,Ceb);
            ModelWriteGuard.Require(now.Fields.SequenceEqual(b.Fields),"CEB schema changed. Inspect the partial material edit.");
            var rows=ChangeCeb(now,chosen,(double)rh.Value,(double)start.Value,cement.Text);
            Import(Ceb,now,rows);
            VerifyRows(EccentricityWriteForm.ReadTable(model,Concrete),a,cr,chosen,ConcreteFields.Keys.ToArray());
            VerifyRows(EccentricityWriteForm.ReadTable(model,Ceb),now,rows,chosen,["RelHumid","ShrinkStart","CementType"]);
            review.AppendText("\r\nSettings read back. Review material properties and run analysis explicitly.");
        });
        Shown+=(_,_)=>{try{read.PerformClick();}catch{}};
        UiTheme.Apply(this);
    }
    private static readonly Dictionary<string,string> ConcreteFields=new()
    {["TimeType"]="CEB-FIP 2010",["TimeE"]="Yes",["EFact"]="1",["TimeCreep"]="Yes",
        ["CreepFact"]="1",["TimeShrink"]="Yes",["ShrinkFact"]="1",["CreepType"]="Full Integration"};
    private static int Index(Table t,string name)
    {
        int i=Array.IndexOf(t.Fields,name);
        if(i<0||!t.Importable[i])throw new InvalidDataException($"Missing importable field {name}.");
        return i;
    }
    private static string[][] Change(Table t,string[] names,Dictionary<string,string> values,bool add)
    {
        if(names.Length==0||names.Any(string.IsNullOrWhiteSpace)||names.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=names.Length||
            t.Rows.Any(r=>r.Length!=t.Fields.Length))throw new InvalidDataException("Select unique concrete materials.");
        int m=Index(t,"Material");var fields=values.Select(p=>(i:Index(t,p.Key),p.Value)).ToArray();
        var rows=t.Rows.Select(r=>(string[])r.Clone()).ToList();
        foreach(string name in names)
        {
            var matches=rows.Where(r=>r[m].Equals(name,StringComparison.OrdinalIgnoreCase)).ToArray();
            if(matches.Length>1||matches.Length==0&&!add)throw new InvalidDataException($"Missing or duplicate material {name}.");
            string[] row;
            if(matches.Length==1)row=matches[0];
            else {row=Enumerable.Repeat("",t.Fields.Length).ToArray();row[m]=name;rows.Add(row);}
            foreach(var (i,v) in fields)row[i]=v;
        }
        return rows.ToArray();
    }
    internal static string[][] ChangeConcrete(Table t,string[] names)=>Change(t,names,ConcreteFields,false);
    internal static string[][] ChangeCeb(Table t,string[] names,double humidity,double day,string cement)
    {
        if(!double.IsFinite(humidity)||humidity<20||humidity>99||!double.IsFinite(day)||day<1||
            cement is not ("42.5N" or "42.5R" or "32.5N"))throw new InvalidDataException("Check CEB parameters.");
        return Change(t,names,new(){["RelHumid"]=humidity.ToString("R",CultureInfo.InvariantCulture),
            ["ShrinkStart"]=day.ToString("R",CultureInfo.InvariantCulture),["CementType"]=cement},true);
    }
    private static void VerifyRows(Table actual,Table old,string[][] expected,string[] names,string[] fields)
    {
        ModelWriteGuard.Require(actual.Fields.SequenceEqual(old.Fields),"Material schema changed on readback.");
        int m=Index(actual,"Material");
        foreach(string name in names)
        {
            var a=actual.Rows.Single(r=>r[m].Equals(name,StringComparison.OrdinalIgnoreCase));
            var b=expected.Single(r=>r[m].Equals(name,StringComparison.OrdinalIgnoreCase));
            foreach(string field in fields)
            {
                int i=Index(actual,field);
                bool numeric=double.TryParse(a[i],NumberStyles.Float,CultureInfo.InvariantCulture,out var x)&&
                    double.TryParse(b[i],NumberStyles.Float,CultureInfo.InvariantCulture,out var y)&&ModelWriteGuard.Near(x,y);
                ModelWriteGuard.Require(a[i].Equals(b[i],StringComparison.OrdinalIgnoreCase)||numeric,$"Readback mismatch for {name}/{field}.");
            }
        }
    }
    private void Import(string key,Table t,string[][] rows)
    {
        int v=t.Version;string[] fields=(string[])t.Fields.Clone(),flat=rows.SelectMany(r=>r).ToArray();bool applied=false;
        try
        {
            ModelWriteGuard.Check(model.DatabaseTables.SetTableForEditingArray(key,ref v,ref fields,rows.Length,ref flat),"Stage "+key);
            int fatal=0,errors=0,warnings=0,info=0;string log="";
            int rc=model.DatabaseTables.ApplyEditedTables(true,ref fatal,ref errors,ref warnings,ref info,ref log);
            applied=rc==0;ModelWriteGuard.Require(rc==0&&fatal==0&&errors==0&&warnings==0,"Import requires review: "+log);
        }
        finally{if(!applied)ModelWriteGuard.Check(model.DatabaseTables.CancelTableEditing(),"Cancel table editing");}
    }
    private void Run(Action action)
    {
        try{action();}
        catch(Exception ex){apply.Enabled=false;MessageBox.Show(this,"Stopped. Inspect any partial ETABS edits. "+ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
    }
}
