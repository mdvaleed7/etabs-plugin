using System.Globalization;
using ETABSv1;
using Table=CSiNET8PluginExample1.EccentricityWriteForm.Table;

namespace CSiNET8PluginExample1;

internal sealed class NamedMassSourceForm : Form
{
    private const string Key="Mass Source Definition";
    private static readonly string[] Options=["IncLateral","IncVertical","LumpMass","SourceSelf","SourceAdded",
        "SourceLoads","MoveMass","RatioX","RatioY"];
    private readonly cSapModel model;
    private readonly ComboBox original=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=150};
    private readonly TextBox destination=new(){Width=145};
    private readonly CheckBox makeDefault=new(){Text="Set as default",AutoSize=true};
    private readonly DataGridView grid=new(){Dock=DockStyle.Fill,AllowUserToAddRows=true,AllowUserToDeleteRows=true,
        AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells};
    private readonly TextBox note=new(){Dock=DockStyle.Bottom,Height=115,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Both};
    private readonly Button apply=new(){Text="Apply Reviewed Mass Source to ETABS…",AutoSize=true,MinimumSize=new Size(220,32),Enabled=false,Font=new Font("Segoe UI",9f,FontStyle.Bold)};
    private Table? snapshot;
    private ReportSource? source;
    private string[][]? proposed;
    private (string Pattern, double Factor, double SelfWeight)[]? previewTerms;
    internal NamedMassSourceForm(cSapModel model)
    {
        this.model=model;Text="Named mass sources";Size=new(1150,670);MinimumSize=new(860,520);StartPosition=FormStartPosition.CenterParent;
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Padding=new(8)};
        var read=new Button{Text="1. Read sources",AutoSize=true};var edit=new Button{Text="2. Load source",AutoSize=true};
        var preview=new Button{Text="3. Preview rows",AutoSize=true};
        bar.Controls.AddRange([read,original,new Label{Text="Destination name",AutoSize=true,Margin=new(6,8,2,0)},destination,makeDefault,edit,preview]);
        var bottom=new FlowLayoutPanel{Dock=DockStyle.Bottom,AutoSize=true,Padding=new(8,6,8,6)};
        var closeBtn=new Button{Text="Close",AutoSize=true,MinimumSize=new Size(80,32)};closeBtn.Click+=(_,_)=>Close();
        bottom.Controls.AddRange([apply,closeBtn]);
        Controls.AddRange([grid,note,bar,bottom]);
        void Reset(){source=null;snapshot=null;proposed=null;previewTerms=null;apply.Enabled=false;}
        original.SelectedIndexChanged+=(_,_)=>Reset();destination.TextChanged+=(_,_)=>Reset();makeDefault.CheckedChanged+=(_,_)=>Reset();
        grid.CellBeginEdit+=(_,_)=>Reset();grid.CellValueChanged+=(_,_)=>Reset();grid.RowsRemoved+=(_,_)=>Reset();
        read.Click+=(_,_)=>Run(()=>
        {
            Reset();var t=EccentricityWriteForm.ReadTable(model,Key);int name=Index(t,"Name");
            original.Items.Clear();original.Items.AddRange(t.Rows.Select(r=>r[name]).Distinct(StringComparer.OrdinalIgnoreCase).Cast<object>().ToArray());
            if(original.Items.Count>0)original.SelectedIndex=0;
            note.Text="Select an existing source. Use its name to edit it, or enter a new name to copy it.";
        });
        edit.Click+=(_,_)=>Run(()=>
        {
            Reset();var t=EccentricityWriteForm.ReadTable(model,Key);int name=Index(t,"Name");
            int[] fields=Fields(t);var rows=NamedMassReview.ExpandOptions(t.Fields,t.Rows).Where(r=>Equal(r[name],original.Text)).ToArray();
            ModelWriteGuard.Require(rows.Length>0,"Select an existing source.");
            destination.Text=original.Text;grid.Columns.Clear();
            foreach(int i in fields)grid.Columns.Add(t.Fields[i],t.Fields[i]);
            foreach(var row in rows)grid.Rows.Add(fields.Select(i=>(object)row[i]).ToArray());
            note.Text="Edit the options and load rows. Repeat identical options on every row. Add or remove load rows as needed. Use Set as default only after reviewing the affected cases.";
        });
        preview.Click+=(_,_)=>Run(()=>
        {
            grid.EndEdit();Reset();source=ReportSource.Read(model);ModelWriteGuard.Model(model,source);
            var t=EccentricityWriteForm.ReadTable(model,Key);int[] fields=Fields(t);
            ModelWriteGuard.Require(grid.Columns.Count==fields.Length&&grid.Columns.Cast<DataGridViewColumn>().Select(c=>c.Name)
                .SequenceEqual(fields.Select(i=>t.Fields[i])),"Load the source first.");
            var values=grid.Rows.Cast<DataGridViewRow>().Where(r=>!r.IsNewRow).Select(r=>
                r.Cells.Cast<DataGridViewCell>().Select(c=>c.Value?.ToString()?.Trim()??"").ToArray()).ToArray();
            int n=0;string[] patterns=[];ModelWriteGuard.Check(model.LoadPatterns.GetNameList(ref n,ref patterns),"List patterns");
            ModelWriteGuard.Require(n==patterns.Length,"Incomplete pattern list.");
            proposed=Merge(t,original.Text,destination.Text.Trim(),values,patterns,makeDefault.Checked);
            previewTerms=ReadTerms(t, proposed, destination.Text.Trim());
            snapshot=t;note.Text=$"Source {original.Text} → {destination.Text.Trim()}. {values.Length} row(s). "+
                $"Set default: {makeDefault.Checked}. Review mass components and load factors in ETABS.";
            apply.Enabled=true;
        });
        apply.Click+=(_,_)=>Run(()=>
        {
            var s=source??throw new InvalidOperationException("Preview first.");var t=snapshot!;var rows=proposed!;
            void Guard()
            {
                ModelWriteGuard.Model(model,s);ModelWriteGuard.Require(s==ReportSource.Read(model)&&
                    EccentricityWriteForm.Same(t,EccentricityWriteForm.ReadTable(model,Key)),"Source changed. Preview again.");
                int name=Index(t,"Name"),pattern=Index(t,"LoadPattern");
                var selected=rows.Where(r=>Equal(r[name],destination.Text.Trim())).ToArray();
                int count=0;string[] available=[];ModelWriteGuard.Check(model.LoadPatterns.GetNameList(ref count,ref available),"List patterns");
                ModelWriteGuard.Require(count==available.Length&&selected.All(r=>r[pattern].Length==0||available.Contains(r[pattern],StringComparer.OrdinalIgnoreCase)),
                    "Load patterns changed. Preview again.");
                ModelWriteGuard.Require(previewTerms != null && previewTerms.SequenceEqual(ReadTerms(t, rows, destination.Text.Trim())),
                    "Mass pattern self-weight changed. Preview again.");
            }
            Guard();
            string impact=makeDefault.Checked?"Changing the default may change the mass source used by modal cases. ":"";
            if(MessageBox.Show(this,impact+"Apply the reviewed mass source? Other pending ETABS table edits may also be applied. Keep a backup.",
                Text,MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            Guard();apply.Enabled=false;int v=t.Version;string[] f=(string[])t.Fields.Clone(),flat=rows.SelectMany(r=>r).ToArray();bool applied=false;
            try
            {
                ModelWriteGuard.Check(model.DatabaseTables.SetTableForEditingArray(Key,ref v,ref f,rows.Length,ref flat),"Stage mass source");
                int fatal=0,errors=0,warnings=0,info=0;string log="";
                int rc=model.DatabaseTables.ApplyEditedTables(true,ref fatal,ref errors,ref warnings,ref info,ref log);
                applied=rc==0;ModelWriteGuard.Require(rc==0&&fatal==0&&errors==0&&warnings==0,"Import requires review: "+log);
            }
            finally{if(!applied)ModelWriteGuard.Check(model.DatabaseTables.CancelTableEditing(),"Cancel table editing");}
            var actual=EccentricityWriteForm.ReadTable(model,Key);
            VerifySources(t,rows,actual);
            ModelWriteGuard.Require(previewTerms!.SequenceEqual(ReadTerms(actual, actual.Rows, destination.Text.Trim())),
                "Mass-source factors or self-weight changed on readback. Inspect ETABS.");
            note.AppendText("\r\nAll named sources read back. Check case mass-source assignments separately.");
        });
        Shown+=(_,_)=>{try{read.PerformClick();}catch{}};
        UiTheme.Apply(this);
    }
    internal static void VerifySources(Table t,string[][] rows,Table actual)
    {
        ModelWriteGuard.Require(actual.Fields.SequenceEqual(t.Fields),"Mass schema changed.");
        var expected=NamedMassReview.ExpandOptions(t.Fields,rows);
        var got=NamedMassReview.ExpandOptions(actual.Fields,actual.Rows);
        int name=Index(t,"Name"),pattern=Index(t,"LoadPattern");
        var flags=Options.Take(7).Append("IsDefault").Select(k=>Index(t,k)).ToArray();
        int[] numbers=[Index(t,"RatioX"),Index(t,"RatioY"),Index(t,"Multiplier")];
        bool SameNumber(string a,string b)=>a==b||
            double.TryParse(a,NumberStyles.Float,CultureInfo.InvariantCulture,out var x)&&
            double.TryParse(b,NumberStyles.Float,CultureInfo.InvariantCulture,out var y)&&ModelWriteGuard.Near(x,y);
        var remaining=got.ToDictionary(r=>(r[name],r[pattern]));
        foreach(var row in expected)
            ModelWriteGuard.Require(remaining.Remove((row[name],row[pattern]),out var match)&&
                flags.All(i=>IsYes(row[i])==IsYes(match[i]))&&numbers.All(i=>SameNumber(row[i],match[i])),
                "Mass readback mismatch for "+row[name]+" / "+row[pattern]+". Inspect ETABS.");
        ModelWriteGuard.Require(remaining.Count==0,"Unexpected mass-source terms. Inspect ETABS.");
    }

    private (string Pattern, double Factor, double SelfWeight)[] ReadTerms(Table table, string[][] rows, string target)
    {
        int name = Index(table, "Name"), pattern = Index(table, "LoadPattern"), factor = Index(table, "Multiplier");
        var selected = rows.Where(r => Equal(r[name], target)).ToArray();
        if (selected.Length == 0) throw new InvalidDataException("Missing named mass source.");
        bool On(string key) => IsYes(selected[0][Index(table, key)]);
        var terms = selected.Where(r => r[pattern].Length != 0).Select(r =>
        {
            double sw = double.NaN;
            ModelWriteGuard.Check(model.LoadPatterns.GetSelfWTMultiplier(r[pattern], ref sw), "Read self-weight for " + r[pattern]);
            return (Pattern: r[pattern], Factor: double.Parse(r[factor], NumberStyles.Float, CultureInfo.InvariantCulture), SelfWeight: sw);
        }).OrderBy(t => t.Pattern, StringComparer.Ordinal).ToArray();
        var (valid, overlap) = SetupReviewMath.InspectMass(On("SourceSelf"), On("SourceAdded"), On("SourceLoads"), terms);
        ModelWriteGuard.Require(valid, "NOT CHECKED: invalid mass-source terms or self-weight multipliers.");
        ModelWriteGuard.Require(!overlap, "Element mass and a selected load pattern both include self-weight.");
        return terms;
    }
    private static bool Equal(string a,string b)=>string.Equals(a,b,StringComparison.OrdinalIgnoreCase);
    private static bool IsYes(string s)=>Equal(s,"Yes")||Equal(s,"True")||s=="1";
    private static bool Flag(string s)=>IsYes(s)||Equal(s,"No")||Equal(s,"False")||s=="0";
    private static int Index(Table t,string key)
    {
        int i=Array.IndexOf(t.Fields,key);
        if(i<0||!t.Importable[i])throw new InvalidDataException("Missing importable field "+key);
        return i;
    }
    private static int[] Fields(Table t)=>new[]{Index(t,"Name")}.Concat(Options.Select(k=>Index(t,k)))
        .Concat([Index(t,"LoadPattern"),Index(t,"Multiplier")]).ToArray();
    internal static string[][] Merge(Table t,string original,string destination,string[][] values,string[] patterns,bool makeDefault=false)
    {
        int[] fields=Fields(t);int name=fields[0],pattern=fields[^2],factor=fields[^1];
        bool copy=!Equal(original,destination);
        if(string.IsNullOrWhiteSpace(original)||string.IsNullOrWhiteSpace(destination)||destination.Length>64||values.Length==0||
            values.Any(r=>r.Length!=fields.Length)||!t.Rows.Any(r=>Equal(r[name],original))||
            copy&&t.Rows.Any(r=>Equal(r[name],destination)))throw new InvalidDataException("Check source names and rows.");
        var existing=NamedMassReview.ExpandOptions(t.Fields,t.Rows);
        var rows=existing.Where(r=>copy||!Equal(r[name],original)).ToList();
        var template=existing.First(r=>Equal(r[name],original));var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if(values.Any(v=>Enumerable.Range(1,7).Any(i=>!Flag(v[i])))||
            Enumerable.Range(8,2).Any(i=>!double.TryParse(values[0][i],NumberStyles.Float,CultureInfo.InvariantCulture,out var d)||!double.IsFinite(d)||d<0)||
            values.Length>1&&values.Any(v=>v[^2].Length==0))
            throw new InvalidDataException("Check Yes/No options, nonnegative ratios and load rows.");
        bool On(string key)=>IsYes(values[0][Array.IndexOf(Options,key)+1]);
        if(!On("IncLateral")&&!On("IncVertical")||!On("SourceSelf")&&!On("SourceAdded")&&
            !(On("SourceLoads")&&values.Any(v=>v[^2].Length>0)))
            throw new InvalidDataException("Select a mass direction and at least one mass component.");
        bool positive = false;
        foreach(var v in values)
        {
            if(Enumerable.Range(1,Options.Length).Any(i=>!Equal(v[i],values[0][i])))
                throw new InvalidDataException("Repeat the same source options on every row.");
            string p=v[^2];
            if (p.Length > 0)
            {
                if (!On("SourceLoads") || !patterns.Contains(p, StringComparer.OrdinalIgnoreCase) || !seen.Add(p) ||
                    !double.TryParse(v[^1], NumberStyles.Float, CultureInfo.InvariantCulture, out var f) || !double.IsFinite(f) || f < 0)
                    throw new InvalidDataException("Enable load mass and use unique existing patterns with nonnegative finite factors.");
                positive |= f > 0;
            }
            else if (v[^1].Length > 0 && (!double.TryParse(v[^1], NumberStyles.Float, CultureInfo.InvariantCulture, out var orphan) || orphan != 0))
                throw new InvalidDataException("A mass factor requires a corresponding load pattern.");
            var previous=existing.FirstOrDefault(r=>Equal(r[name],original)&&Equal(r[pattern],p));
            var row=(string[])(previous??template).Clone();row[name]=destination;
            int guid=Array.IndexOf(t.Fields,"GUID");if((copy||previous==null)&&guid>=0)row[guid]="";
            int def=Array.IndexOf(t.Fields,"IsDefault");if(copy&&def>=0)row[def]="No";
            for(int i=1;i<fields.Length;i++)row[fields[i]]=v[i];
            rows.Add(row);
        }
        if (On("SourceLoads") && !positive) throw new InvalidDataException("Load mass needs a positive pattern factor.");
        if(makeDefault)
        {
            int def=Index(t,"IsDefault");
            foreach(var row in rows)row[def]=Equal(row[name],destination)?"Yes":"No";
        }
        return rows.ToArray();
    }
    private void Run(Action action)
    {
        try{action();}catch(Exception ex){apply.Enabled=false;MessageBox.Show(this,"Stopped. Inspect any partial edits. "+ex.Message,Text,
            MessageBoxButtons.OK,MessageBoxIcon.Warning);}
    }
}
