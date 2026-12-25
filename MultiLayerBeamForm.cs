using System.ComponentModel;
using System.Data;
using System.Drawing.Drawing2D;
using System.Globalization;
using static CSiNET8PluginExample1.DetailEngine;
using static CSiNET8PluginExample1.MultiLayerBeamReview;
namespace CSiNET8PluginExample1;
internal sealed class MultiLayerBeamForm:Form
{
    private sealed class Edit
    {
        [Category("Geometry")]public int Cover{get;set;}
        [Category("Geometry")]public int Link{get;set;}
        [Category("Geometry")]public double HorizontalClear{get;set;}
        [Category("Geometry")]public double VerticalClear{get;set;}
        [Category("Layers")]public bool ShareLastLayer{get;set;}
        [Category("Layers"),DisplayName("Minimum depth:preferred layers")]public string DepthPreferences{get;set;}="";
        [Category("Layers")]public int MaxLayers{get;set;}=3;
        [Category("Layers")]public string ThroughOptions{get;set;}="";
        [Category("Layers")]public string ExtraOptions{get;set;}="";
        [Category("Layers"),DisplayName("Minimum width:max bars table")]public string WidthLimits{get;set;}="";
        [Category("Continuous")]public double MinimumTopArea{get;set;}
        [Category("Continuous")]public double MinimumBottomArea{get;set;}
        [Category("Continuous")]public int MinimumBarCount{get;set;}=2;
        [Category("Reviewed")]public string Evidence{get;set;}="";
        static int Int(string s)=>int.TryParse(s.Trim(),out var v)?v:throw new InvalidDataException("Explicit integer required.");
        internal Policy Value()=>new(Cover,Link,HorizontalClear,VerticalClear,MaxLayers,ThroughOptions.Split(',').Select(Int).ToArray(),ExtraOptions.Split(',').Select(Int).ToArray(),ReadLimits(WidthLimits,40),MinimumTopArea,MinimumBottomArea,MinimumBarCount,Evidence,ShareLastLayer,string.IsNullOrWhiteSpace(DepthPreferences)?null:ReadLimits(DepthPreferences,6));
    }
    private readonly BeamInput beam;private readonly string source;private readonly Edit opts;
    private readonly DataGridView additions=Grid(),layers=Grid(),results=Grid(true);
    private readonly ComboBox zone=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=140};
    private readonly PictureBox canvas=new(){Dock=DockStyle.Fill,BackColor=Color.White};
    private readonly CheckBox reviewed=new(){Text="Reviewed geometry, continuous area/count, added demands and entered layers",AutoSize=true};
    private readonly Button bbs=new(){Text="Reviewed mixed BBS…",AutoSize=true,Enabled=false};
    internal MixedBeamBbsReview.MemberSheet? AcceptedBbs {get;private set;}
    private readonly Button export=new(){Text="Export mixed sections + register + source…",AutoSize=true,Enabled=false};
    private readonly TabControl tabs=new(){Dock=DockStyle.Fill};private readonly Label state=new(){Dock=DockStyle.Bottom,Height=45,ForeColor=Color.Maroon};private Review? result;
    static DataGridView Grid(bool ro=false)=>new(){Dock=DockStyle.Fill,ReadOnly=ro,AllowUserToAddRows=false,AllowUserToDeleteRows=false,RowHeadersVisible=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells};
    static void Cols(DataGridView g,params string[] names){foreach(string n in names){int i=g.Columns.Add(n,n);g.Columns[i].SortMode=DataGridViewColumnSortMode.NotSortable;}}
    static string C(DataGridViewRow r,int i)=>r.Cells[i].Value?.ToString()??"";
    static double N(string s)=>double.TryParse(s,NumberStyles.Float,CultureInfo.CurrentCulture,out double v)&&double.IsFinite(v)?v:throw new InvalidDataException("Explicit finite value required.");
    internal MultiLayerBeamForm(BeamInput beam,Options previous,string source,int? link)
    {
        this.beam=beam;this.source=source;
        int[] d=[8,10,12,16,20,25,32];opts=new(){Cover=previous.Cover,Link=link??previous.MinLink,HorizontalClear=previous.Horizontal,VerticalClear=previous.Vertical,
            ThroughOptions=string.Join(",",d.Where(v=>v>=previous.MinThrough&&v<=previous.MaxThrough)),ExtraOptions=string.Join(",",d.Where(v=>v>=previous.MinExtra&&v<=previous.MaxExtra)),WidthLimits="0:"+previous.LayerLimit};
        var zs=Envelopes(beam);
        Text="Mixed-diameter multilayer reinforcement trial — NOT FOR CONSTRUCTION";Size=new(1350,830);MinimumSize=new(900,620);StartPosition=FormStartPosition.CenterParent;
        var props=new PropertyGrid{Dock=DockStyle.Fill,ToolbarVisible=false,SelectedObject=opts};props.PropertyValueChanged+=(_,_)=>Dirty();
        Cols(additions,"Zone (native I)","Top source","Bottom source","Shear source","Torsion L","Torsion T","Reviewed top add mm²","Reviewed bottom add mm²","Allocation / zero-add evidence");
        for(int i=0;i<6;i++)additions.Columns[i].ReadOnly=true;
        foreach(var z in zs)additions.Rows.Add(z.Name,z.Top.Top,z.Bottom.Bottom,z.Shear.Shear,z.TorsionL,z.TorsionT,"","","");
        Cols(layers,"Group","Top layers outside→inside","Bottom layers outside→inside");layers.Columns[0].ReadOnly=true;
        layers.Rows.Add("Continuous through","","");foreach(var z in zs)layers.Rows.Add(z.Name+" extra","-","-");
        void Tab(string name,Control content){var tab=new TabPage(name);tab.Controls.Add(content);tabs.TabPages.Add(tab);}
        Tab("1 Geometry and reviewed options",props);Tab("2 Source/added demands",additions);Tab("3 Manual/auto layers",layers);
        var view=new Panel{Dock=DockStyle.Fill};view.Controls.Add(canvas);var row=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true};row.Controls.AddRange([new Label{Text="Section at zone",AutoSize=true},zone]);view.Controls.Add(row);zone.Items.AddRange(zs.Select(z=>(object)z.Name).ToArray());zone.SelectedIndex=0;
        Tab("4 Sections",view);Tab("5 Trial register",results);
        var note=new Label{Dock=DockStyle.Top,Height=72,ForeColor=Color.Maroon,Text=$"{beam.Mark} {beam.Width:G9}×{beam.Depth:G9} mm. Width table e.g. 0:6;400:8. Layers e.g. 20,16,20;16,16 (left-right bars, outside→inside layers); - = none. Continuous through fixed across I-middle-J. Added areas independently reviewed. Single-member geometric area/spacing only; no link/code/model approval; separate reviewed individual BBS available."};
        var bar=new FlowLayoutPanel{Dock=DockStyle.Bottom,AutoSize=true};var auto=new Button{Text="Find bounded feasible layers",AutoSize=true};var check=new Button{Text="Review entered layers",AutoSize=true};
        auto.Click+=(_,_)=>Automatic();check.Click+=(_,_)=>Verify();export.Click+=(_,_)=>Save();bbs.Click+=(_,_)=>OpenBbs();var profile=new Button{Text="Layer preferences…",AutoSize=true};
        profile.Click+=(_,_)=>{
            try
            {
                var settings=BeamLayerPreferences.Edit(Handle,beam.Width,beam.Depth,opts.WidthLimits,opts.DepthPreferences,opts.ShareLastLayer);
                if(settings==null)return;
                opts.WidthLimits=settings.Width;opts.DepthPreferences=settings.Depth;opts.ShareLastLayer=settings.Share;
                props.Refresh();Dirty();
            }catch(Exception ex){MessageBox.Show(this,ex.Message,Text);}
        };
        bar.Controls.AddRange([profile,auto,reviewed,check,export,bbs]);
        additions.CellValueChanged+=(_,_)=>Dirty();layers.CellValueChanged+=(_,_)=>Dirty();zone.SelectedIndexChanged+=(_,_)=>canvas.Invalidate();canvas.Paint+=(_,e)=>Draw(e.Graphics);canvas.Resize+=(_,_)=>canvas.Invalidate();
        reviewed.CheckedChanged+=(_,_)=>{if(!reviewed.Checked)Clear();};Controls.AddRange([tabs,state,bar,note]);
    }
    private void Clear(){result=null;export.Enabled=bbs.Enabled=false;results.DataSource=null;canvas.Invalidate();}
    private void Dirty(){reviewed.Checked=false;Clear();state.Text="Review changed inputs before accepting trial.";}
    private Addition[] Add(){if(!additions.EndEdit())throw new InvalidDataException("Finish input edits.");return additions.Rows.Cast<DataGridViewRow>().Select(r=>new Addition(N(C(r,6)),N(C(r,7)),C(r,8))).ToArray();}
    private MultiLayerBeamReview.Cage Layers(){if(!layers.EndEdit())throw new InvalidDataException("Finish layer edits.");return new(Parse(C(layers.Rows[0],1)),Parse(C(layers.Rows[0],2)),Enumerable.Range(1,3).Select(i=>Parse(C(layers.Rows[i],1))).ToArray(),Enumerable.Range(1,3).Select(i=>Parse(C(layers.Rows[i],2))).ToArray());}
    private async void Automatic()
    {
        Clear();try
        {
            if(!reviewed.Checked)throw new InvalidDataException("Confirm reviewed geometry and demand allocation before search.");
            var p=opts.Value();var a=Add();Enabled=false;
            var cage=await Task.Run(()=>Auto(beam,p,a));if(IsDisposed)return;
            layers.Rows[0].Cells[1].Value=Format(cage.TopThrough);layers.Rows[0].Cells[2].Value=Format(cage.BottomThrough);
            for(int i=0;i<3;i++){layers.Rows[i+1].Cells[1].Value=Format(cage.TopExtra[i]);layers.Rows[i+1].Cells[2].Value=Format(cage.BottomExtra[i]);}
            Dirty();tabs.SelectedIndex=2;state.Text="Bounded feasible candidate inserted; edit/review exact layers, then confirm. No optimality or infeasibility proof.";
        }catch(Exception ex){if(!IsDisposed)MessageBox.Show(this,ex.Message,Text);}
        finally{if(!IsDisposed)Enabled=true;}
    }
    private void Verify(){Clear();try{var p=opts.Value();var a=Add();var c=Layers();result=Build(beam,p,a,c,source,reviewed.Checked);results.DataSource=result.Summary;export.Enabled=bbs.Enabled=true;tabs.SelectedIndex=3;canvas.Invalidate();state.Text="Reviewed areas/geometry met only. Mixed shapes have a separate exact individual BBS route; code/actual design NOT CHECKED.";}catch(Exception ex){MessageBox.Show(this,ex.Message,Text);}}
    private void OpenBbs(){if(result==null)return;using var d=new MixedBeamBbsForm(new(beam,opts.Value(),Add(),Layers(),source));if(d.ShowDialog(this)==DialogResult.OK&&d.Accepted!=null){AcceptedBbs=d.Accepted;DialogResult=DialogResult.OK;Close();}}
    private void Draw(Graphics g)
    {
        if(result==null||zone.SelectedIndex<0)return;var s=result.Sections[zone.SelectedIndex];double scale=Math.Min((canvas.Width-60)/result.Width,(canvas.Height-70)/result.Depth);if(scale<=0)return;
        float x=(float)((canvas.Width-result.Width*scale)/2),y=35;g.SmoothingMode=SmoothingMode.AntiAlias;g.DrawRectangle(Pens.Gray,x,y,(float)(result.Width*scale),(float)(result.Depth*scale));
        foreach(var b in s.Bars){using var brush=new SolidBrush(b.Group=="Through"?Color.MidnightBlue:Color.DarkOrange);float d=(float)(b.Dia*scale);g.FillEllipse(brush,x+(float)(b.Y*scale)-d/2,y+(float)((result.Depth-b.Z)*scale)-d/2,d,d);}
        g.DrawString($"{s.Name} | Top {s.TopArea:0.#} / Bottom {s.BottomArea:0.#} mm² | blue through / orange extra",Font,Brushes.Black,4,4);
    }
    private void Save(){if(result==null)return;using var dlg=new SaveFileDialog{Filter="Mixed multilayer review HTML (*.html)|*.html",DefaultExt="html",FileName="Mixed-layer-review"};if(dlg.ShowDialog(this)!=DialogResult.OK)return;string temp=Path.Combine(Path.GetDirectoryName(dlg.FileName)!,Path.GetRandomFileName());try{File.WriteAllText(temp,Html(result));File.Move(temp,dlg.FileName,true);}catch(Exception ex){MessageBox.Show(this,ex.Message,Text);}finally{File.Delete(temp);}}
}
