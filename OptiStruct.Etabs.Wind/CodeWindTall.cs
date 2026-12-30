using EtabsWindAutomation;
using static System.Math;

namespace CSiNET8PluginExample1;

/// <summary>
/// What the storey forces of <see cref="CodeWind"/> leave out for a tall building: across-wind force, top acceleration, vortex shedding,
/// galloping and cladding pressures. ASCE/SEI 7-22 (commentary C26.11, chapter 30) and EN 1991-1-4 (Annexes B, E and section 7, read from a handbook).
/// Neither code gives an across-wind force for a rectangular tower. That one is an estimate with the spectrum of IS 875-3:2015 clause 10.3,
/// the same method as AS/NZS 1170.2, and never replaces a wind tunnel. Measured coefficients (CodeWindSite.cs) take its place when they are entered. For the tower of ASCE 7-22 Table C26.11-3 it gives about twice the
/// printed across-wind moment and three times the acceleration, so it is on the safe side there.
/// </summary>
internal static partial class CodeWind
{
    internal const string Pass = "PASS", Fail = "FAIL", NotChecked = "NOT CHECKED", NotNeeded = "NOT NEEDED", Estimate = "ESTIMATE", Given = "FROM TEST";
    /// <summary>Density is the building mass over its enclosed volume, kg/m³. Mode is the exponent of (z/h). Damping is the ratio for the service speed. Limit is the project's peak acceleration in milli-g. Data replaces the across-wind estimate and adds twisting.</summary>
    internal sealed record Tall(bool Across, double ServiceSpeed = 0, double Density = 0, double Mode = 1, double Damping = .01, double Limit = 0, Tunnel? Data = null);
    internal sealed record Finding(string Wind, string Check, string Required, string Provided, string Status, string Basis);
    private const double Air = 1.2, Milli = 1000 / 9.80665;

    internal sealed record CrossWind(double Moment, double Spectrum, double ReducedSpeed, double Peak, double Pressure);
    /// <summary>Peak across-wind base moment in kNm. Speed is the mean at the top, turbulence that at two thirds of the height.</summary>
    internal static CrossWind Across(double speed, double turbulence, double b, double d, double h, double n, double damping, double mode)
    {
        double reduced = speed / (n * b), cfs = Is875CodeTables.CrossWindSpectrumCfs(reduced, turbulence, h / b, d / b), g = Sqrt(2 * Log(3600 * n)), q = .5 * Air * speed * speed;
        return new(.5 * g * q * b * h * h * (1.06 - .06 * mode) * Sqrt(PI * cfs / damping) / 1000, cfs, reduced, g, q);
    }
    /// <summary>Peak across-wind acceleration at the top, m/s². Mass is per metre of height.</summary>
    internal static double AcrossAcceleration(CrossWind c, double b, double mass, double damping, double mode) => 1.5 * c.Peak * c.Pressure * b / mass * (.76 + .24 * mode) * Sqrt(PI * c.Spectrum / damping);

    internal sealed record Shake(double Rms, double Factor) { internal double Peak => Rms * Factor; }
    /// <summary>ASCE 7-22 (C26.11-2) to (C26.11-5) at the top, m/s².</summary>
    internal static Shake AsceAcceleration(Asce w, double h, double b, double l, double n, double cfx, double mass, double mode)
    {
        // The resonance of 26.11.5 also holds at 1 Hz and above, where AsceGust stops at 0.85.
        var e = Exposures[w.Exposure]; var g = AsceGust(w, h, b, l, Min(n, .9999)); double z = Max(.6 * h, e.Zmin), v = e.B * Pow(z / 10, e.A) * w.Speed * Sqrt(w.Kzt * w.Ke), a = 1 / e.Alpha;
        double k = Pow(1.65, a) / (a + mode + 1), modal = mass * h / (2 * mode + 1), root = Sqrt(2 * Log(3600 * n));
        return new(.85 * 1.225 * b * h * cfx * v * v / modal * g.Iz * k * g.Resonance, root + .5772 / root);
    }
    /// <summary>EN 1991-1-4 (B.10) and (B.4) at the top, m/s².</summary>
    internal static Shake EuroAcceleration(Euro w, double h, double b, double n, double cf, double mass, double mode)
    {
        var (z0, zmin) = Terrains[w.Terrain]; double zs = Max(.6 * h, zmin), log = Log(zs / z0); var (_, vm, iv) = Peak(w, zs); double r = Sqrt(EuroStructural(w, h, b, n).R2);
        double kx = (2 * mode + 1) * ((mode + 1) * (log + .5) - 1) / (Pow(mode + 1, 2) * log), root = Sqrt(2 * Log(600 * n));
        return new(cf * 1.25 * b * iv * vm * vm / mass * r * kx, Max(3, root + .6 / root));
    }

