using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using static CSiNET8PluginExample1.SeismicReviewEngine;

namespace CSiNET8PluginExample1;

internal sealed partial class SeismicReviewForm
{
    private void MassParticipation(Mode[] modes)
    {
        var chart = new PictureBox { Dock = DockStyle.Fill, BackColor = Color.White,
            AccessibleName = "Participating mass per mode and cumulative UX and UY" };
        var page = new TabPage("Mass participation");
        var scroll = new HScrollBar { Dock = DockStyle.Bottom, Maximum = modes.Length - 1,
            AccessibleName = "First visible mode", SmallChange = 1 };
        page.Controls.AddRange([chart, scroll]);
        _tabs.TabPages.Add(page);
        void Fit()
        {
            scroll.LargeChange = Math.Clamp((chart.Width - 80) / 34, 1, Math.Min(30, modes.Length));
            scroll.Visible = scroll.LargeChange < modes.Length;
            scroll.Value = Math.Min(scroll.Value, modes.Length - scroll.LargeChange);
            chart.Invalidate();
        }
        chart.Resize += (_, _) => Fit();
        scroll.ValueChanged += (_, _) => chart.Invalidate();
        chart.Paint += (_, e) =>
        {
            var g = e.Graphics;
            int count = scroll.LargeChange, start = scroll.Value;
            int line = Font.Height + 5, left = 52, top = line * 2, bottom = chart.Height - line * 2;
            if (bottom < top + line * 3 || chart.Width < 350) return;
            float step = (chart.Width - left - 20f) / count;
            float Y(double fraction) => bottom - (float)fraction * (bottom - top);
            using var x = new SolidBrush(Color.FromArgb(31, 88, 171));
            using var y = new SolidBrush(Color.FromArgb(0, 132, 112));
            using var r = new SolidBrush(Color.FromArgb(197, 113, 16));
            using var px = new Pen(x, 2);
            using var py = new Pen(y, 2) { DashStyle = DashStyle.Dash };
            using var target = new Pen(Color.Firebrick) { DashStyle = DashStyle.Dash };
            g.DrawString($"Participating mass (%)     Modes {start + 1}–{start + count} of {modes.Length}     Final UX {modes[^1].SumX:P2}     UY {modes[^1].SumY:P2}", Font, Brushes.Black, 8, 3);
            g.DrawString("UX", Font, x, left, line);
            g.DrawString("UY", Font, y, left + 42, line);
            g.DrawString("RZ", Font, r, left + 84, line);
            g.DrawString("Lines show cumulative UX and UY. Red dashed line at 90%.", Font, Brushes.DimGray, left + 132, line);
            for (int i = 0; i <= 100; i += 20)
            {
                float pos = Y(i / 100.0);
                g.DrawLine(Pens.Gainsboro, left, pos, chart.Width - 20, pos);
                g.DrawString($"{i}%", Font, Brushes.DimGray, 6, pos - Font.Height / 2f);
            }
            g.DrawLine(target, left, Y(.9), chart.Width - 20, Y(.9));
            for (int i = 0; i < count; i++)
            {
                var m = modes[start + i];
                float center = left + (i + .5f) * step, w = Math.Min(32f, step * .24f);
                void Bar(Brush brush, int offset, double fraction) =>
                    g.FillRectangle(brush, center + (offset - .5f) * w, Y(fraction), w, bottom - Y(fraction));
                Bar(x, -1, m.X);
                Bar(y, 0, m.Y);
                Bar(r, 1, m.R);
                string label = m.Number.ToString();
                g.DrawString(label, Font, Brushes.DimGray, center - g.MeasureString(label, Font).Width / 2, bottom + 3);
            }
            g.SmoothingMode = SmoothingMode.AntiAlias;
            for (int i = 0; i < count; i++)
            {
                var m = modes[start + i];
                float center = left + (i + .5f) * step;
                if (i > 0)
                {
                    var prev = modes[start + i - 1];
                    g.DrawLine(px, center - step, Y(prev.SumX), center, Y(m.SumX));
                    g.DrawLine(py, center - step, Y(prev.SumY), center, Y(m.SumY));
                }
                g.FillEllipse(x, center - 3, Y(m.SumX) - 3, 6, 6);
                g.DrawRectangle(py, center - 3, Y(m.SumY) - 3, 6, 6);
            }
            g.DrawString("Mode number", Font, Brushes.DimGray, chart.Width / 2f - 38, bottom + line);
        };
        Fit();
    }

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
