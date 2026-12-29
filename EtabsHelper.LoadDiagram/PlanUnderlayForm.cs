using System.Diagnostics;
using System.Drawing.Imaging;
using System.Globalization;

namespace CSiNET8PluginExample1;

internal sealed class PlanUnderlayForm : Form
{
    private readonly PictureBox picture=new(){Dock=DockStyle.Fill,SizeMode=PictureBoxSizeMode.Zoom,BackColor=Color.DimGray};
    private readonly ComboBox levels=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=150};
    private readonly TextBox[] xy=[new(){Text="0",Width=70},new(){Text="0",Width=70},
        new(){Text="0",Width=70},new(){Text="0",Width=70}];
    private readonly NumericUpDown page=new(){Minimum=1,Maximum=9999,Value=1,Width=65};
    private readonly Label points=new(){AutoSize=true,Text="Choose an image or PDF page, then click two known points."};
    private PointF? p1,p2;
    private byte[] png=[];
    private string name="";
    internal PlanUnderlay? Result {get;private set;}
    internal double[] CopyLevels {get;private set;}=[];
    private readonly (string Name,double ElevationM)[] floors;
    internal PlanUnderlayForm((string Name,double ElevationM)[] floors)
    {
        this.floors=floors;Text="Architectural plan underlay";Size=new(1050,730);
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Padding=new(8)};
        var open=new Button{Text="Open image / PDF…",AutoSize=true};var ok=new Button{Text="Use underlay",AutoSize=true};
        bar.Controls.AddRange([open,new Label{Text="PDF page",AutoSize=true},page,new Label{Text="Storey",AutoSize=true},levels]);
        foreach(string f in floors.Select(f=>f.Name))levels.Items.Add(f);
        if(levels.Items.Count>0)levels.SelectedIndex=0;
        var bottom=new FlowLayoutPanel{Dock=DockStyle.Bottom,AutoSize=true,Padding=new(8)};
        var copyLevels=new Button{Text="Copy alignment to storeys…",AutoSize=true};
        bottom.Controls.AddRange([new Label{Text="Point 1 global X, Y (m)",AutoSize=true},xy[0],xy[1],
            new Label{Text="Point 2 global X, Y (m)",AutoSize=true},xy[2],xy[3],copyLevels,ok,
            new Button{Text="Cancel",DialogResult=DialogResult.Cancel}]);
        var caption=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true};caption.Controls.Add(points);
        Controls.AddRange([picture,bottom,caption,bar]);CancelButton=(Button)bottom.Controls[^1];
        copyLevels.Click+=(_,_)=>Run(()=>
        {
            using var dialog=new Form{Text="Copy this alignment",Size=new(370,440),StartPosition=FormStartPosition.CenterParent};
            var list=new CheckedListBox{Dock=DockStyle.Fill,CheckOnClick=true};
            var choices=floors.Where(f=>f.Name!=levels.Text).ToArray();
            foreach(var f in choices)list.Items.Add(f.Name,CopyLevels.Contains(Math.Round(f.ElevationM*1000,0,MidpointRounding.AwayFromZero)));
            var done=new Button{Text="Use selected storeys",Dock=DockStyle.Bottom,DialogResult=DialogResult.OK};
            dialog.Controls.AddRange([list,done]);
            if(dialog.ShowDialog(this)==DialogResult.OK)
                CopyLevels=choices.Where(f=>list.CheckedItems.Contains(f.Name)).Select(f=>Math.Round(f.ElevationM*1000,0,MidpointRounding.AwayFromZero)).ToArray();
        });
        levels.SelectedIndexChanged+=(_,_)=>CopyLevels=[];
        open.Click+=(_,_)=>Run(()=>
        {
            using var dialog=new OpenFileDialog{Filter="Plans (*.png;*.jpg;*.jpeg;*.pdf)|*.png;*.jpg;*.jpeg;*.pdf"};
            if(dialog.ShowDialog(this)!=DialogResult.OK)return;
            byte[] bytes=LoadPlan(dialog.FileName,(int)page.Value);
            using var stream=new MemoryStream(bytes);using var image=Image.FromStream(stream);
            if(image.Width>12000||image.Height>12000||(long)image.Width*image.Height>40000000)
                throw new InvalidDataException("Use a plan image below 40 megapixels.");
            var copy=new Bitmap(image);picture.Image?.Dispose();picture.Image=copy;
            using var buffer=new MemoryStream();copy.Save(buffer,ImageFormat.Png);png=buffer.ToArray();
            name=Path.GetFileName(dialog.FileName)+(Path.GetExtension(dialog.FileName).Equals(".pdf",StringComparison.OrdinalIgnoreCase)?$" page {page.Value}":"");
            p1=p2=null;UpdatePoints();
        });
        picture.MouseClick+=(_,e)=>
        {
            if(picture.Image==null)return;
            var rect=ImageRect(picture.ClientSize,picture.Image.Size);
            if(!rect.Contains(e.Location))return;
            var p=new PointF((e.X-rect.X)*picture.Image.Width/rect.Width,(e.Y-rect.Y)*picture.Image.Height/rect.Height);
            if(p1==null||p2!=null){p1=p;p2=null;}else p2=p;
            UpdatePoints();picture.Invalidate();
        };
        picture.Paint+=(_,e)=>
        {
            if(picture.Image==null)return;var r=ImageRect(picture.ClientSize,picture.Image.Size);
            foreach(var p in new[]{p1,p2})if(p.HasValue)
            {
                float x=r.X+p.Value.X*r.Width/picture.Image.Width,y=r.Y+p.Value.Y*r.Height/picture.Image.Height;
                e.Graphics.DrawEllipse(Pens.Red,x-5,y-5,10,10);
            }
        };
        ok.Click+=(_,_)=>Run(()=>
        {
            if(picture.Image==null||p1==null||p2==null||levels.SelectedIndex<0)throw new InvalidDataException("Load a plan and click two points.");
            double[] v=xy.Select(t=>double.TryParse(t.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out var n)&&double.IsFinite(n)
                ?n:throw new InvalidDataException("Enter finite global coordinates in metres.")).ToArray();
            if(Math.Abs(v[0]-v[2])+Math.Abs(v[1]-v[3])<1e-6||
                Math.Abs(p1.Value.X-p2.Value.X)+Math.Abs(p1.Value.Y-p2.Value.Y)<2)
                throw new InvalidDataException("Use two distinct, well-separated points.");
            Result=new(Math.Round(floors[levels.SelectedIndex].ElevationM*1000,0,MidpointRounding.AwayFromZero),
                png,picture.Image.Width,picture.Image.Height,p1.Value.X,p1.Value.Y,p2.Value.X,p2.Value.Y,
                v[0]*1000,v[1]*1000,v[2]*1000,v[3]*1000,name);
            DialogResult=DialogResult.OK;
        });
        FormClosed+=(_,_)=>picture.Image?.Dispose();
    }
    private void UpdatePoints()=>points.Text=$"Point 1: {p1?.ToString()??"click"}   Point 2: {p2?.ToString()??"click"}  ·  enter their global coordinates below.";
    internal static RectangleF ImageRect(Size box,Size image)
    {
        float scale=Math.Min((float)box.Width/image.Width,(float)box.Height/image.Height);
        float w=image.Width*scale,h=image.Height*scale;return new((box.Width-w)/2,(box.Height-h)/2,w,h);
    }
    private static byte[] LoadPlan(string path,int page)
    {
        if(new FileInfo(path).Length>100*1024*1024)throw new InvalidDataException("Plan file exceeds 100 MB.");
        if(!Path.GetExtension(path).Equals(".pdf",StringComparison.OrdinalIgnoreCase))return File.ReadAllBytes(path);
        string dir=Path.Combine(Path.GetTempPath(),"EtabsPlan-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
        try
        {
            string output=Path.Combine(dir,"page");
            var info=new ProcessStartInfo("pdftoppm"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true};
            foreach(string a in new[]{"-f",page.ToString(CultureInfo.InvariantCulture),"-l",page.ToString(CultureInfo.InvariantCulture),
                "-scale-to","2400","-png","-singlefile",Path.GetFullPath(path),output})info.ArgumentList.Add(a);
            using var process=Process.Start(info)??throw new IOException("PDF converter could not start.");
            var error=process.StandardError.ReadToEnd();process.WaitForExit();
            if(process.ExitCode!=0||!File.Exists(output+".png"))throw new IOException("PDF conversion failed. Install pdftoppm or use a PNG/JPEG. "+error);
            return File.ReadAllBytes(output+".png");
        }
        catch(System.ComponentModel.Win32Exception ex){throw new IOException("PDF import needs pdftoppm on PATH. PNG and JPEG work directly.",ex);}
        finally{Directory.Delete(dir,true);}
    }
    private void Run(Action action)
    {
        try{action();}catch(Exception ex){MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
    }
}