    // EN 1991-1-4 Figure E.1 and Table E.7. No extrapolation: outside the table aG is 10.
    internal static double Strouhal(double dOverB) => Between(dOverB, (1, .12), (2, .06), (3, .06), (3.5, .15), (5, .11), (10, .09));
    internal static double Galloping(double dOverB) => dOverB is < 1 / 3d - 1e-9 or > 2 + 1e-9 ? 10 : Between(dOverB, (1 / 3d, .4), (.5, .7), (2 / 3d, 1), (1, 1.2), (1.5, 1.7), (2, 2));
    internal sealed record Vortex(double Scruton, double Amplitude, double Length, double Kw, double Clat);
    /// <summary>Largest amplitude in metres by the vortex-resonance method, E.1.5.2, for a cantilever.</summary>
    internal static Vortex VortexAmplitude(double b, double h, double st, double massPerMetre, double decrement, double critical, double mean)
    {
        double sc = 2 * decrement * massPerMetre / (1.25 * b * b), ratio = critical / mean, clat = 1.1 * (ratio <= .83 ? 1 : ratio < 1.25 ? 3 - 2.4 * ratio : 0), y = 0, lj = 6, kw = 0;
        for (int i = 0; i < 100; i++)
        {
            lj = y < .1 ? 6 : y <= .6 ? 4.8 + 12 * y : 12; double part = Min(1, lj * b / h); kw = Min(.6, 3 * part * (1 - part + part * part / 3));
            y = .13 * kw * clat / (st * st * sc);
        }
        return new(sc, y * b, lj * b, kw, clat);
    }

