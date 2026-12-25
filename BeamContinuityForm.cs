using System.Globalization;
using static CSiNET8PluginExample1.BeamContinuityReview;
namespace CSiNET8PluginExample1;
internal sealed class BeamContinuityForm:Form
{
    private readonly TextBox rule=new(){Dock=DockStyle.Fill,Multiline=true,WordWrap=false,AcceptsTab=true,ScrollBars=ScrollBars.Both},pair=new(){Dock=DockStyle.Fill,Multiline=true,WordWrap=false,AcceptsTab=true,ScrollBars=ScrollBars.Both};
    private readonly TextBox alignment=new(){Width=310},cover=new(){Width=70};
    private readonly CheckBox lap=new(){Text="Existing straight two-span lap option",AutoSize=true},reviewed=new(){Text="Reviewed physical local section alignment, terminal covers, code/length basis and paths",AutoSize=true};
    private readonly DataGridView result=new(){Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells};
    private readonly Label status=new(){Dock=DockStyle.Bottom,Height=60};
    private readonly Button export=new(){Text="Alternative schedule + basis…",AutoSize=true,Enabled=false},svg=new(){Text="Export longitudinal SVG…",AutoSize=true,Enabled=false};
    private Result? current;
    internal BeamContinuityForm(MixedBeamBbsReview.MemberSheet[] members,BeamDrawingPackage.Plan plan)
    {
        Text="Reviewed straight beam chain continuity / lap options";Size=new(1200,770);MinimumSize=new(900,600);
        var tabs=new TabControl{Dock=DockStyle.Fill};
        tabs.TabPages.Add(new TabPage("Reviewed limits TSV"){Controls={rule,new Label{Dock=DockStyle.Top,Height=72,Text="8 tab-separated fields per actual through diameter: diameter mm | reviewed I embed mm | J embed mm | lap mm | stock mm | adopted clause / engineer evidence | permitted lap window start mm | end mm. Use NA for window bounds for continuous option only. Confirm splice location, confinement and staggering in evidence."}}});
        tabs.TabPages.Add(new TabPage("Actual source bar IDs"){Controls={new TextBox{Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Both,Text=string.Join(Environment.NewLine,members.SelectMany(m=>m.Roster.Where(r=>r.Group=="Through").Select(r=>$"{m.Source.Beam.Mark}/{r.Item.Id} | {r.Face} | layer {r.Layer} | T{r.Item.Dia} | Y {r.Y} | Z {r.Z}")))}}});
        tabs.TabPages.Add(new TabPage("Explicit lap pairs TSV"){Controls={pair,new Label{Dock=DockStyle.Top,Height=55,Text="Two tab-separated exact source IDs per row: left member/bar ID | right member/bar ID. All through bars once; existing straight offset paths only. Blank for automatic exact-lane continuous stock pieces."}}});
        tabs.TabPages.Add(new TabPage("Alternative through schedule"){Controls={result}});
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,Padding=new(8),AutoSize=true};
        bar.Controls.AddRange([new Label{Text="Reviewed alignment / offsets and adopted basis",AutoSize=true},alignment,new Label{Text="Outer end cover mm",AutoSize=true},cover,lap,reviewed]);
        var build=new Button{Text="Build reviewed option",AutoSize=true};bar.Controls.AddRange([build,export,svg]);
        void Clear(){current=null;result.DataSource=null;export.Enabled=svg.Enabled=false;}
        foreach(var t in new[]{rule,pair,alignment,cover})t.TextChanged+=(_,_)=>{reviewed.Checked=false;Clear();};
        lap.CheckedChanged+=(_,_)=>{reviewed.Checked=false;Clear();};reviewed.CheckedChanged+=(_,_)=>{if(!reviewed.Checked)Clear();};
        static string[][] Rows(string text,int count){var lines=text.Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries).Select(x=>x.Split('\t').Select(v=>v.Trim()).ToArray()).ToArray();if(lines.Any(x=>x.Length!=count||x.Any(string.IsNullOrWhiteSpace)))throw new InvalidDataException("Invalid TSV field count or missing evidence.");return lines;}
        static double N(string text)=>double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double n)&&double.IsFinite(n)?n:throw new InvalidDataException("Use finite invariant numeric input.");
        build.Click+=(_,_)=>{Clear();try{var rules=Rows(rule.Text,8).Select(x=>new Rule(int.Parse(x[0],CultureInfo.InvariantCulture),N(x[1]),N(x[2]),N(x[3]),N(x[4]),x[5],x[6]=="NA"?null:N(x[6]),x[7]=="NA"?null:N(x[7]))).ToArray();
            var pairs=Rows(pair.Text,2).Select(x=>new Pair(x[0],x[1])).ToArray();current=BeamContinuityReview.Build(members,plan,rules,pairs,lap.Checked,N(cover.Text),alignment.Text,reviewed.Checked);result.DataSource=current.Register;tabs.SelectedIndex=3;export.Enabled=svg.Enabled=true;status.Text="Alternative through schedule only; do not add to original member BBS. Actual straight geometry checked; code/fabrication and support congestion NOT CHECKED.";}catch(Exception ex){status.Text=ex.Message;}};
        export.Click+=(_,_)=>{if(current!=null)ScheduleExport.Save(this,current.Register,current.Basis);};
        svg.Click+=(_,_)=>{if(current==null)return;using var d=new SaveFileDialog{Filter="SVG drawing|*.svg",FileName="beam-continuity-option.svg"};if(d.ShowDialog(this)!=DialogResult.OK)return;try{if(!System.IO.Path.GetExtension(d.FileName).Equals(".svg",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Use SVG extension.");File.WriteAllText(d.FileName,current.Svg);}catch(Exception ex){status.Text=ex.Message;}};
        Controls.AddRange([tabs,bar,status]);status.Text="Same-direction, same-section aligned actual cages only; straight paths; user-reviewed lengths mandatory.";
    }
}
