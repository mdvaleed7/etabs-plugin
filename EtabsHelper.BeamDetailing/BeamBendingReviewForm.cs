using System.ComponentModel;
using System.Data;
using System.Drawing.Drawing2D;
using System.Globalization;
using static CSiNET8PluginExample1.BeamBendingReview;
using static CSiNET8PluginExample1.DetailEngine;
namespace CSiNET8PluginExample1;
internal sealed class BeamBendingReviewForm:Form
{
    private sealed class Edit
    {
        [Category("Shape")]public Shape Shape{get;set;}
        [Category("Main only")]public double StartExtension{get;set;}
        [Category("Main only")]public double EndExtension{get;set;}
        [Category("Tie only")]public double TieTangent{get;set;}
        [Category("Hoop only")]public double W{get;set;}
        [Category("Hoop only")]public double H{get;set;}
        [Category("Hoop only")]public double CornerRadius{get;set;}
        [Category("Hoop only")]public double Gap{get;set;}
        [Category("Start bend/hook")]public double StartTurn{get;set;}
        [Category("Start bend/hook")]public double StartRadius{get;set;}
        [Category("Start bend/hook")]public double StartTail{get;set;}
        [Category("End bend/hook")]public double EndTurn{get;set;}
        [Category("End bend/hook")]public double EndRadius{get;set;}
        [Category("End bend/hook")]public double EndTail{get;set;}
        [Category("Reviewed")]public double RoundIncrement{get;set;}
        [Category("Reviewed")]public bool SeparateTieReviewed{get;set;}
        [Category("Reviewed")]public string Evidence{get;set;}="";
        internal Input Value()=>new(Shape,StartExtension,EndExtension,TieTangent,W,H,CornerRadius,Gap,StartTurn,StartRadius,StartTail,EndTurn,EndRadius,EndTail,RoundIncrement,SeparateTieReviewed,Evidence);
    }
    private readonly (BeamInput Beam,Trial Trial)[] members;private readonly BeamDrawingPackage.Plan? package;
    private readonly Item[] roster;private readonly Edit[] inputs;private readonly BeamLongitudinalReview.Sheet source;private readonly double density;
    private readonly ListBox list=new(){Dock=DockStyle.Fill,HorizontalScrollbar=true};
    private readonly PropertyGrid props=new(){Dock=DockStyle.Fill,ToolbarVisible=false};
    private readonly PictureBox drawing=new(){Dock=DockStyle.Fill,BackColor=Color.White};
    private readonly DataGridView table=new(){Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells};
    private readonly CheckBox reviewed=new(){Text="Reviewed every shape, source, extensions/hooks and separate ties",AutoSize=true};
    private readonly Button export=new(){Text="Export shape and BBS HTML…",AutoSize=true,Enabled=false},xlsx=new(){Text="Export numeric schedule + basis…",AutoSize=true,Enabled=false},grouped=new(){Text="Export grouped drawing package ZIP…",AutoSize=true,Enabled=false};
    private readonly Label info=new(){Dock=DockStyle.Top,Height=58,ForeColor=Color.Maroon};private Cut? preview;private Sheet? result;
    internal BeamBendingReviewForm((BeamInput Beam,Trial Trial)[] members,BeamLongitudinalReview.Sheet source,BeamDrawingPackage.Plan? package=null)
    {
        this.members=members;this.package=package;this.source=source;roster=Roster(members,source);density=double.Parse((string)source.Basis.Rows.Cast<DataRow>().Single(r=>(string)r[0]=="Steel density kg/m³")[1],CultureInfo.InvariantCulture);
        inputs=roster.Select(r=>new Edit{StartExtension=r.Role==Role.Main?double.NaN:0,EndExtension=r.Role==Role.Main?double.NaN:0}).ToArray();
        Text="Reviewed beam BBS — NOT FOR CONSTRUCTION";Size=new(1380,830);MinimumSize=new(920,610);StartPosition=FormStartPosition.CenterParent;
        foreach(var r in roster)list.Items.Add($"{r.Id} • {r.Member} • {r.Role} • {r.Count}T{r.Dia}");
        var left=new SplitContainer{Dock=DockStyle.Left,Width=450,Orientation=Orientation.Horizontal,Height=600,SplitterDistance=190};
        left.Panel1.Controls.Add(list);left.Panel2.Controls.Add(props);
        var tabs=new TabControl{Dock=DockStyle.Fill};tabs.TabPages.Add(new TabPage("Shape"){Controls={drawing}});tabs.TabPages.Add(new TabPage("Full schedule"){Controls={table}});
        var bar=new FlowLayoutPanel{Dock=DockStyle.Bottom,AutoSize=true};var single=new Button{Text="Preview selected",AutoSize=true};var build=new Button{Text="Build complete BBS",AutoSize=true};
        single.Click+=(_,_)=>Preview();build.Click+=(_,_)=>Build();export.Click+=(_,_)=>Save();xlsx.Click+=(_,_)=>SaveWorkbook();grouped.Click+=(_,_)=>SavePackage();bar.Controls.AddRange([single,reviewed,build,export,xlsx,grouped]);
        list.SelectedIndexChanged+=(_,_)=>SelectRow();props.PropertyValueChanged+=(_,_)=>Dirty();reviewed.CheckedChanged+=(_,_)=>{if(!reviewed.Checked)Clear();};
        drawing.Paint+=(_,e)=>Draw(e.Graphics);drawing.Resize+=(_,_)=>drawing.Invalidate();
        var note=new Label{Dock=DockStyle.Top,Height=67,ForeColor=Color.Maroon,Text="All lengths are centreline tangents in mm, bend turns signed degrees, radii centreline (not inside). Main tangent is nominal interval plus two explicit low/high chainage extensions. Hoop requires W/H, corner radius, top seam gap and two inward hooks. Extra internal tie requires explicit reviewed arrangement. No default anchorage/hook/code/fabrication allowance."};
        Controls.AddRange([tabs,left,bar,info,note]);list.SelectedIndex=0;
    }
    private void SelectRow(){int i=list.SelectedIndex;if(i<0)return;var r=roster[i];props.SelectedObject=inputs[i];info.Text=$"{r.Id}: {r.Member} | {r.Count} T{r.Dia} | interval {r.Interval} | nominal {r.Nominal} | hoop W/H {r.W}/{r.H} | density {density}";preview=null;drawing.Invalidate();}
    private void Clear(){result=null;export.Enabled=xlsx.Enabled=grouped.Enabled=false;table.DataSource=null;}
    private void Dirty(){reviewed.Checked=false;preview=null;drawing.Invalidate();Clear();}
    private void Preview(){int i=list.SelectedIndex;if(i<0)return;try{preview=Measure(roster[i],inputs[i].Value(),density);info.Text=$"Geometry {preview.Geometric:0.###} mm; scheduled {preview.Rounded:0.###} mm; total {preview.Metres:0.###} m; {preview.Kg:0.###} kg. NOT FOR CONSTRUCTION.";drawing.Invalidate();}catch(Exception ex){preview=null;drawing.Invalidate();MessageBox.Show(this,ex.Message,Text);}}
    private void Build(){Clear();try{if(!reviewed.Checked)throw new InvalidDataException("Confirm complete reviewed inputs.");for(int i=0;i<roster.Length;i++)try{Measure(roster[i],inputs[i].Value(),density);}catch(Exception ex){list.SelectedIndex=i;throw new InvalidDataException(roster[i].Id+": "+ex.Message);}result=BeamBendingReview.Build(roster,inputs.Select(x=>x.Value()).ToArray(),density,source,true);table.DataSource=result.Schedule;export.Enabled=xlsx.Enabled=true;grouped.Enabled=package!=null;}catch(Exception ex){MessageBox.Show(this,ex.Message,Text);}}
    private void Draw(Graphics g){if(preview==null)return;var pts=preview.Parts.SelectMany(x=>x.Points).ToArray();double x=pts.Min(p=>p.X),y=pts.Min(p=>p.Y),w=pts.Max(p=>p.X)-x,h=pts.Max(p=>p.Y)-y,pad=Math.Max(10,Math.Max(w,h)*.06);double k=Math.Min((drawing.Width-30)/(w+2*pad),(drawing.Height-40)/(h+2*pad));if(k<=0)return;g.SmoothingMode=SmoothingMode.AntiAlias;PointF P(P p)=>new((float)(15+(p.X-x+pad)*k),(float)(20+(y+h+pad-p.Y)*k));foreach(var s in preview.Parts){using var pen=new Pen(s.Kind=="Bend"?Color.DarkOrange:Color.MidnightBlue,2);g.DrawLines(pen,s.Points.Select(P).ToArray());}}
    private void SaveWorkbook()
    {
        if(result==null)return;using var dialog=new SaveFileDialog{Filter="Numeric BBS and reviewed basis (*.xlsx)|*.xlsx",FileName="Reviewed-BBS",DefaultExt="xlsx"};
        if(dialog.ShowDialog(this)!=DialogResult.OK)return;string temp=Path.Combine(Path.GetDirectoryName(dialog.FileName)!,Path.GetRandomFileName());
        try{using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write))WriteWorkbook(output,result);File.Move(temp,dialog.FileName,true);}
        catch(Exception ex){MessageBox.Show(this,ex.Message,Text);}
        finally{File.Delete(temp);}
    }
    private void Save(){if(result==null)return;using var dialog=new SaveFileDialog{Filter="Reviewed BBS graphical HTML (*.html)|*.html|Selected reviewed shape SVG (*.svg)|*.svg",FileName="Reviewed-BBS"};if(dialog.ShowDialog(this)!=DialogResult.OK)return;string temp=Path.Combine(Path.GetDirectoryName(dialog.FileName)!,Path.GetRandomFileName());try{string ext=dialog.FilterIndex==1?".html":".svg";if(!Path.GetExtension(dialog.FileName).Equals(ext,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Use selected file extension.");if(dialog.FilterIndex==2&&list.SelectedIndex<0)throw new InvalidDataException("Select a reviewed shape.");File.WriteAllText(temp,dialog.FilterIndex==1?Html(result):Svg(result.Cuts[list.SelectedIndex]));File.Move(temp,dialog.FileName,true);}catch(Exception ex){MessageBox.Show(this,ex.Message,Text);}finally{File.Delete(temp);}}
    private void SavePackage()
    {
        if(result==null||package==null)return;
        if(MessageBox.Show(this,"Export selected exact source group only? Representative section cuts are at each native demand-zone midpoint, with full-span front/isometric views. The combined DXF contains translated review views; no link is inferred at a cut. NOT FOR CONSTRUCTION.",Text,MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        using var d=new SaveFileDialog{Filter="Reviewed beam drawing package (*.zip)|*.zip",DefaultExt="zip",FileName="Reviewed-selected-beam-package"};
        if(d.ShowDialog(this)!=DialogResult.OK)return;
        string temp=Path.Combine(Path.GetDirectoryName(d.FileName)!,Path.GetRandomFileName());
        try
        {
            if(!Path.GetExtension(d.FileName).Equals(".zip",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Use ZIP extension.");
            BeamDrawingPackage.Entry[] files;
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write))files=BeamDrawingPackage.Write(output,package,members,source,result,true);
            File.Move(temp,d.FileName,true);MessageBox.Show(this,$"Saved {files.Length} review files, including combined DXF, vector SVGs, schedules and checksum manifest.",Text);
        }
        catch(Exception ex){MessageBox.Show(this,ex.Message,Text);}
        finally{File.Delete(temp);}
    }
}
