using System.Drawing.Drawing2D;
using System.Globalization;

namespace CSiNET8PluginExample1;

/// <summary>
/// Clean, double-buffered GDI+ elevation profile chart for wind speed, pressure,
/// story force, cumulative story shear, and gust factor visualization.
/// </summary>
internal sealed class WindProfileChartControl : Control
{
    internal sealed record ChartSeries(string Name, Color Color, (double XValue, double ElevationM)[] Points, bool Dashed = false);

    private string _title = "Wind Elevation Profile";
    private string _xAxisLabel = "Value";
    private string _yAxisLabel = "Elevation above wind base (m)";
    private IReadOnlyList<ChartSeries> _series = [];

    internal WindProfileChartControl()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Color.White;
    }

    internal void SetData(string title, string xAxisLabel, IReadOnlyList<ChartSeries> series)
    {
        _title = title;
        _xAxisLabel = xAxisLabel;
        _series = series;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.White);

        int w = ClientSize.Width, h = ClientSize.Height;
        if (w < 160 || h < 140) return;

        using var titleFont = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        using var axisFont = new Font("Segoe UI", 8.0f);
        using var legendFont = new Font("Segoe UI", 8.2f, FontStyle.Bold);
        using var inkBrush = new SolidBrush(Color.FromArgb(24, 46, 72));
        using var mutedBrush = new SolidBrush(Color.FromArgb(95, 110, 128));
        using var gridPen = new Pen(Color.FromArgb(228, 234, 240), 1f);
        using var axisPen = new Pen(Color.FromArgb(120, 138, 158), 1.3f);

        g.DrawString(_title, titleFont, inkBrush, 12, 8);

        int left = 62, top = 52, right = w - 24, bottom = h - 46;
        int plotW = Math.Max(40, right - left);
        int plotH = Math.Max(40, bottom - top);

        // Legend row
        float lx = left;
        foreach (var s in _series)
        {
            using var p = new Pen(s.Color, 2.5f) { DashStyle = s.Dashed ? DashStyle.Dash : DashStyle.Solid };
            g.DrawLine(p, lx, 34, lx + 20, 34);
            string txt = s.Name;
            if (s.Points.Length > 0)
            {
                double peak = s.Points.Max(pt => pt.XValue);
                txt += $" (max {peak.ToString("G4", CultureInfo.InvariantCulture)})";
            }
            g.DrawString(txt, legendFont, inkBrush, lx + 24, 27);
            lx += TextRenderer.MeasureText(txt, legendFont).Width + 42;
        }

        var allPts = _series.SelectMany(s => s.Points).Where(p => double.IsFinite(p.XValue) && double.IsFinite(p.ElevationM)).ToArray();
        if (allPts.Length == 0)
        {
            g.DrawString("No profile data available.", axisFont, mutedBrush, left + 20, top + 30);
            return;
        }

        double maxX = Math.Max(1e-6, allPts.Max(p => p.XValue) * 1.12);
        double maxY = Math.Max(1.0, allPts.Max(p => p.ElevationM) * 1.05);

        // Gridlines & tick labels
        const int ticks = 5;
        for (int i = 0; i <= ticks; i++)
        {
            float frac = i / (float)ticks;
            float gx = left + frac * plotW;
            float gy = bottom - frac * plotH;

            g.DrawLine(gridPen, gx, top, gx, bottom);
            g.DrawLine(gridPen, left, gy, right, gy);

            string xLbl = (maxX * frac).ToString("G4", CultureInfo.InvariantCulture);
            var xSz = g.MeasureString(xLbl, axisFont);
            g.DrawString(xLbl, axisFont, mutedBrush, gx - xSz.Width / 2f, bottom + 4);

            string yLbl = (maxY * frac).ToString("0.#", CultureInfo.InvariantCulture);
            var ySz = g.MeasureString(yLbl, axisFont);
            g.DrawString(yLbl, axisFont, mutedBrush, left - ySz.Width - 6, gy - ySz.Height / 2f);
        }

        // Axes & labels
        g.DrawLine(axisPen, left, top, left, bottom);
        g.DrawLine(axisPen, left, bottom, right, bottom);

        var xTitleSz = g.MeasureString(_xAxisLabel, axisFont);
        g.DrawString(_xAxisLabel, axisFont, inkBrush, left + (plotW - xTitleSz.Width) / 2f, h - 20);

        var state = g.Save();
        g.TranslateTransform(14, top + plotH / 2f);
        g.RotateTransform(-90);
        var yTitleSz = g.MeasureString(_yAxisLabel, axisFont);
        g.DrawString(_yAxisLabel, axisFont, inkBrush, -yTitleSz.Width / 2f, 0);
        g.Restore(state);

        // Plot series
        foreach (var s in _series)
        {
            var pts = s.Points.OrderBy(p => p.ElevationM)
                .Select(p => new PointF(
                    left + (float)(Math.Clamp(p.XValue, 0, maxX) / maxX * plotW),
                    bottom - (float)(Math.Clamp(p.ElevationM, 0, maxY) / maxY * plotH)))
                .ToArray();
            if (pts.Length == 0) continue;

            using var pen = new Pen(s.Color, 2.2f) { DashStyle = s.Dashed ? DashStyle.Dash : DashStyle.Solid };
            using var brush = new SolidBrush(s.Color);
            if (pts.Length >= 2) g.DrawLines(pen, pts);
            foreach (var pt in pts)
                g.FillEllipse(brush, pt.X - 3f, pt.Y - 3f, 6f, 6f);
        }
    }
}
