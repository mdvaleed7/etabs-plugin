using System.Data;
using System.Globalization;

namespace CSiNET8PluginExample1;

internal static class ReviewSheets
{
    internal static readonly (string Name, string Note, string[] Inputs, string[] Outputs)[] Sheets =
    [
        ("Equivalent storey loads", "One row per floor. Use incremental gravity loads, not cumulative storey reactions. Thickness uses dead load only. Last row uses totals over all entered areas.",
            ["Area (m²)", "Dead (kN)", "Live (kN)", "Concrete (kN/m³)"], ["Dead (kPa)", "Live (kPa)", "Equivalent dead thickness (mm)"]),
        ("Base shear share", "Use signed simultaneous contributions at one cut, in one global direction. The residual includes other systems. This cannot establish independent frame capacity.",
            ["Total (kN)", "Columns (kN)", "Walls (kN)"], ["Column share (%)", "Wall share (%)", "Residual (kN)"]),
        ("Wall plan density", "Enter net structural wall section areas assigned to each direction at the same plinth. Review intersections and openings before entry.",
            ["Plan (m²)", "X wall area (m²)", "Y wall area (m²)"], ["X area (%)", "Y area (%)"]),
        ("Spectrum shear comparison", "Use a static and a spectrum result at the same level and direction. Ratio is informational and does not change ETABS.",
            ["Static (kN)", "Spectrum (kN)"], ["Absolute static / spectrum"]),
        ("Torsion • edge displacement", "Use the two edge displacements in the same direction, storey, case and step. Ratios use magnitudes. Zero minimum is undefined.",
            ["Edge A (mm)", "Edge B (mm)"], ["Max / min", "Max / mean", "Edge signs"]),
        ("Drift and displacement", "Use corresponding points on adjacent floors, same direction, case and step. Values are signed.",
            ["Upper (mm)", "Lower (mm)", "Height (mm)"], ["Relative (mm)", "Drift ratio"]),
        ("Directional demand", "Enter an angle sweep for the same response quantity in consistent units. Only sampled angles are compared. Separate different sweeps.",
            ["Angle (deg)", "Demand"], ["Magnitude", "Largest sampled magnitude"]),
        ("Differential shortening", "Use displacements relative to the same datum and construction stage. Upward Z is positive. Enter the top and base displacement for each vertical line.",
            ["A top (mm)", "A base (mm)", "B top (mm)", "B base (mm)"], ["A shortening (mm)", "B shortening (mm)", "A minus B (mm)"])
    ];

    internal static DataTable Calculate(int index, IEnumerable<string[]> input)
    {
        var sheet = Sheets[index];
        var result = new DataTable(sheet.Name);
        foreach (string name in new[] { "Storey / case / step" }.Concat(sheet.Inputs).Concat(sheet.Outputs))
            result.Columns.Add(name);
        double area = 0, dead = 0, live = 0, volume = 0, max = -1;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static string F(double v) => double.IsFinite(v) ? v.ToString("G10", CultureInfo.InvariantCulture)
            : throw new InvalidOperationException("Value out of range.");
        foreach (var cells in input)
        {
            if (cells.All(string.IsNullOrWhiteSpace)) continue;
            int line = result.Rows.Count + 1;
            if (cells.Length != sheet.Inputs.Length + 1 || string.IsNullOrWhiteSpace(cells[0]))
                throw new InvalidOperationException($"Row {line} needs an identifier and {sheet.Inputs.Length} values.");
            if (index == 0 && !seen.Add(cells[0].Trim()))
                throw new InvalidOperationException($"Repeated floor at row {line}.");
            double Read(int i)
            {
                if (!double.TryParse(cells[i], NumberStyles.Float, CultureInfo.InvariantCulture, out double v) || !double.IsFinite(v))
                    throw new InvalidOperationException($"Row {line}: enter {sheet.Inputs[i - 1]} using a decimal point.");
                return v;
            }
            var v = Enumerable.Range(1, sheet.Inputs.Length).Select(Read).ToArray();
            double a = v[0], b = v[1], c = v.Length > 2 ? v[2] : 0;
            void Require(bool ok, string why)
            {
                if (!ok) throw new InvalidOperationException($"Row {line}: {why}");
            }
            string[] answer;
            switch (index)
            {
                case 0:
                    Require(a > 0 && b >= 0 && c >= 0 && v[3] > 0, "Use positive area and unit weight, and nonnegative gravity magnitudes.");
                    area += a; dead += b; live += c; volume += b / v[3];
                    answer = [F(b / a), F(c / a), F(1000 * b / v[3] / a)];
                    break;
                case 1:
                    Require(a != 0, "Total shear cannot be zero.");
                    answer = [F(100 * b / a), F(100 * c / a), F(a - b - c)];
                    break;
                case 2:
                    Require(a > 0 && b >= 0 && c >= 0 && b <= a && c <= a, "Review plan and wall areas.");
                    answer = [F(100 * b / a), F(100 * c / a)];
                    break;
                case 3:
                    Require(b != 0, "Spectrum shear cannot be zero.");
                    answer = [F(Math.Abs(a / b))];
                    break;
                case 4:
                    double lo = Math.Min(Math.Abs(a), Math.Abs(b)), hi = Math.Max(Math.Abs(a), Math.Abs(b));
                    answer = [lo == 0 ? "Undefined" : F(hi / lo), hi == 0 ? "Undefined" : F(2 / (1 + lo / hi)),
                        lo == 0 ? "Zero edge" : Math.Sign(a) == Math.Sign(b) ? "Same" : "Opposite"];
                    break;
                case 5:
                    Require(c > 0, "Height must be positive.");
                    answer = [F(a - b), F((a - b) / c)];
                    break;
                case 6:
                    max = Math.Max(max, Math.Abs(b));
                    answer = [F(Math.Abs(b)), ""];
                    break;
                case 7:
                    answer = [F(b - a), F(v[3] - c), F((b - a) - (v[3] - c))];
                    break;
                default: throw new ArgumentOutOfRangeException(nameof(index));
            }
            result.Rows.Add(cells.Concat(answer).ToArray());
        }
        if (result.Rows.Count == 0) throw new InvalidOperationException("Enter at least one row.");
        if (index == 0)
            result.Rows.Add("Totals / area-weighted", F(area), F(dead), F(live), "", F(dead / area),
                F(live / area), F(1000 * volume / area));
        if (index == 6)
        {
            if (result.Rows.Count < 2) throw new InvalidOperationException("Enter at least two sampled directions.");
            foreach (DataRow row in result.Rows)
                if (Math.Abs(double.Parse((string)row[2], CultureInfo.InvariantCulture)) == max) row[4] = "Peak";
        }
        return result;
    }
}
