using System.Drawing.Imaging;
namespace CSiNET8PluginExample1;
internal sealed class ReportDrawingForm:Form
{
    private readonly ReportCapture? selected;
    private readonly PictureBox preview=new(){Dock=DockStyle.Fill,SizeMode=PictureBoxSizeMode.Zoom,BackColor=Color.White};
    private readonly TextBox caption=new(){Width=240},source=new(){Width=300};
    private readonly CheckBox reviewed=new(){Text="Reviewed image, caption, model/drawing revision and association",AutoSize=true},link=new(){Text="Associate with selected result",AutoSize=true};
    private readonly Label info=new(){Dock=DockStyle.Top,Height=44,ForeColor=Color.Maroon};
    private byte[]? original,normalized;private string file="";
    internal ReportDrawing? Drawing{get;private set;}
    internal ReportDrawingForm(ReportCapture? selected)
    {
        this.selected=selected;link.Enabled=selected!=null;Text="Reviewed drawing snapshot — not a native model capture";Size=new(1080,760);MinimumSize=new(680,500);StartPosition=FormStartPosition.CenterParent;
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true};var open=new Button{Text="Choose PNG / JPEG…",AutoSize=true};var add=new Button{Text="Add immutable drawing",AutoSize=true};
        open.Click+=(_,_)=>Open();add.Click+=(_,_)=>AcceptDrawing();
        bar.Controls.AddRange([open,new Label{Text="Caption",AutoSize=true},caption,new Label{Text="Reviewed source / revision",AutoSize=true},source,link,reviewed,add]);
        foreach(var c in new[]{caption,source})c.TextChanged+=(_,_)=>reviewed.Checked=false;
        link.CheckedChanged+=(_,_)=>reviewed.Checked=false;
        Controls.AddRange([preview,bar,info]);info.Text="Select reviewed PNG/JPEG screenshot or detail. No automatic model/drawing identity or engineering approval.";
        FormClosed+=(_,_)=>preview.Image?.Dispose();
    }
    private void Open()
    {
        using var dialog=new OpenFileDialog{Filter="Reviewed drawing PNG or JPEG|*.png;*.jpg;*.jpeg"};
        if(dialog.ShowDialog(this)!=DialogResult.OK)return;
        reviewed.Checked=false;original=normalized=null;preview.Image?.Dispose();preview.Image=null;
        try
        {
            using var input=new FileStream(dialog.FileName,FileMode.Open,FileAccess.Read,FileShare.Read);
            if(input.Length is <1 or >ReportDrawing.MaxBytes)throw new InvalidDataException("File exceeds drawing size limit.");
            using var memory=new MemoryStream();input.CopyTo(memory);var bytes=memory.ToArray();var dimensions=ReportDrawing.ProbeOriginal(bytes);memory.Position=0;
            using var img=Image.FromStream(memory,useEmbeddedColorManagement:false,validateImageData:true);
            if(img.RawFormat.Guid!=ImageFormat.Png.Guid&&img.RawFormat.Guid!=ImageFormat.Jpeg.Guid)throw new InvalidDataException("Only PNG and JPEG supported.");
            if((img.Width,img.Height)!=dimensions||img.Width is <1 or >ReportDrawing.MaxDimension||img.Height is <1 or >ReportDrawing.MaxDimension)throw new InvalidDataException("Image dimensions exceed drawing limit.");
            using var bmp=new Bitmap(img.Width,img.Height,PixelFormat.Format32bppArgb);using(var g=Graphics.FromImage(bmp)){g.Clear(Color.White);g.DrawImage(img,0,0,img.Width,img.Height);}
            using var output=new MemoryStream();bmp.Save(output,ImageFormat.Png);var frozen=output.ToArray();ReportDrawing.ValidatePng(frozen);
            original=bytes;normalized=frozen;file=Path.GetFileName(dialog.FileName);preview.Image=new Bitmap(bmp);info.Text=$"Normalized snapshot {img.Width} × {img.Height} px; source: {file}. Review actual revision and intended association.";
        }catch(Exception ex){MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
    }
    private void AcceptDrawing()
    {
        try{if(original==null||normalized==null)throw new InvalidDataException("Select and review an image.");
            Drawing=ReportDrawing.Take(original,normalized,caption.Text,source.Text,file,link.Checked?selected:null,reviewed.Checked,DateTimeOffset.UtcNow);
            DialogResult=DialogResult.OK;Close();}
        catch(Exception ex){MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
    }
}