    /// <summary>Across-wind patterns and the motion checks of both wind directions.</summary>
    internal static (Pattern[] Patterns, Finding[] Findings) Motion(Result r, Asce? us, Euro? eu, Sway swayX, Sway swayY, Tall t, Site? site = null)
    {
        ModelWriteGuard.Require(us != null ^ eu != null, "Choose one code.");
        ModelWriteGuard.Require(t.ServiceSpeed is 0 or (>= 10 and <= 80) && t.Density is 0 or (>= 50 and <= 800) && t.Mode is >= .5 and <= 2.5 && t.Damping is >= .003 and <= .05 && t.Limit is >= 0 and <= 100,
            "Check the service speed (10 to 80 m/s), building density (50 to 800 kg/m³), mode exponent (0.5 to 2.5), service damping (0.003 to 0.05) and acceleration limit (up to 100 milli-g).");
        var patterns = new List<Pattern>(); var found = new List<Finding>();
        foreach (var d in new[] { r.X, r.Y })
        {
            bool x = d.Name == "X"; double along = (x ? swayX : swayY).Frequency, side = (x ? swayY : swayX).Frequency, h = d.H, b = d.B, depth = d.L, mass = t.Density * b * depth, strength = us?.Damping ?? eu!.Decrement / (2 * PI);
            void Add(string check, string required, string provided, string status, string basis) => found.Add(new("along " + d.Name, check, required, provided, status, basis));
            (double Mean, double Turbulence) Wind(double speed)
            {
                if (eu != null) return (Peak(eu with { Speed = speed }, h).Mean, Peak(eu, 2 * h / 3).Turbulence);
                var e = Exposures[us!.Exposure]; return (e.B * Pow(Max(h, e.Zmin) / 10, e.A) * speed * Sqrt(us.Kzt * us.Ke), e.C * Pow(10 / Max(2 * h / 3, e.Zmin), 1 / 6d));
            }
            Pattern Sideways(string name, string meaning, Func<double, double, double> force) => new(name, meaning, [.. d.Rows.Select((row, i) =>
            {
                double low = row.Level - (row.Level - (i + 1 < d.Rows.Length ? d.Rows[i + 1].Level : 0)) / 2, high = i == 0 ? row.Level : (row.Level + d.Rows[i - 1].Level) / 2, f = force(low, high);
                return new Load(row.Storey, x ? 0 : f, x ? f : 0, 0);
            })]);

            // Across-wind force.
            var wide = x ? t.Data?.AcrossX : t.Data?.AcrossY; var twist = x ? t.Data?.TwistX : t.Data?.TwistY; double spin = t.Data?.Frequency ?? 0, shift = t.Mode + 1; bool known = wide is { Sigma: > 0 } or { Moment: > 0 };
            const string test = "wind tunnel report", database = "Measured σCM and CM(f), as in ASCE 7-22 Table C26.11-3";
            const string source = "Not in ASCE 7 or EN 1991-1-4. Spectrum of IS 875-3:2015 10.3 (AS/NZS 1170.2), rigid square to 1:2 plans";
            string? Outside(double speed) => Wind(speed).Mean / (side * b) > 18 ? "reduced speed above 18" : depth / b is < .5 - 1e-9 or > 2 + 1e-9 ? "side ratio outside 0.5 to 2" : h / b < 3 ? "h/b below 3" : null;
            bool uneven = d.Rows.Any(row => Abs(row.Width / b - 1) > .1), stiff = side >= 1;
            double near = Worst(site, d.Name, b, h).Factor; string crowd = near > 1 ? $"; neighbours x {near:0.###}" : ""; double design = us?.Speed ?? eu!.Speed, moment = d.Rows.Sum(row => row.Force * row.Level);
            // The database is read at these reduced frequencies, f B / U at the top.
            string At(double f, double speed) => speed > 0 ? $"{f * b / Wind(speed).Mean:0.###}" : "-";
            Add("Reduced frequency for the database", "read σCM and CM(f) here", $"across: design {At(side, design)}, service {At(side, t.ServiceSpeed)}" + (spin > 0 ? $"; twisting: design {At(spin, design)}, service {At(spin, t.ServiceSpeed)}" : "") + $"; D/B {depth / b:0.##}, H/√(BD) {h / Sqrt(b * depth):0.##}", known ? NotNeeded : Estimate, "ASCE 7-22 C26.11, aerodynamic loads database");
            if (known)
            {
                double m = wide!.Moment; if (m <= 0) { ModelWriteGuard.Require(wide.Design > 0, $"Enter CM(f) at the design speed for the across-wind data, wind along {d.Name}."); m = near * Response(Reference(Wind(design).Mean, b, h).Sway, wide.Sigma, wide.Design, strength, side); }
                Add("Across-wind base moment", $"along-wind moment {moment:#,0} kNm", $"{m:#,0} kNm" + (m > moment ? ": governs" : ""), wide.Moment > 0 ? Given : Estimate, wide.Moment > 0 ? test : $"{database}, damping {strength:0.####}{crowd}");
                patterns.Add(Sideways("A" + d.Name, $"Across-wind, wind along {d.Name}", (low, high) => 1.5 * m / Pow(h, 3) * (high * high - low * low)));
            }
            else if (stiff) Add("Across-wind force", "below 1 Hz", $"{side:0.###} Hz", NotNeeded, source);
            else if (!t.Across) Add("Across-wind force", "Tick the across-wind estimate, or use a wind tunnel", "", NotChecked, us != null ? "ASCE 7-22 27.1.2" : "EN 1991-1-4 Annex E covers vortex resonance only");
            else if (Outside(design) is { } why) Add("Across-wind force", "Wind tunnel", why, NotChecked, source);
            else
            {
                var (mean, iv) = Wind(design); var c = Across(mean, iv, b, depth, h, side, strength, t.Mode); c = c with { Moment = c.Moment * near };
                Add("Across-wind base moment", $"along-wind moment {moment:#,0} kNm", $"{c.Moment:#,0} kNm" + (c.Moment > moment ? ": governs, plan a wind tunnel test" : "") + (uneven ? "; widths vary by height, average used" : ""), Estimate,
                    $"{source}: mean top speed {mean:0.#} m/s, reduced speed {c.ReducedSpeed:0.##}{(c.ReducedSpeed < 2 ? " (taken as 2)" : "")}, Cfs {c.Spectrum:0.#####}, peak factor {c.Peak:0.##}, damping {strength:0.####}{crowd}");
                patterns.Add(Sideways("A" + d.Name, $"Across-wind estimate, wind along {d.Name}", (low, high) => 1.5 * c.Moment / Pow(h, 3) * (high * high - low * low)));
            }

            // Along the wind: a test may not go below 80 % of the code.
            if ((x ? t.Data?.AlongX : t.Data?.AlongY) is > 0 and double tested) Add("Wind tunnel moment along the wind", $"at least {.8 * moment:#,0} kNm", $"{tested:#,0} kNm", tested >= .8 * moment ? Pass : us != null ? Fail : NotChecked, us != null ? "ASCE 7-22 31.4.4. Use the storey loads of the report, raised to this where needed" : "80 % is the rule of ASCE 7-22 31.4.4; EN 1991-1-4 leaves it to the authority");

            // Inner corners of an L, T, U or cross plan.
            double cut = site?.Shape == Notched ? x ? site.NotchX : site.NotchY : 0;
            if (cut > 0)
            {
                ModelWriteGuard.Require(cut < depth, $"The inner corner along {d.Name} is longer than the plan."); double qh = us != null ? .613 * Kz(us.Exposure, h) * us.Kzt * us.Ke * us.Kd * us.Speed * us.Speed / 1000 : Pressure(eu!, h); var (push, arm) = Notch(near * qh, d.Gust, us != null, cut, depth);
                Add("Inner corner, sideways", "", $"{push * h:#,0} kN with an arm of {arm:0.##} m", Estimate, "upper bound by judgement: full windward pressure on the side face of the corner, full suction on the opposite side" + crowd);
                // The corner can be at either end of the plan: one pattern for each sense of the twist.
                foreach (var (letter, sense) in new[] { ("N", 1), ("K", -1) }) patterns.Add(new(letter + d.Name, $"Inner corner, wind along {d.Name}, twist {(sense > 0 ? "+" : "-")}", [.. Sideways("", "", (low, high) => push * (high - low)).Loads.Select(l => l with { Mz = sense * (l.Fx + l.Fy) * arm })]));
            }

            // Twisting, straight along the height with the mode.
            if (twist is { Sigma: > 0 } or { Moment: > 0 })
            {
                double m = twist!.Moment; if (m <= 0) { ModelWriteGuard.Require(spin is > .02 and < 50 && twist.Design > 0, $"Enter the twisting frequency and CM(f) at the design speed for the twisting data, wind along {d.Name}."); m = near * Response(Reference(Wind(design).Mean, b, h).Twist, twist.Sigma, twist.Design, strength, spin); }
                Add("Twisting base torque", "", $"{m:#,0} kNm", twist.Moment > 0 ? Given : Estimate, twist.Moment > 0 ? test : $"{database}, damping {strength:0.####}{crowd}");
                patterns.Add(new("T" + d.Name, $"Twisting, wind along {d.Name}", [.. Sideways("", "", (low, high) => m * (Pow(high, shift) - Pow(low, shift)) / Pow(h, shift)).Loads.Select(l => new Load(l.Storey, 0, 0, l.Fx + l.Fy))]));
            }
            else if (spin >= 1) Add("Twisting base torque", "below 1 Hz", $"{spin:0.###} Hz", NotNeeded, "ASCE 7-22 26.2, rigid");
            else Add("Twisting base torque", "Enter measured coefficients or a wind tunnel torque", spin > 0 ? $"{spin:0.###} Hz" : "", NotChecked, "ASCE 7-22 C26.11: no formula in the codes");

            if (eu != null)
            {
                // Annex E. The mean speed at the top stands for the speed where the vortices act.
                double st = Strouhal(depth / b), vm = Peak(eu, h).Mean, critical = b * side / st, limit = 1.25 * vm;
                if (h / b <= 6) Add("Vortex shedding", "h/b above 6", $"{h / b:0.##}", NotNeeded, "EN 1991-1-4 E.1.2");
                else if (critical > limit) Add("Vortex shedding", $"not needed above 1.25 vm = {limit:0.#} m/s", $"vcrit {critical:0.#} m/s", NotNeeded, $"EN 1991-1-4 (E.1), (E.2), St {st:0.###}");
                else if (mass <= 0) Add("Vortex shedding", "Enter the building density", $"vcrit {critical:0.#} m/s, below 1.25 vm = {limit:0.#} m/s", NotChecked, $"EN 1991-1-4 E.1.5.2, St {st:0.###}");
                else
                {
                    var v = VortexAmplitude(b, h, st, mass, eu.Decrement, critical, vm); double inertia = near * mass * Pow(2 * PI * side, 2) * v.Amplitude / 1000;
                    Add("Vortex shedding", $"vcrit {critical:0.#} m/s is below 1.25 vm = {limit:0.#} m/s: design for it", $"amplitude {v.Amplitude * 1000:0.#} mm at the top, {v.Amplitude * Pow(2 * PI * side, 2) * Milli:0.#} milli-g", Estimate,
                        $"EN 1991-1-4 (E.6), (E.7): St {st:0.###}, Sc {v.Scruton:0.#}, clat {v.Clat:0.##}, Kw {v.Kw:0.###}, K 0.13. Fatigue is separate");
                    double p = t.Mode + 1; patterns.Add(Sideways("V" + d.Name, $"Vortex resonance, wind along {d.Name}", (low, high) => inertia * h / p * (Pow(high / h, p) - Pow(low / h, p))));
                }
                double sc = 2 * eu.Decrement * mass / (1.25 * b * b), ag = Galloping(depth / b), onset = 2 * sc / ag * side * b;
                if (mass <= 0) Add("Galloping", "Enter the building density", "", NotChecked, "EN 1991-1-4 (E.18)");
                else
                {
                    Add("Galloping", $"at least 1.25 vm = {limit:0.#} m/s", $"onset {onset:0.#} m/s", onset >= limit ? Pass : Fail, $"EN 1991-1-4 (E.18), (E.19), Sc {sc:0.#}, aG {ag:0.##}{(ag == 10 ? " (plan outside Table E.7)" : "")}");
                    if (onset / critical is > .7 and < 1.5) Add("Galloping with vortex shedding", "onset / vcrit outside 0.7 to 1.5", $"{onset / critical:0.##}", NotChecked, "EN 1991-1-4 E.2.2(3): ask a specialist");
                }
            }

            // Comfort at the top floor.
            if (t.ServiceSpeed <= 0 || mass <= 0) { Add("Top acceleration", "Enter the service speed and the building density", "", NotChecked, us != null ? "ASCE 7-22 C26.11" : "EN 1991-1-4 B.4"); continue; }
            double net = us != null ? .8 - AsceLeeward(depth / b) : EuroWindward(h / depth) - EuroLeeward(h / depth);
            var sway = us != null ? AsceAcceleration(us with { Speed = t.ServiceSpeed, Damping = t.Damping }, h, b, depth, along, net, mass, t.Mode) : EuroAcceleration(eu! with { Speed = t.ServiceSpeed, Decrement = 2 * PI * t.Damping }, h, b, along, net, mass, t.Mode);
            Add("Along-wind acceleration", "", $"{sway.Peak * Milli:0.##} milli-g peak, {sway.Rms * Milli:0.##} rms", Estimate, (us != null ? "ASCE 7-22 (C26.11-2)" : "EN 1991-1-4 (B.10), (B.4)") + $", force coefficient {net:0.##}, mass {mass / 1000:0.#} t/m");
            double cross = 0, turn = 0; string? miss = stiff || wide is { Service: > 0, Sigma: > 0 } or { Peak: > 0 } ? null : Outside(t.ServiceSpeed); bool sure = stiff || wide is { Service: > 0, Sigma: > 0 } or { Peak: > 0 }, whole = spin >= 1 || twist is { Peak: > 0 } or { Service: > 0, Sigma: > 0 };
            double top = Wind(t.ServiceSpeed).Mean, order = 2 * t.Mode + 1;
            if (wide is { Peak: > 0 }) { cross = wide.Peak / Milli; Add("Across-wind acceleration", "", $"{wide.Peak:0.##} milli-g peak", Given, test); }
            else if (wide is { Service: > 0, Sigma: > 0 }) { cross = PeakFactor(side) * order * Resonant(Reference(top, b, h).Sway, wide.Sigma, wide.Service, t.Damping) * 1000 / (mass * h * h); Add("Across-wind acceleration", "", $"{cross * Milli:0.##} milli-g peak", Estimate, database); }
            else if (!stiff && miss == null) { var (mean, iv) = Wind(t.ServiceSpeed); var c = Across(mean, iv, b, depth, h, side, t.Damping, t.Mode); cross = AcrossAcceleration(c, b, mass, t.Damping, t.Mode); Add("Across-wind acceleration", "", $"{cross * Milli:0.##} milli-g peak", Estimate, $"{source}, reduced speed {c.ReducedSpeed:0.##}"); }
            else Add("Across-wind acceleration", stiff ? "below 1 Hz" : "Wind tunnel", miss ?? $"{side:0.###} Hz", stiff ? NotNeeded : NotChecked, source);
            if (twist is { Peak: > 0 }) { turn = twist.Peak / Milli; Add("Twisting acceleration at the corner", "", $"{twist.Peak:0.##} milli-g peak", Given, test); }
            else if (twist is { Service: > 0, Sigma: > 0 })
            {
                double radius = t.Data!.Gyration; ModelWriteGuard.Require(spin is > .02 and < 50 && radius is > 0 and < 500, "Enter the twisting frequency and the radius of gyration of the floor mass.");
                turn = PeakFactor(spin) * (t.Mode + 1) * Resonant(Reference(top, b, h).Twist, twist.Sigma, twist.Service, t.Damping) * 1000 / (mass * radius * radius * h) * Sqrt(b * b + depth * depth) / 2; Add("Twisting acceleration at the corner", "", $"{turn * Milli:0.##} milli-g peak", Estimate, database);
            }
            double total = Sqrt(sway.Peak * sway.Peak + cross * cross + turn * turn) * Milli;
            Add("Top acceleration", t.Limit > 0 ? $"at most {t.Limit:0.##} milli-g" : "Enter the project limit", $"{total:0.##} milli-g" + (miss == null ? "" : " along the wind only"), // The across-wind estimate is high, so on its own it can show a pass but not a failure.
                t.Limit <= 0 || miss != null ? NotChecked : total <= t.Limit ? whole && (near == 1 || wide is { Peak: > 0 }) ? Pass : NotChecked : sure || sway.Peak * Milli > t.Limit ? Fail : NotChecked,
                "Root of the sum of squares" + (whole ? " with twisting" : ", twisting not included: enter its data, or its frequency if it is 1 Hz or more") + (near > 1 && wide is not { Peak: > 0 } ? ", neighbours not included" : "") + ". Neither code gives a limit." + (t.Limit > 0 && !sure && total > t.Limit && sway.Peak * Milli <= t.Limit ? " Above the limit only with the high across-wind estimate: use a wind tunnel" : ""));
        }
        return ([.. patterns], [.. found]);
    }

