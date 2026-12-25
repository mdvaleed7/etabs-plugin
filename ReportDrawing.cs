using System.Drawing.Imaging;
using System.Net;
using System.Security.Cryptography;

namespace CSiNET8PluginExample1;

internal sealed record ReportDrawing(string Caption, string Mime, string Base64, string ImageHash)
{
    internal const int MaxBytes = 12 * 1024 * 1024;
    internal string Digest => ReportEvidence.Digest(Caption, Mime, [[ImageHash]]);
    internal static ReportDrawing Read(string path)
    {
        using var file = File.OpenRead(path);
        if (file.Length is <= 0 or > MaxBytes) throw new InvalidDataException("Drawing must be at most 12 MB.");
        using var bytes = new MemoryStream();
        file.CopyTo(bytes);
        if (bytes.Length > MaxBytes) throw new InvalidDataException("Drawing exceeds 12 MB.");
        bytes.Position = 0;
        using var image = Image.FromStream(bytes, false, true);
        string mime = image.RawFormat.Guid == ImageFormat.Png.Guid ? "png" :
            image.RawFormat.Guid == ImageFormat.Jpeg.Guid ? "jpeg" : throw new InvalidDataException("Use PNG or JPEG drawings.");
        if ((long)image.Width * image.Height > 24_000_000) throw new InvalidDataException("Drawing exceeds 24 megapixels.");
        var data = bytes.ToArray();
        return new(Path.GetFileName(path), mime, Convert.ToBase64String(data), Convert.ToHexString(SHA256.HashData(data)));
    }

    internal Bitmap Preview()
    {
        using var stream = new MemoryStream(Convert.FromBase64String(Base64));
        using var image = Image.FromStream(stream, false, true);
        return new Bitmap(image);
    }

    internal void WriteHtml(TextWriter writer)
    {
        writer.WriteLine($"<p>{WebUtility.HtmlEncode(Caption)} · Drawing SHA256={ImageHash}</p>");
        writer.WriteLine($"<img alt=\"{WebUtility.HtmlEncode(Caption)}\" style=\"max-width:100%;max-height:175mm\" src=\"data:image/{Mime};base64,{Base64}\">");
    }

    public override string ToString() => Caption;
}

internal sealed class ReportDrawingsForm : Form
{
    private readonly ListBox list = new() { Dock = DockStyle.Left, Width = 230 };
    private readonly PictureBox preview = new() { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.White };
    internal IReadOnlyList<ReportDrawing> Drawings => list.Items.Cast<ReportDrawing>().ToArray();

    internal ReportDrawingsForm(IReadOnlyList<ReportDrawing> drawings)
    {
        Text = "Report drawings"; Size = new(900, 600); StartPosition = FormStartPosition.CenterParent;
        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
        var add = new Button { Text = "Add PNG / JPEG…", AutoSize = true };
        var remove = new Button { Text = "Remove", AutoSize = true };
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel };
        bar.Controls.AddRange([add, remove, ok, cancel]); Controls.AddRange([preview, list, bar]);
        AcceptButton = ok; CancelButton = cancel;
        list.Items.AddRange(drawings.Cast<object>().ToArray());
        list.SelectedIndexChanged += (_, _) =>
        {
            var previous = preview.Image;
            preview.Image = list.SelectedItem is ReportDrawing d ? d.Preview() : null;
            previous?.Dispose();
        };
        add.Click += (_, _) =>
        {
            using var dialog = new OpenFileDialog { Filter = "PNG or JPEG|*.png;*.jpg;*.jpeg", Multiselect = true };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                var items = dialog.FileNames.Select(ReportDrawing.Read).ToArray();
                if (list.Items.Count + items.Length > 12 ||
                    Drawings.Concat(items).Sum(d => (long)d.Base64.Length) > 45_000_000)
                    throw new InvalidDataException("Limit each section to 12 drawings and 32 MB of image data.");
                list.Items.AddRange(items); list.SelectedIndex = list.Items.Count - 1;
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        };
        remove.Click += (_, _) => { if (list.SelectedIndex >= 0) list.Items.RemoveAt(list.SelectedIndex); };
        FormClosed += (_, _) => { preview.Image?.Dispose(); preview.Image = null; };
        if (list.Items.Count > 0) list.SelectedIndex = 0;
    }
}
