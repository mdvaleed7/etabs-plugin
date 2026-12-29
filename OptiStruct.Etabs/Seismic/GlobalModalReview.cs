using System.Data;

namespace CSiNET8PluginExample1;
/// <summary>Read-only numerical checks for global ETABS modal ratios. A numerical mass result here is not a principal-direction code verdict.</summary>
public sealed record GlobalModalRatio(int Number,double PeriodSec,double UX,double UY,double RZ,double SumUX,double SumUY,double SumRZ);
public sealed record GlobalModalReviewResult(int Count,double TotalUX,double TotalUY,double TotalRZ,double? FirstThreeOverallUX,double? FirstThreeOverallUY,int[] NearRepeatedPairs);
public static class GlobalModalReview
{
    public static GlobalModalReviewResult Calculate(IReadOnlyList<GlobalModalRatio> rows)
    {
        if(rows is null||rows.Count==0||rows.Count>5000)throw new InvalidDataException("Empty or excessive modal roster.");
        double x=0,y=0,z=0,previous=double.PositiveInfinity;List<int> near=[];
        static bool Ratio(double v)=>double.IsFinite(v)&&v>=0&&v<=1.001;
        for(int i=0;i<rows.Count;i++){
            var r=rows[i];if(r is null||r.Number!=i+1||!double.IsFinite(r.PeriodSec)||r.PeriodSec<=0||r.PeriodSec>previous*(1+1e-8)||
                !new[]{r.UX,r.UY,r.RZ,r.SumUX,r.SumUY,r.SumRZ}.All(Ratio))throw new InvalidDataException("Invalid, unordered or incomplete global modal row "+(i+1));
            x+=r.UX;y+=r.UY;z+=r.RZ;
            if(!Ratio(x)||!Ratio(y)||!Ratio(z)||Math.Abs(x-r.SumUX)>1e-7||Math.Abs(y-r.SumUY)>1e-7||Math.Abs(z-r.SumRZ)>1e-7)
                throw new InvalidDataException("Cumulative modal ratios do not reconcile at mode "+r.Number);
            if(i>0&&Math.Abs(previous-r.PeriodSec)/Math.Max(previous,r.PeriodSec)<=1e-8)near.Add(i);
            previous=r.PeriodSec;
        }
        return new(rows.Count,x,y,z,rows.Count>=3?rows.Take(3).Sum(r=>r.UX):null,rows.Count>=3?rows.Take(3).Sum(r=>r.UY):null,near.ToArray());
    }
}