    internal sealed record Panel(string Zone, string Where, double Level, double Pressure, double Suction, string Basis);
    internal const string Enclosed = "Enclosed", Partly = "Partially enclosed";
    private static double Logs(double area, double a0, double g0, double a1, double g1) => area <= a0 ? g0 : area >= a1 ? g1 : g0 + (g1 - g0) * Log(area / a0) / Log(a1 / a0);

    /// <summary>ASCE 7-22 30.3 and 30.4, flat roof. kN/m²; pressure pushes on the panel, suction pulls.</summary>
    internal static Panel[] AmericanCladding(Result r, Asce w, double area, double parapet, string enclosure)
    {
        Panels(area, parapet); double h = r.X.H, width = Min(r.X.B, r.Y.B), feet = area / .09290304, inside = enclosure == Partly ? .55 : .18; bool tall = h > 18.3;
        double Q(double z) => .613 * Kz(w.Exposure, z) * w.Kzt * w.Ke * w.Speed * w.Speed / 1000; double qh = Q(h), low = tall ? 1 : .9;
        // Low walls: 0.9 for a roof slope up to 10°, Figure 30.3-1 note 5.
        double a = tall ? Max(.1 * width, .9) : Max(Min(.1 * width, .4 * h), Max(.04 * width, .9)), push = tall ? Logs(feet, 20, .9, 500, .6) : low * Logs(feet, 10, 1, 500, .7);
        double Up(double z) => Max(AsceMinimum, w.Kd * ((tall ? Q(z) : qh) * push + qh * inside)); double Out(double gcp) => Min(-AsceMinimum, -w.Kd * qh * (gcp + inside));
        double four = tall ? Logs(feet, 20, .9, 500, .7) : low * Logs(feet, 10, 1.1, 500, .8), five = tall ? Logs(feet, 20, 1.8, 500, 1) : low * Logs(feet, 10, 1.4, 500, .8); string wall = tall ? "ASCE 7-22 (30.4-1), Figure 30.4-1" : "ASCE 7-22 (30.3-1), Figure 30.3-1";
        var rows = new List<Panel>();
        foreach (var row in r.X.Rows)
        {
            rows.Add(new("Wall 4", "middle of the wall", row.Level, Up(row.Level), Out(four), wall)); rows.Add(new("Wall 5", $"{a:0.##} m from each corner", row.Level, Up(row.Level), Out(five), wall));
        }
        if (tall)
        {
            double edge = Logs(feet, 10, 2.3, 500, 1.6), corner = parapet >= .9 ? edge : Logs(feet, 10, 3.2, 500, 2.3); const string roof = "ASCE 7-22 (30.4-1), Figure 30.4-1, flat roof";
            rows.Add(new("Roof 1", "middle of the roof", h, AsceMinimum, Out(Logs(feet, 10, 1.4, 500, .9)), roof)); rows.Add(new("Roof 2", $"{a:0.##} m edge strip", h, AsceMinimum, Out(edge), roof)); rows.Add(new("Roof 3", "roof corners", h, AsceMinimum, Out(corner), roof));
        }
        else
        {
            // Figure 30.3-2A, slope up to 7°. Note 5: with a parapet of 0.9 m the corners count as edges, and the push of the walls acts on edges and corners.
            const string roof = "ASCE 7-22 (30.3-1), Figure 30.3-2A, flat roof"; bool screen = parapet >= .9; double Down(double gcp) => Max(AsceMinimum, w.Kd * qh * (gcp + inside)); double plain = Logs(feet, 10, .3, 100, .2), wallPush = screen ? Logs(feet, 10, 1, 500, .7) : plain, edge = Logs(feet, 10, 2.3, 500, 1.4);
            rows.Add(new("Roof 1'", $"more than {1.2 * h:0.##} m from the edge", h, Down(plain), Out(Logs(feet, 100, .9, 1000, .4)), roof)); rows.Add(new("Roof 1", $"{.6 * h:0.##} to {1.2 * h:0.##} m from the edge", h, Down(plain), Out(Logs(feet, 10, 1.7, 500, 1)), roof));
            rows.Add(new("Roof 2", $"{.6 * h:0.##} m edge strip", h, Down(wallPush), Out(edge), roof)); rows.Add(new("Roof 3", $"corners, {.6 * h:0.##} m legs {.2 * h:0.##} m wide", h, Down(wallPush), Out(screen ? edge : Logs(feet, 10, 3.2, 500, 1.4)), roof));
        }
        return [.. rows];
    }

