namespace CSiNET8PluginExample1;

internal static partial class DirectionSweep
{
    internal sealed record Mode(int Number, double Period, double X, double Y, double Mass, double? Rz = null)
    {
        internal double Angle => (Math.Atan2(Y, X) * 180 / Math.PI + 180) % 180;

        internal double Ordinate(int spectrum)
        {
            if (spectrum == 3) return 1;
            // Match the comparison curve at its knees without changing ETABS design spectra.
            if (spectrum == 0 && Period == .55) return 1.36 / Period;
            if (spectrum == 2 && Period is .67 or 4) return 1.67 / Period;
            var soil = spectrum switch
            {
                0 => SiteClass.Type_II_Medium,
                1 => SiteClass.Type_I_Hard,
                2 => SiteClass.Type_III_Soft,
                _ => throw new ArgumentOutOfRangeException(nameof(spectrum))
            };
            return SeismicHelper.ResponseOrdinate(soil, Period);
        }

        internal double Reaction(double angleDegrees, int spectrum)
        {
            var (s, c) = Math.SinCos(angleDegrees * Math.PI / 180);
            double projection = X * c + Y * s;
            return Ordinate(spectrum) * projection * projection / Mass;
        }
    }

    internal sealed record Sample(double Angle, double Reaction);
    internal sealed record Result(Sample[] Samples, Sample Peak, Sample Perpendicular, double Spread);

    internal static Result Calculate(Mode[] modes, int limit, bool cqc, double damping, double step, int spectrum)
    {
        if (limit < 1 || modes.Length == 0 || !double.IsFinite(step) || step is < .1 or > 10 ||
            !double.IsFinite(damping) || damping is < .001 or > .999 || spectrum is < 0 or > 3)
            throw new ArgumentException("Check modal count, sweep increment, spectrum and damping.");
        var used = modes.OrderBy(m => m.Number).Take(limit).ToArray();
        var basis = new double[used.Length, 3];
        for (int i = 0; i < used.Length; i++)
        {
            var m = used[i];
            if (m.Number != i + 1 || !double.IsFinite(m.Period) || m.Period <= 0 ||
                !double.IsFinite(m.Mass) || m.Mass <= 0 || !double.IsFinite(m.X) || !double.IsFinite(m.Y))
                throw new InvalidDataException($"Expected consecutive modes starting at 1 with valid periods, signed factors and mass. Check mode {i + 1}.");
            double scale = m.Ordinate(spectrum) / m.Mass;
            basis[i, 0] = scale * m.X * m.X;
            basis[i, 1] = 2 * scale * m.X * m.Y;
            basis[i, 2] = scale * m.Y * m.Y;
        }

        // Ri = Sa/g × (Xi cosθ + Yi sinθ)² / Mi. Reduce BᵀρB once for all directions.
        var product = new double[3, 3];
        double z2 = damping * damping;
        for (int i = 0; i < used.Length; i++)
        for (int j = cqc ? 0 : i; j <= i; j++)
        {
            double weight = 1;
            if (i != j)
            {
                double r = Math.Min(used[i].Period, used[j].Period) / Math.Max(used[i].Period, used[j].Period);
                double delta = 1 - r * r;
                double rho = 8 * z2 * Math.Pow(r, 1.5) * (1 + r) /
                    (delta * delta + 4 * z2 * r * (1 + r) * (1 + r));
                weight = 2 * rho;
            }
            for (int a = 0; a < 3; a++)
            for (int b = 0; b < 3; b++)
                product[a, b] += weight * basis[i, a] * basis[j, b];
        }

        Sample Evaluate(double angle)
        {
            var (s, c) = Math.SinCos(angle * Math.PI / 180);
            double[] v = [c * c, c * s, s * s];
            double q = 0, magnitude = 0;
            for (int a = 0; a < 3; a++)
            for (int b = 0; b < 3; b++)
            {
                double term = product[a, b] * v[a] * v[b];
                q += term;
                magnitude += Math.Abs(term);
            }
            if (!double.IsFinite(q) || q < -1e-10 * magnitude)
                throw new InvalidOperationException("Invalid combined modal response. Review the input scale and precision.");
            return new(angle, Math.Sqrt(Math.Max(0, q)));
        }
        var samples = Enumerable.Range(0, (int)Math.Ceiling(180 / step) + 1)
            .Select(k => Evaluate(Math.Min(180, k * step))).ToArray();
        var peak = samples.MaxBy(p => p.Reaction)!;
        if (peak.Reaction <= 0)
            throw new InvalidOperationException("Selected modes have no horizontal participation.");
        // The axis is periodic. Refine both sides even if the coarse peak is at zero.
        double center = peak.Angle;
        int radius = (int)Math.Round(step * 100);
        for (int i = -radius; i <= radius; i++)
        {
            var trial = Evaluate((center + i / 100.0 + 180) % 180);
            if (trial.Reaction > peak.Reaction) peak = trial;
        }
        return new(samples, peak, Evaluate((peak.Angle + 90) % 180),
            1 - samples.Min(p => p.Reaction) / peak.Reaction);
    }
}
