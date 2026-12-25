using System.ComponentModel;
using System.Data;
using System.Drawing.Drawing2D;
using static CSiNET8PluginExample1.BeamBendingReview;
using static CSiNET8PluginExample1.MixedBeamBbsReview;
namespace CSiNET8PluginExample1;
internal sealed class MixedBeamBbsForm:Form
{
    private sealed class Geometry
    {
        public string INativeSupport{get;set;}="";public double IWidthMm{get;set;}public bool IFreeEnd{get;set;}
        public string JNativeSupport{get;set;}="";public double JWidthMm{get;set;}public bool JFreeEnd{get;set;}
        public double FirstLinkCentreOffsetMm{get;set;}public double LastLinkCentreOffsetMm{get;set;}
        public double IPitchMm{get;set;}public double MiddlePitchMm{get;set;}public double JPitchMm{get;set;}
        public int SeparateTiesPerPlane{get;set;}public double DensityKgM3{get;set;}=7850;
        public string ReviewedSupportAndTieBasis{get;set;}="";
        public Supports Value()=>new(INativeSupport,IWidthMm,IFreeEnd,JNativeSupport,JWidthMm,JFreeEnd,FirstLinkCentreOffsetMm,LastLinkCentreOffsetMm,[IPitchMm,MiddlePitchMm,JPitchMm],SeparateTiesPerPlane,ReviewedSupportAndTieBasis);
    }
    private sealed class ShapeEdit
    {
        public Shape Shape{get;set;}
        public double StartExtension{get;set;}public double EndExtension{get;set;}
        public double TieTangent{get;set;}public double W{get;set;}public double H{get;set;}
        public double CornerRadius{get;set;}public double Gap{get;set;}
        public double StartTurn{get;set;}public double StartRadius{get;set;}public double StartTail{get;set;}
        public double EndTurn{get;set;}public double EndRadius{get;set;}public double EndTail{get;set;}
        public double RoundIncrement{get;set;}public bool SeparateTieReviewed{get;set;}
        public string Evidence{get;set;}="";
        internal Input Value()=>new(Shape,StartExtension,EndExtension,TieTangent,W,H,CornerRadius,Gap,StartTurn,StartRadius,StartTail,EndTurn,EndRadius,EndTail,RoundIncrement,SeparateTieReviewed,Evidence);
        internal ShapeEdit Copy()=> (ShapeEdit)MemberwiseClone();
    }
    private readonly Source source;private readonly Geometry geometry=new();private readonly PropertyGrid geo=new(){Dock=DockStyle.Fill,ToolbarVisible=false},shape=new(){Dock=DockStyle.Fill,ToolbarVisible=false};
    private readonly ListBox marks=new(){Dock=DockStyle.Fill,HorizontalScrollbar=true};
    private readonly PictureBox picture=new(){Dock=DockStyle.Fill,BackColor=Color.White};
    private readonly DataGridView schedule=new(){Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells};
    private readonly CheckBox reviewed=new(){Text="Reviewed every individual shape, extension, support and separate link/tie geometry",AutoSize=true};
    private readonly Label status=new(){Dock=DockStyle.Bottom,Height=54};
    private readonly Button accept=new(){Text="Accept member for mixed group package",AutoSize=true,Enabled=false},export=new(){Text="Export reviewed member ZIP…",AutoSize=true,Enabled=false};
    private BarItem[] roster=[];private ShapeEdit[] edits=[];private Cut? preview;private MemberSheet? result;
    internal MemberSheet? Accepted {get;private set;}
    public MixedBeamBbsForm(Source source)
    {
        this.source=source;Text="Mixed multilayer individual BBS — reviewed geometric shapes";
        Size=new(1350,820);MinimumSize=new(930,600);StartPosition=FormStartPosition.CenterParent;
        geo.SelectedObject=geometry;
        var left=new SplitContainer{Dock=DockStyle.Left,Width=465,Orientation=Orientation.Horizontal,SplitterDistance=220};left.Panel1.Controls.Add(marks);left.Panel2.Controls.Add(shape);
        var tabs=new TabControl{Dock=DockStyle.Fill};tabs.TabPages.Add(new TabPage("Support / link geometry"){Controls={geo}});tabs.TabPages.Add(new TabPage("Selected cut shape"){Controls={picture}});tabs.TabPages.Add(new TabPage("Individual BBS"){Controls={schedule}});
        var tools=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Padding=new(4)};
        void Btn(string name,Action act){var b=new Button{Text=name,AutoSize=true};b.Click+=(_,_)=>{try{act();}catch(Exception ex){status.Text=ex.Message;}};tools.Controls.Add(b);}
        Btn("Prepare actual mixed roster",()=>{Prepare();tabs.SelectedIndex=1;});
        Btn("Preview selected shape",()=>{int k=marks.SelectedIndex;if(k<0)throw new InvalidDataException("Select bar.");preview=Measure(roster[k].Item,edits[k].Value(),geometry.DensityKgM3);picture.Invalidate();tabs.SelectedIndex=1;status.Text=$"{preview.Item.Id}: analytic centreline {preview.Geometric:0.###} mm; scheduled {preview.Rounded:0.###} mm; not fabrication." ;});
        Btn("Copy reviewed shape to matching role/dia",()=>{int k=marks.SelectedIndex;if(k<0)throw new InvalidDataException("Select source shape.");if(MessageBox.Show(this,"Copy shape fields to all identical role/diameter rows? Review their different nominal intervals, physical geometry and individual evidence again.","Reviewed shape copy",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;for(int i=0;i<roster.Length;i++)if(i!=k&&roster[i].Item.Role==roster[k].Item.Role&&roster[i].Item.Dia==roster[k].Item.Dia){edits[i]=edits[k].Copy();edits[i].Evidence="";}Clear();});
        tools.Controls.Add(reviewed);Btn("Build reviewed individual BBS",()=>{Clear(false);if(roster.Length==0)throw new InvalidDataException("Prepare roster first.");result=Build(source,geometry.Value(),roster.Select((a,k)=>(a.Item.Id,edits[k].Value())).ToDictionary(x=>x.Id,x=>x.Item2),geometry.DensityKgM3,reviewed.Checked);schedule.DataSource=result.Schedule;tabs.SelectedIndex=2;accept.Enabled=export.Enabled=true;status.Text="Complete reviewed geometric BBS. No automatic code anchorage/curtailment or fabrication approval.";});
        tools.Controls.AddRange([export,accept]);accept.Click+=(_,_)=>{if(result!=null){Accepted=result;DialogResult=DialogResult.OK;Close();}};
        export.Click+=(_,_)=>Save();
        geo.PropertyValueChanged+=(_,_)=>{roster=[];edits=[];marks.Items.Clear();shape.SelectedObject=null;Clear();};
        shape.PropertyValueChanged+=(_,_)=>Clear();reviewed.CheckedChanged+=(_,_)=>{if(!reviewed.Checked)Clear(false);};
        marks.SelectedIndexChanged+=(_,_)=>{int k=marks.SelectedIndex;shape.SelectedObject=k<0?null:edits[k];if(k>=0){var a=roster[k];status.Text=$"{a.Item.Id} | {a.Item.Role} | {a.Item.Count} T{a.Item.Dia} | native I {a.Item.Interval} | nominal {a.Item.Nominal} | hoop W/H {a.Item.W}/{a.Item.H}";}preview=null;picture.Invalidate();};
        picture.Paint+=(_,e)=>Draw(e.Graphics);picture.Resize+=(_,_)=>picture.Invalidate();Controls.AddRange([tabs,left,tools,status]);status.Text="Enter actual I/J support widths and names (zero only reviewed free end), offsets, independent pitch/tie counts and evidence. Shape extensions are native I/J, not automatically code anchorage.";
    }
    private void Clear(bool uncheck=true){if(uncheck)reviewed.Checked=false;result=null;preview=null;schedule.DataSource=null;accept.Enabled=export.Enabled=false;picture.Invalidate();}
    private void Prepare(){Clear();var r=Roster(source,geometry.Value());roster=r;edits=r.Select(a=>new ShapeEdit{StartExtension=a.Item.Role==Role.Main?double.NaN:0,EndExtension=a.Item.Role==Role.Main?double.NaN:0,W=a.Item.Role==Role.Hoop?a.Item.W!.Value:0,H=a.Item.Role==Role.Hoop?a.Item.H!.Value:0}).ToArray();marks.Items.Clear();foreach(var a in r)marks.Items.Add($"{a.Item.Id}: {a.Item.Count} T{a.Item.Dia} {a.Item.Interval}");marks.SelectedIndex=0;}
    private void Draw(Graphics g)
    {
        if(preview==null)return;var pts=preview.Parts.SelectMany(p=>p.Points).ToArray();double x=pts.Min(p=>p.X),y=pts.Min(p=>p.Y),w=pts.Max(p=>p.X)-x,h=pts.Max(p=>p.Y)-y,pad=Math.Max(10,Math.Max(w,h)*.06);double k=Math.Min((picture.Width-30)/(w+2*pad),(picture.Height-40)/(h+2*pad));if(k<=0)return;
        g.SmoothingMode=SmoothingMode.AntiAlias;PointF P(P p)=>new((float)(15+(p.X-x+pad)*k),(float)(20+(y+h+pad-p.Y)*k));foreach(var p in preview.Parts){using var pen=new Pen(p.Kind=="Bend"?Color.DarkOrange:Color.MidnightBlue,2);g.DrawLines(pen,p.Points.Select(P).ToArray());}
    }
    private void Save(){if(result==null)return;using var d=new SaveFileDialog{Filter="Reviewed mixed member ZIP|*.zip",FileName="mixed-member-bbs.zip"};if(d.ShowDialog(this)!=DialogResult.OK)return;string temp=Path.Combine(Path.GetDirectoryName(d.FileName)!,Path.GetRandomFileName());try{if(!Path.GetExtension(d.FileName).Equals(".zip",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Use ZIP extension.");using(var f=File.Create(temp))Package(f,[result],null);File.Move(temp,d.FileName,true);}catch(Exception ex){status.Text=ex.Message;}finally{File.Delete(temp);}}
}