    /// <summary>EN 1991-1-4 Tables 7.1 and 7.2 with cpi +0.2 or -0.3, whichever is worse. kN/m², cs cd taken as 1.</summary>
    internal static Panel[] EuropeanCladding(Result r, Euro w, double area, double parapet)
    {
        Panels(area, parapet); double h = r.X.H, qh = Pressure(w, h), qr = Pressure(w, h + parapet), share = Clamp(Log10(area), 0, 1); double Cpe(double one, double ten) => one - (one - ten) * share;
        var rows = new List<Panel>(); const string walls = "EN 1991-1-4 Table 7.1, cpi +0.2 or -0.3", roof = "EN 1991-1-4 Table 7.2, cpi +0.2 or -0.3";
        foreach (var d in new[] { r.X, r.Y })
        {
            double e = Min(d.B, 2 * h); string on = $", wind along {d.Name}"; double Out(double cpe) => qh * (cpe - .2);
            foreach (var row in d.Rows) { double z = h <= d.B ? h : row.Level <= d.B ? d.B : row.Level; rows.Add(new("Wall D", "windward" + on, row.Level, Pressure(w, z) * Cpe(1, .8) + .3 * qh, 0, walls)); }
            rows.Add(new("Wall A", (e >= 5 * d.L ? "whole side wall" : $"first {e / 5:0.##} m of the side wall") + on, h, 0, Out(Cpe(-1.4, -1.2)), walls));
            if (e < 5 * d.L) rows.Add(new("Wall B", (e < d.L ? $"to {e:0.##} m" : "rest of the side wall") + on, h, 0, Out(Cpe(-1.1, -.8)), walls));
            if (e < d.L) rows.Add(new("Wall C", "rest of the side wall" + on, h, 0, Out(-.5), walls));
            rows.Add(new("Wall E", "leeward" + on, h, 0, Out(EuroLeeward(h / d.L)), walls));
            double P(params (double, double)[] p) => Between(parapet / h, p); double Lift(double one, double ten) => qr * (Cpe(one, ten) - .2);
            // Table 7.2 as printed in the handbook: parapets of 0.025, 0.05 and 0.10 h; sharp eaves take the first value.
            rows.Add(new("Roof F", $"corners {e / 4:0.##} x {e / 10:0.##} m" + on, h, 0, Lift(P((.025, -2.5), (.05, -2.2), (.1, -1.8)), P((.025, -1.8), (.05, -1.6), (.1, -1.2))), roof));
            rows.Add(new("Roof G", $"edge strip {e / 10:0.##} m" + on, h, 0, Lift(P((.025, -2), (.05, -1.8), (.1, -1.4)), P((.025, -1.2), (.05, -1.1), (.1, -.8))), roof));
            rows.Add(new("Roof H", $"to {e / 2:0.##} m" + on, h, 0, Lift(-1.2, -.7), roof)); if (d.L > e / 2) rows.Add(new("Roof I", "rest of the roof" + on, h, qr * .5, Lift(-.2, -.2), roof));
        }
        return [.. rows];
    }
    private static void Panels(double area, double parapet) => ModelWriteGuard.Require(area is >= .1 and <= 1000 && parapet is >= 0 and <= 10, "Check the panel area (0.1 to 1000 m²) and the parapet height (up to 10 m).");
}