// Shared floor and wall checks use the base seismic types without the full modal workflow.
internal static partial class SeismicReviewEngine
{
    internal static (DataTable Summary, DataTable Details) Modal(Mode[] modes, string zone, double height, double rotation)
    {
        if (zone is not ("II" or "III" or "IV" or "V") || !double.IsFinite(height) || height < 0 ||
            !double.IsFinite(rotation) || rotation is < 0 or > 100)
            throw new InvalidDataException("Check the zone, height and rotation limit.");
        // The table-only reader may lack SumRZ. Do not present a derived RZ sum as native output.
        double rz = 0;
        var global = GlobalModalReview.Calculate(modes.Select(m =>
        {
            rz += m.R;
            return new GlobalModalRatio(m.Number, m.Period, m.X, m.Y, m.R, m.SumX, m.SumY, m.SumR ?? rz);
        }).ToArray());
        var summary = Sheet($"Modal review • zone {zone} • H {height:G6} m", "Quantity", "Value", "Reference", "Review", "Modes / basis");
        var rows = Sheet("Participating mass", "Mode", "Period (s)", "Frequency (Hz)", "Dominant",
            "UX (%)", "UY (%)", "RZ (%)", "Cumulative X (%)", "Cumulative Y (%)", "Cumulative RZ (%)",
            "Rotation share (%)", "Eigenvalue (1/s²)", "Character", "UZ (%)", "RX (%)", "RY (%)",
            "Cumulative Z (%)", "Cumulative RX (%)", "Cumulative RY (%)");
        void Compare(string key, double? n, double limit, bool lower, string basis, bool advisory = false, bool reviewOnly = false)
        {
            // The advisory period ratio uses the exact boundary. Other reference checks allow 1e-9.
            bool outside = lower ? n < limit - 1e-9 : n > limit + (reviewOnly && advisory ? 0 : 1e-9);
            string status = !n.HasValue ? "Unavailable" : !outside ? "Within reference" : reviewOnly ? "Review" : "Outside reference";
            summary.Rows.Add(key, n, $"{(lower ? "≥" : "≤")} {limit:G6}", (advisory ? "Advisory • " : "") + status, basis);
        }
        foreach (var m in modes)
        {
            double omega = Math.Tau / m.Period;
            rows.Rows.Add(m.Number, m.Period, 1 / m.Period, m.Axis, 100 * m.X, 100 * m.Y, 100 * m.R,
                100 * m.SumX, 100 * m.SumY, 100 * m.SumR, m.Rotation, omega * omega, m.Character,
                100 * m.Other?.UZ, 100 * m.Other?.RX, 100 * m.Other?.RY,
                100 * m.Other?.SumUZ, 100 * m.Other?.SumRX, 100 * m.Other?.SumRY);
            if (m.Number <= 2) Compare($"Mode {m.Number} rotation share (%)", m.Rotation, rotation, false,
                "RZ / (UX + UY + RZ) • user limit", advisory: true);
        }

        // Dominant global translations reproduce the reference screen. They cannot certify principal directions.
        foreach (string axis in new[] { "X", "Y" })
        {
            var first = modes.Where(m => m.Axis == axis).Take(3).ToArray();
            var ids = string.Join(", ", first.Select(m => m.Number));
            string basis = first.Length == 0 ? "No lateral modes found" : first.Length == 3 ? ids : $"{ids} • only {first.Length} found";
            Compare($"{axis} first three translational modes (%)",
                first.Length == 0 ? null : 100 * first.Sum(m => axis == "X" ? m.X : m.Y), 65, true, basis);
        }
        var (x, y, torsion) = Fundamental(modes);
        double? separation = x.HasValue && y.HasValue ? 100 * Math.Abs(x.Value - y.Value) / Math.Max(x.Value, y.Value) : null;
        Compare($"Period separation (%) • zone {zone}", separation, 10, true, $"Tx {x:G6} s, Ty {y:G6} s",
            reviewOnly: zone is "II" or "III");
        void Cumulative(string axis, Func<Mode, double> sum)
        {
            const double target = 90;
            var first = modes.FirstOrDefault(m => 100 * sum(m) >= target - 1e-9);
            string note = first == null ? "Below target" : $"90% at mode {first.Number}";
            Compare($"{axis} final cumulative mass (%)", 100 * sum(modes[^1]), target, true, $"All {modes.Length} modes • {note}");
        }
        Cumulative("X", m => m.SumX);
        Cumulative("Y", m => m.SumY);
        bool tall = height > 50;
        if (tall) Compare("Torsional modes among first two", modes.Length < 2 ? null : modes.Take(2).Count(m => m.Axis == "RZ"), 0, false, "Modes 1 and 2");
        Compare("Torsional / shorter fundamental period", x.HasValue && y.HasValue ?
            torsion / Math.Min(x.Value, y.Value) : null, .9, false, $"Tθ {torsion:G6} s • H {height:G6} m",
            advisory: !tall, reviewOnly: !tall);
        if (tall) Compare("Longer fundamental period (s)", x.HasValue && y.HasValue ? Math.Max(x.Value, y.Value) : null, 8, false, "Longer of Tx and Ty");

        // Separate raw global diagnostics from the axis-specific comparison above.
        foreach (var (axis, sum) in new[] { ("X", global.FirstThreeOverallUX), ("Y", global.FirstThreeOverallUY) })
            summary.Rows.Add($"{axis} first 3 overall modes (%)", 100 * sum, "Global only", "Informational",
                sum.HasValue ? "1, 2, 3 • all directions" : "Fewer than three modes");
        summary.Rows.Add("RZ cumulative mass (%)", 100 * modes[^1].SumR, "Rotational", "Informational", modes[^1].SumR.HasValue ? "Native SumRZ" : "Native SumRZ unavailable");
        if (global.NearRepeatedPairs.Length > 0)
            summary.Rows.Add("Near-equal periods", null, "Check shapes", "Review",
                string.Join(", ", global.NearRepeatedPairs.Select(i => $"{i}–{i + 1}")));
        if (modes[0].Axis == "RZ")
            summary.Rows.Add("Torsional first mode", null, "Check shapes", "Review", "Mode 1 is predominantly rotational");
        if (modes.Any(m => m.Axis == "Other"))
            summary.Rows.Add("Negligible lateral mass", null, "Check shapes", "Review", "Excluded from directional groups");
        if (modes[0].Period < .05)
            summary.Rows.Add("All periods below 0.05 s", null, "Check mass", "Review", "Verify the mass source");
        return (summary, rows);
    }
}
