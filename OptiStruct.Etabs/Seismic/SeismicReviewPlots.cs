using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using static CSiNET8PluginExample1.SeismicReviewEngine;

namespace CSiNET8PluginExample1;

internal sealed partial class SeismicReviewForm
{
    private enum Layer { Outline, Omitted, Solid, Arrow, Marker }
    private sealed record Stroke(double X1, double Y1, double X2, double Y2, Layer Kind = Layer.Outline,
        string Label = "");

    private static Stroke Mark(double x, double y, string text) => new(x, y, x, y, Layer.Marker, text);

    // Snapshot model coordinates before painting. No ETABS calls during pan, resize or image export.
    private void Plot(string title, string legend, List<(string Name, List<Stroke> Lines)> plots, bool animateMode = false)
    {
        plots.RemoveAll(view => view.Lines.Count == 0);
        if (plots.Count == 0) return;
        // Use the same bounds for every frame, including the reverse phase at maximum amplitude.
        var bounds = plots.Select(plot =>
        {
            double left = double.PositiveInfinity, right = double.NegativeInfinity;
            double bottom = left, top = right;
            foreach (var s in plot.Lines)
            {
                double dx = s.X2 - s.X1, dy = s.Y2 - s.Y1;
                double max = animateMode ? (double)ModeMaxPercent / ModePeakPercent : 1;
                double min = animateMode ? -max : 0;
                left = Math.Min(left, s.X1 + Math.Min(min * dx, max * dx));
                right = Math.Max(right, s.X1 + Math.Max(min * dx, max * dx));
                bottom = Math.Min(bottom, s.Y1 + Math.Min(min * dy, max * dy));
                top = Math.Max(top, s.Y1 + Math.Max(min * dy, max * dy));
            }
            return (left, right, bottom, top);
        }).ToArray();
        var page = new TabPage(title);
        var choices = Choice(plots.Select(p => p.Name).ToArray());
        choices.Width = 265;
        var fit = new Button { AutoSize = true, Text = "Fit" };
        var png = new Button { AutoSize = true, Text = "Save PNG…" };
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
        bar.Controls.AddRange([choices, fit, png, new Label
        {
            Text = "Wheel to zoom • drag to pan • red = highlights", Margin = new(8, 8, 0, 0), AutoSize = true
        }]);
        var canvas = new PictureBox { Dock = DockStyle.Fill, BackColor = Color.White, AccessibleName = title };
        double elapsed = 0, amplitude = ModePeakPercent;
        if (animateMode)
        {
            var watch = new System.Diagnostics.Stopwatch();
            var timer = new System.Windows.Forms.Timer { Interval = 33 };
            var play = new Button { AutoSize = true, Text = "Play" };
            var reset = new Button { AutoSize = true, Text = "Peak" };
            var amount = Number(ModePeakPercent, 0, ModeMaxPercent, 1);
            amount.AccessibleName = "Modal amplitude as percent of plan span";
            amount.Increment = 1;
            amount.Width = 70;
            png.Text = "Save frame PNG…";
            bar.Controls.AddRange([play, reset, new Label
            {
                Text = "Amplitude (%)", Margin = new(8, 8, 0, 0), AutoSize = true
            }, amount]);
            void Pause()
            {
                watch.Stop();
                timer.Stop();
                play.Text = "Play";
            }
            play.Click += (_, _) =>
            {
                if (watch.IsRunning) { Pause(); return; }
                play.Text = "Pause";
                watch.Start();
                timer.Start();
            };
            timer.Tick += (_, _) =>
            {
                elapsed = watch.Elapsed.TotalSeconds;
                canvas.Invalidate();
            };
            reset.Click += (_, _) =>
            {
                Pause();
                watch.Reset();
                elapsed = 0;
                canvas.Invalidate();
            };
            amount.ValueChanged += (_, _) =>
            {
                amplitude = (double)amount.Value;
                canvas.Invalidate();
            };
            page.VisibleChanged += (_, _) => { if (!page.Visible && watch.IsRunning) Pause(); };
            page.Disposed += (_, _) => timer.Dispose();
            // Freeze the displayed phase before the save dialog starts its own message loop.
            png.Click += (_, _) => Pause();
        }
        page.Controls.AddRange([canvas, bar]);
        _tabs.TabPages.Add(page);
        float zoom = 1;
        PointF shift = default;
        Point down = default;
        void Reset()
        {
            zoom = 1;
            shift = default;
            canvas.Invalidate();
        }
        choices.SelectedIndexChanged += (_, _) => Reset();
        fit.Click += (_, _) => Reset();
        canvas.DoubleClick += (_, _) => Reset();
        canvas.MouseDown += (_, e) => { down = e.Location; canvas.Capture = true; };
        canvas.MouseUp += (_, _) => canvas.Capture = false;
        canvas.MouseMove += (_, e) =>
        {
            if (!canvas.Capture || e.Button != MouseButtons.Left) return;
            shift = new(shift.X + e.X - down.X, shift.Y + e.Y - down.Y);
            down = e.Location;
            canvas.Invalidate();
        };
        canvas.MouseWheel += (_, e) =>
        {
            zoom = Math.Clamp(zoom * (e.Delta > 0 ? 1.25f : .8f), .25f, 32);
            canvas.Invalidate();
        };
        canvas.Resize += (_, _) => canvas.Invalidate();
        canvas.Paint += (_, e) =>
        {
            if (choices.SelectedIndex < 0) return;
            Draw(e.Graphics, canvas.ClientSize, zoom, shift);
        };
        void Draw(Graphics g, Size size, float factor, PointF pan)
        {
            if (size.Width < 160 || size.Height < 140) return;
            g.Clear(Color.White);
            var (label, lines) = plots[choices.SelectedIndex];
            var (left, right, bottom, top) = bounds[choices.SelectedIndex];
            double phase = 1;
            if (animateMode)
            {
                phase = ModePreviewFactor(elapsed, amplitude);
                label += $" • {amplitude:G4}% peak • {phase * ModePeakPercent:+0.00;-0.00;0}% shown";
            }
            double scale = factor * Math.Min((size.Width - 140) / Math.Max(right - left, .001),
                (size.Height - 120) / Math.Max(top - bottom, .001));
            PointF XY(double x, double y) => new(
                size.Width / 2f + pan.X + (float)((x - (left + right) / 2) * scale),
                size.Height / 2f + pan.Y - (float)((y - (bottom + top) / 2) * scale));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var solid = new Pen(Color.Teal, 3);
            using var omitted = new Pen(Color.DarkOrange, 2) { DashStyle = DashStyle.Dash };
            using var arrow = new Pen(Color.Firebrick, 1.7f) { EndCap = LineCap.ArrowAnchor };
            g.SetClip(new Rectangle(0, 36, size.Width, size.Height - 72));
            foreach (var line in lines)
            {
                var a = XY(line.X1, line.Y1);
                bool moving = animateMode && line.Kind == Layer.Arrow;
                var b = moving ? XY(line.X1 + phase * (line.X2 - line.X1), line.Y1 + phase * (line.Y2 - line.Y1))
                    : XY(line.X2, line.Y2);
                var pen = line.Kind switch
                {
                    Layer.Solid => solid, Layer.Omitted => omitted, Layer.Arrow => arrow, _ => Pens.LightSlateGray
                };
                if (line.Kind == Layer.Marker) g.FillEllipse(Brushes.Firebrick, b.X - 4, b.Y - 4, 8, 8);
                else if (a == b) g.FillEllipse(Brushes.LightSlateGray, a.X - 2, a.Y - 2, 4, 4);
                else g.DrawLine(pen, a, b);
                if (moving) g.FillEllipse(Brushes.Firebrick, b.X - 2.5f, b.Y - 2.5f, 5, 5);
                if (line.Label.Length > 0) g.DrawString(line.Label, Font, Brushes.MidnightBlue, b.X + 5, b.Y - 16);
            }
            g.ResetClip();
            g.DrawString($"{Path.GetFileName(_file)} • {title} • {label} • preliminary", Font, Brushes.MidnightBlue, 12, 10);
            g.DrawString(legend, Font, Brushes.MidnightBlue, new RectangleF(12, size.Height - 35, size.Width - 24, 34));
        }
        png.Click += (_, _) =>
        {
            using var dialog = new SaveFileDialog { FileName = $"Seismic-{_step}.png", Filter = "PNG image|*.png" };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            string temp = Path.Combine(Path.GetDirectoryName(dialog.FileName)!, Path.GetRandomFileName());
            try
            {
                using var bitmap = new Bitmap(1700, 1100);
                using (var g = Graphics.FromImage(bitmap)) Draw(g, bitmap.Size, 1, default);
                bitmap.Save(temp, ImageFormat.Png);
                File.Move(temp, dialog.FileName, true);
            }
            catch (Exception ex) { _status.Text = ex.Message; }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        };
    }
}
