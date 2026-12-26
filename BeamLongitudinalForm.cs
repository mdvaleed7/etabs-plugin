using System.Globalization;
using System.Drawing.Drawing2D;
using static CSiNET8PluginExample1.DetailEngine;
namespace CSiNET8PluginExample1;
internal sealed class BeamLongitudinalForm:Form
{
    private readonly (BeamInput Beam,Trial Trial)[] items;private readonly BeamDrawingPackage.Plan? package;
    private readonly DataGridView supports=Grid(),links=Grid(),schedule=Grid(true),basis=Grid(true);
    private readonly TextBox source=new(){Width=260},density=new(){Width=80,Text="7850"};
    private readonly CheckBox reviewed=new(){Text="Reviewed support/link dimensions and source",AutoSize=true};
    private readonly Button export=new(){Text="Export HTML / DXF / SVG…",AutoSize=true,Enabled=false},register=new(){Text="Export quantities + basis…",AutoSize=true,Enabled=false},bbs=new(){Text="Reviewed BBS shapes…",AutoSize=true,Enabled=false},clip=new(){Text="Front / end / isometric clip…",AutoSize=true,Enabled=false};
    private readonly PictureBox canvas=new(){Dock=DockStyle.Fill,BackColor=Color.White};
    private readonly TabControl tabs=new(){Dock=DockStyle.Fill};
    private BeamLongitudinalReview.Sheet? sheet;
    static DataGridView Grid(bool ro=false)=>new(){Dock=DockStyle.Fill,ReadOnly=ro,AllowUserToAddRows=false,AllowUserToDeleteRows=false,RowHeadersVisible=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells};
    static void Cols(DataGridView g,params string[] names){foreach(string c in names){int i=g.Columns.Add(c,c);g.Columns[i].SortMode=DataGridViewColumnSortMode.NotSortable;}}
    static string C(DataGridViewRow r,int i)=>r.Cells[i].Value?.ToString()??"";
    static double N(string s)=>double.TryParse(s,NumberStyles.Float,CultureInfo.CurrentCulture,out var v)&&double.IsFinite(v)?v:throw new InvalidDataException("Explicit finite input required.");
    internal BeamLongitudinalForm((BeamInput Beam,Trial Trial)[] items,string reference,BeamDrawingPackage.Plan? package=null)
    {
        this.items=items;this.package=package;source.Text=reference;Text="Reviewed longitudinal beam drawing — NOT FOR CONSTRUCTION";Size=new(1250,780);MinimumSize=new(850,600);StartPosition=FormStartPosition.CenterParent;
        Cols(supports,"Chainage mm","Support mark","Width mm","Terminal free end?","Reviewed source");supports.Columns[0].ReadOnly=true;
        double x=0;supports.Rows.Add("0");foreach(var b in items){x+=b.Beam.Length;supports.Rows.Add(x.ToString("G17",CultureInfo.CurrentCulture));}
        Cols(links,"Beam","First link offset from clear face mm","Last link offset mm","Prior reviewed two-leg cut mm (optional)","Cut source");links.Columns[0].ReadOnly=true;
        foreach(var b in items)links.Rows.Add(b.Beam.Mark);
        void Tab(string name,Control c){var p=new TabPage(name);p.Controls.Add(c);tabs.TabPages.Add(p);}
        Tab("1 Supports",supports);Tab("2 Link offsets",links);Tab("3 Drawing",canvas);Tab("4 Quantities",schedule);Tab("5 Source",basis);
        var note=new Label{Dock=DockStyle.Top,Height=58,ForeColor=Color.Maroon,Text="Review actual support widths, or zero only at terminal free end, and explicit first/last link offsets from clear faces. Main bars are nominal demand intervals only. No anchorage/hook/lap/fabrication approval."};
        var bar=new FlowLayoutPanel{Dock=DockStyle.Bottom,AutoSize=true};var build=new Button{Text="Build reviewed sheet",AutoSize=true};build.Click+=(_,_)=>Build();
        clip.Click+=(_,_)=>{if(sheet!=null){using var dialog=new BeamCageReviewForm(items,sheet);dialog.ShowDialog(this);}};
        bbs.Click+=(_,_)=>{if(sheet!=null){try{using var form=new BeamBendingReviewForm(items,sheet,package);form.ShowDialog(this);}catch(Exception ex){MessageBox.Show(this,ex.Message,Text);}}};
        export.Click+=(_,_)=>SaveDrawing();register.Click+=(_,_)=>{if(sheet!=null)ScheduleExport.Save(this,sheet.Schedule,sheet.Basis);};
        bar.Controls.AddRange([new Label{Text="Source/revision",AutoSize=true},source,new Label{Text="Density kg/m³",AutoSize=true},density,reviewed,build,clip,bbs,export,register]);
        foreach(var g in new[]{supports,links})g.CellValueChanged+=(_,_)=>Dirty();source.TextChanged+=(_,_)=>Dirty();density.TextChanged+=(_,_)=>Dirty();reviewed.CheckedChanged+=(_,_)=>{if(!reviewed.Checked)Clear();};
        canvas.Paint+=(_,e)=>Draw(e.Graphics);canvas.Resize+=(_,_)=>canvas.Invalidate();Controls.AddRange([tabs,bar,note]);
    }
    private void Clear(){sheet=null;export.Enabled=register.Enabled=bbs.Enabled=clip.Enabled=false;schedule.DataSource=basis.DataSource=null;canvas.Invalidate();}
    private void Dirty(){reviewed.Checked=false;Clear();}
    private void Build()
    {
        Clear();try
        {
            if(!supports.EndEdit()||!links.EndEdit())throw new InvalidDataException("Finish inputs.");
            var s=supports.Rows.Cast<DataGridViewRow>().Select(r=>new BeamLongitudinalReview.Support(C(r,1),N(C(r,2)),C(r,3).Trim().ToUpperInvariant() switch{"YES"=>true,"NO"=>false,_=>throw new InvalidDataException("Free end Yes or No required.")},C(r,4))).ToArray();
            var l=links.Rows.Cast<DataGridViewRow>().Select(r=>new BeamLongitudinalReview.LinkInput(N(C(r,1)),N(C(r,2)),string.IsNullOrWhiteSpace(C(r,3))?null:N(C(r,3)),C(r,4))).ToArray();
            sheet=BeamLongitudinalReview.Build(items,s,l,source.Text,N(density.Text),reviewed.Checked);schedule.DataSource=sheet.Schedule;basis.DataSource=sheet.Basis;tabs.SelectedIndex=2;export.Enabled=register.Enabled=bbs.Enabled=clip.Enabled=true;canvas.Invalidate();
        }catch(Exception ex){MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
    }
    private void Draw(Graphics g)
    {
        if(sheet==null)return;double k=Math.Min((canvas.Width-20)/(sheet.Right-sheet.Left),(canvas.Height-20)/(sheet.Top-sheet.Bottom));if(k<=0)return;g.SmoothingMode=SmoothingMode.AntiAlias;
        PointF P(double x,double y)=>new((float)(10+(x-sheet.Left)*k),(float)(10+(sheet.Top-y)*k));
        foreach(var l in sheet.Lines){using var pen=new Pen(l.Layer.StartsWith("TOP")?Color.MidnightBlue:l.Layer.StartsWith("BOTTOM")?Color.DarkOrange:Color.Gray);g.DrawLine(pen,P(l.X1,l.Y1),P(l.X2,l.Y2));}
        foreach(var l in sheet.Labels)g.DrawString(l.Text,Font,Brushes.Black,P(l.X,l.Y));
    }
    private void SaveDrawing()
    {
        if(sheet==null)return;using var dialog=new SaveFileDialog{Filter="Reviewed HTML (*.html)|*.html|2D DXF mm (*.dxf)|*.dxf|Standalone SVG (*.svg)|*.svg",FileName="Reviewed-longitudinal"};
        if(dialog.ShowDialog(this)!=DialogResult.OK)return;string temp=Path.Combine(Path.GetDirectoryName(dialog.FileName)!,Path.GetRandomFileName());
        try{string ext=dialog.FilterIndex switch{1=>".html",2=>".dxf",_=>".svg"};if(!Path.GetExtension(dialog.FileName).Equals(ext,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Use selected file extension.");File.WriteAllText(temp,dialog.FilterIndex switch{1=>BeamLongitudinalReview.Html(sheet),2=>BeamLongitudinalReview.Dxf(sheet),_=>BeamLongitudinalReview.Svg(sheet)});File.Move(temp,dialog.FileName,true);}
        catch(Exception ex){MessageBox.Show(this,ex.Message,Text);}
        finally{File.Delete(temp);}
    }
}
