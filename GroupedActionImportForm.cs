using System.Data;
using ETABSv1;
using static CSiNET8PluginExample1.GroupedActionImport;
namespace CSiNET8PluginExample1;
internal sealed class GroupedActionImportForm:Form
{
    private readonly TextBox mapping=new(){Dock=DockStyle.Fill,Multiline=true,WordWrap=false,AcceptsTab=true,ScrollBars=ScrollBars.Both},keys=new(){Dock=DockStyle.Fill,Multiline=true,WordWrap=false,AcceptsTab=true,ScrollBars=ScrollBars.Both};
    private readonly CheckBox reviewed=new(){Text="Reviewed exact physical mapping, actual local axes, selected cases and Bottom/Top stations",AutoSize=true};
    private readonly Label status=new(){Dock=DockStyle.Bottom,Height=65};
    private readonly DataGridView grid=new(){Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells};
    private readonly Button use=new(){Text="Accept reviewed captured actions",Enabled=false,AutoSize=true};
    private Capture? result;
    internal Capture? Accepted{get;private set;}
    internal GroupedActionImportForm(cSapModel model,Target[] targets)
    {
        Text="Read-only exact grouped ETABS actions";Size=new(1250,760);MinimumSize=new(900,580);
        var tabs=new TabControl{Dock=DockStyle.Fill};
        tabs.TabPages.Add(new TabPage("Expected reviewed members"){Controls={new TextBox{Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Both,Text=string.Join(Environment.NewLine,targets.Select(t=>$"{t.Member} | {t.Story} | {t.Kind} | {t.Width} × {t.Depth} mm"))}}});
        tabs.TabPages.Add(new TabPage("Native identity mapping TSV"){Controls={mapping,new Label{Dock=DockStyle.Top,Height=75,Text="Four tab-separated fields: reviewed member ID | exact ETABS unique column object ID OR pier label | complete native physical IDs comma-separated (frame:<ID> OR area:<ID>, all pier wall areas) | reviewed mapping + local-axis evidence. No duplicate physical ownership. Individual wall-boundary and circular-column import not supported; use manual evidence."}}});
        tabs.TabPages.Add(new TabPage("Exact cases / stations TSV"){Controls={keys,new Label{Dock=DockStyle.Top,Height=65,Text="Three tab-separated fields: exact Finished linear-static output case | Single Value/0 | Bottom or Top. Cases must already be selected in ETABS. No solver, flag, output selection or model change. Multi-step, response-spectrum, combos and envelopes held."}}});
        tabs.TabPages.Add(new TabPage("Captured original signed actions"){Controls={grid}});
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Padding=new(8)};var read=new Button{Text="Read verified exact actions",AutoSize=true};bar.Controls.AddRange([reviewed,read,use]);
        void Reset(){result=null;grid.DataSource=null;use.Enabled=false;}
        mapping.TextChanged+=(_,_)=>{reviewed.Checked=false;Reset();};keys.TextChanged+=(_,_)=>{reviewed.Checked=false;Reset();};reviewed.CheckedChanged+=(_,_)=>{if(!reviewed.Checked)Reset();};
        static string[][] Lines(string txt,int n){var v=txt.Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries).Select(l=>l.Split('\t').Select(s=>s.Trim()).ToArray()).ToArray();if(v.Any(x=>x.Length!=n||x.Any(string.IsNullOrWhiteSpace)))throw new InvalidDataException("Incomplete exact TSV input.");return v;}
        read.Click+=(_,_)=>{Reset();try{
            var maps=Lines(mapping.Text,4).Select(x=>new Mapping(x[0],x[1],x[2].Split(',').Select(s=>s.Trim()).ToArray(),x[3])).ToArray();
            var expected=Lines(keys.Text,3).Select(x=>new GroupedConfinementReview.Key(x[0],x[1],x[2])).ToArray();
            result=ReadVerified(new GroupedActionNativePort(model),targets,maps,expected,reviewed.Checked);
            var t=new DataTable("Original signed grouped static actions");foreach(string h in new[]{"Member","Case","Step","Station","P kN","V2 kN","V3 kN","T kNm","M2 kNm","M3 kNm","Exact source/axes"})t.Columns.Add(h,typeof(object));
            foreach(var a in result.Actions)t.Rows.Add(a.Member,a.Key.Case,a.Key.Step,a.Key.Station,a.P,a.V2,a.V3,a.T,a.M2,a.M3,a.Basis);
            grid.DataSource=t;tabs.SelectedIndex=3;use.Enabled=true;status.Text=result.Actions.Length+" exact concurrent original local action rows; repeated model/force read matched. Review native axes/source before accepting. No code capacity inferred.";
        }catch(Exception ex){status.Text=ex.Message;}};
        use.Click+=(_,_)=>{if(result!=null&&MessageBox.Show(this,"Accept this immutable reviewed source snapshot into group rows? Manual edits require clearing the imported snapshot first.","Confirm captured actions",MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes){Accepted=result;DialogResult=DialogResult.OK;Close();}};
        Controls.AddRange([tabs,bar,status]);status.Text="Use saved locked analyzed model and explicitly selected exact linear-static cases only. Read twice without changing model or ETABS output state.";
    }
}
