using System.Drawing.Drawing2D;
using System.Globalization;
using static CSiNET8PluginExample1.DetailEngine;
namespace CSiNET8PluginExample1;
internal sealed class BeamCageReviewForm:Form
{
    private readonly (BeamInput Beam,Trial Trial)[] members;private readonly BeamLongitudinalReview.Sheet approved;
    private readonly ComboBox member=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=180},seam=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=100};
    private readonly TextBox lo=new(){Width=80},hi=new(){Width=80},cut=new(){Width=80};
    private readonly CheckBox reviewed=new(){Text="Reviewed native I stations and support/link sheet",AutoSize=true};
    private readonly Button export=new(){Text="Export clipped shapes + register…",AutoSize=true,Enabled=false};
    private readonly PictureBox canvas=new(){Dock=DockStyle.Fill,BackColor=Color.White};private readonly Label state=new(){Dock=DockStyle.Top,Height=55,ForeColor=Color.Maroon};private BeamCageReview.Review? result;
    internal BeamCageReviewForm((BeamInput Beam,Trial Trial)[] members,BeamLongitudinalReview.Sheet sheet)
    {
        this.members=members;approved=sheet;Text="Clipped beam front/end/isometric — NOT FOR CONSTRUCTION";Size=new(1320,830);MinimumSize=new(900,600);StartPosition=FormStartPosition.CenterParent;
        member.Items.AddRange(members.Select(m=>(object)m.Beam.Mark).ToArray());seam.Items.AddRange(["Exact","I-side","J-side"]);seam.SelectedIndex=0;
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true};void Field(string label,Control c){bar.Controls.Add(new Label{Text=label,AutoSize=true});bar.Controls.Add(c);}
        Field("Member",member);Field("From I mm",lo);Field("To I mm",hi);Field("Section at I mm",cut);Field("Seam",seam);
        var build=new Button{Text="Build views",AutoSize=true};build.Click+=(_,_)=>Build();export.Click+=(_,_)=>Save();bar.Controls.AddRange([reviewed,build,export]);
        foreach(var b in new[]{lo,hi,cut})b.TextChanged+=(_,_)=>Dirty();seam.SelectedIndexChanged+=(_,_)=>Dirty();
        member.SelectedIndexChanged+=(_,_)=>{if(member.SelectedIndex<0)return;double l=members[member.SelectedIndex].Beam.Length;lo.Text="0";hi.Text=l.ToString("G17",CultureInfo.CurrentCulture);cut.Text=(l/2).ToString("G17",CultureInfo.CurrentCulture);seam.SelectedIndex=0;Dirty();};
        reviewed.CheckedChanged+=(_,_)=>{if(!reviewed.Checked)Clear();};canvas.Paint+=(_,e)=>Draw(e.Graphics);canvas.Resize+=(_,_)=>canvas.Invalidate();
        Controls.AddRange([canvas,bar,state]);member.SelectedIndex=0;
    }
    private void Clear(){result=null;export.Enabled=false;canvas.Invalidate();}
    private void Dirty(){reviewed.Checked=false;Clear();state.Text="Native I station in mm; clip display only. Choose I/J-side explicitly at demand seam.";}
    static double N(TextBox t)=>double.TryParse(t.Text,NumberStyles.Float,CultureInfo.CurrentCulture,out var v)&&double.IsFinite(v)?v:throw new InvalidDataException("Explicit station required.");
    private void Build(){Clear();try{result=BeamCageReview.Build(members,approved,member.SelectedIndex,N(lo),N(hi),N(cut),seam.Text,reviewed.Checked);export.Enabled=true;state.Text=$"{result.CutBars} section bars; {result.Links} reviewed links visible; {(result.AtLink?"link at cut":"no link at cut")} — geometry only.";canvas.Invalidate();}catch(Exception ex){MessageBox.Show(this,ex.Message,Text);}}
    private void Draw(Graphics g)
    {
        if(result==null)return;float k=Math.Min(canvas.Width/(float)BeamCageReview.Width,canvas.Height/(float)BeamCageReview.Height);if(k<=0)return;
        g.SmoothingMode=SmoothingMode.AntiAlias;g.TranslateTransform((canvas.Width-BeamCageReview.Width*k)/2,(canvas.Height-BeamCageReview.Height*k)/2);g.ScaleTransform(k,k);
        foreach(var l in result.Lines){using var pen=new Pen(ColorTranslator.FromHtml(BeamCageReview.Color(l.Group)),1.5f){DashStyle=l.Dash?DashStyle.Dash:DashStyle.Solid};g.DrawLine(pen,(float)l.A.X,(float)l.A.Y,(float)l.B.X,(float)l.B.Y);}
        foreach(var d in result.Dots){using var brush=new SolidBrush(ColorTranslator.FromHtml(BeamCageReview.Color(d.Group)));g.FillEllipse(brush,(float)(d.P.X-d.Radius),(float)(d.P.Y-d.Radius),(float)(2*d.Radius),(float)(2*d.Radius));}
        using var font=new Font("Arial",10);foreach(var t in result.Labels)g.DrawString(t.Value,font,Brushes.Black,(float)t.X,(float)t.Y-13);
    }
    private void Save(){if(result==null)return;using var dlg=new SaveFileDialog{Filter="Clipped beam review HTML (*.html)|*.html|Standalone vector drawing (*.svg)|*.svg",DefaultExt="html",FileName="Reviewed-clipped-beam"};if(dlg.ShowDialog(this)!=DialogResult.OK)return;string temp=Path.Combine(Path.GetDirectoryName(dlg.FileName)!,Path.GetRandomFileName());try{string ext=dlg.FilterIndex==1?".html":".svg";if(!Path.GetExtension(dlg.FileName).Equals(ext,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Use selected file extension.");File.WriteAllText(temp,dlg.FilterIndex==1?BeamCageReview.Html(result):BeamCageReview.Svg(result));File.Move(temp,dlg.FileName,true);}catch(Exception ex){MessageBox.Show(this,ex.Message,Text);}finally{File.Delete(temp);}}
}
