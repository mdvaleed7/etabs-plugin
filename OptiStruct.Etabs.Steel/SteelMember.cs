namespace CSiNET8PluginExample1;

/// <summary>
/// Strength of hot-rolled and welded I-section members, prismatic or tapered, to IS 800:2026.
/// N, mm and MPa. Compression is positive. A positive major moment compresses the top flange (the +2 face in ETABS).
/// </summary>
internal static class SteelMember
{
    internal const string Edition = "IS 800:2026", Pass = "PASS", Fail = "FAIL", NotChecked = "NOT CHECKED", NotNeeded = "NOT NEEDED";
    internal const double E = 2e5, G = E / 2.6, G0 = 1.10; // 9.1 and Table 5

    internal sealed record Section(double D, double Bt, double Tt, double Bb, double Tb, double Tw, double Fy, bool Rolled = false, double Root = 0)
    {
        // Three plates: root fillets add a little strength that is left out.
        internal double Eps => Math.Sqrt(250 / Fy);
        internal double Dw => D - Tt - Tb;
        /// <summary>Clear web depth of Fig. 2A.</summary>
        internal double Web => Dw - (Rolled ? 2 * Root : 0);
        internal double At => Bt * Tt;
        internal double Ab => Bb * Tb;
        internal double A => At + Ab + Dw * Tw;
        /// <summary>Centroid above the bottom face.</summary>
        internal double Y => (At * (D - Tt / 2) + Ab * Tb / 2 + Dw * Tw * (Tb + Dw / 2)) / A;
        internal double Iz => At * Tt * Tt / 12 + At * Math.Pow(D - Tt / 2 - Y, 2) + Ab * Tb * Tb / 12 + Ab * Math.Pow(Y - Tb / 2, 2) + Tw * Math.Pow(Dw, 3) / 12 + Dw * Tw * Math.Pow(Tb + Dw / 2 - Y, 2);
        internal double IyTop => Tt * Math.Pow(Bt, 3) / 12;
        internal double IyBottom => Tb * Math.Pow(Bb, 3) / 12;
        internal double Iy => IyTop + IyBottom + Dw * Math.Pow(Tw, 3) / 12;
        internal double Ze => Iz / Math.Max(Y, D - Y);
        internal double Zey => Iy / (Math.Max(Bt, Bb) / 2);
        internal double Zpy => (Tt * Bt * Bt + Tb * Bb * Bb + Dw * Tw * Tw) / 4;
        internal double Zp
        {
            get
            {
                double half = A / 2, y = half <= Ab ? half / Bb : half <= Ab + Dw * Tw ? Tb + (half - Ab) / Tw : D - (A - half) / Bt;
                double Part(double b, double from, double to) { double up = Math.Max(0, to - Math.Max(from, y)), down = Math.Max(0, Math.Min(to, y) - from); return b * (up * (Math.Max(from, y) + up / 2 - y) + down * (y - from - down / 2)); }
                return Part(Bb, 0, Tb) + Part(Tw, Tb, D - Tt) + Part(Bt, D - Tt, D);
            }
        }
        /// <summary>Distance between the flange centres.</summary>
        internal double Hf => D - Tt / 2 - Tb / 2;
        internal double It => (Bt * Math.Pow(Tt, 3) + Bb * Math.Pow(Tb, 3) + Dw * Math.Pow(Tw, 3)) / 3;
        internal double Iw { get { double f = IyTop / (IyTop + IyBottom); return f * (1 - f) * Iy * Hf * Hf; } } // E-1.2
        internal double Rz => Math.Sqrt(Iz / A);
        internal double Ry => Math.Sqrt(Iy / A);
        /// <summary>Shear centre above the centroid.</summary>
        internal double Y0 => D - Tt / 2 - Hf * IyBottom / (IyTop + IyBottom) - Y;
        internal bool Equal => Bt == Bb && Tt == Tb;
        /// <summary>Flange outstand: to the web face when welded, half the flange when rolled.</summary>
        internal double Outstand(bool top) => ((top ? Bt : Bb) - (Rolled ? 0 : Tw)) / 2;
    }

    /// <summary>Forces of one combination at one station, with the section there. N and N·mm.</summary>
    internal sealed record Point(Section S, string Combo, double At, double P, double V2, double V3, double M2, double M3);

    /// <summary>In-plane effective length, unbraced lengths of the two flanges and transverse stiffener spacing (0: supports only). NaN means not given.</summary>
    internal sealed record Lengths(double InPlane, double Top, double Bottom, double Stiffeners = 0);

    internal sealed record Row(string Check, double Ratio, string Status, string Where, string Clause);

    // ---------- 10.8, Table 2 ----------
    internal static int FlangeClass(Section s, bool top)
    {
        double r = s.Outstand(top) / (top ? s.Tt : s.Tb) / s.Eps; return r <= 8.7 ? 1 : r <= 9.7 ? 2 : r <= 13.6 ? 3 : 4;
    }

    /// <summary>Class of the web from the depth in compression at yield, r1, and the elastic stress ratio, r2.</summary>
    internal static int WebClass(double ratio, double eps, double r1, double r2)
    {
        double r = ratio / eps; r1 = Math.Clamp(r1, 1e-6, 1);
        if (r <= (r1 > .5 ? 122 / (5.5 * r1 - 1) : 35 / r1)) return 1;
        if (r <= (r1 > .5 ? 182 / (6.53 * r1 - 1) : 40 / r1)) return 2;
        return r <= (r2 > -1 ? 37 / (.608 + .343 * r2 + .049 * r2 * r2) : 59 * (1 - r2)) ? 3 : 4;
    }

    private static (int Web, int Flange) Classes(Section s, double p, double m)
    {
        double Stress(double y) => p / s.A + m * (y - s.Y) / s.Iz; // compression positive, y from the bottom
        double top = Stress(s.D - s.Tt), bottom = Stress(s.Tb), most = Math.Max(top, bottom); int web = 1;
        if (most > 0)
        {
            double squeezed = Math.Clamp((s.A + p / s.Fy) / 2, 0, s.A) - (m >= 0 ? s.At : s.Ab); // web area in compression at yield
            web = WebClass(s.Web / s.Tw, s.Eps, squeezed / (s.Dw * s.Tw), Math.Min(top, bottom) / most);
        }
        int flange = Math.Max(Stress(s.D - s.Tt / 2) > 0 ? FlangeClass(s, true) : 1, Stress(s.Tb / 2) > 0 ? FlangeClass(s, false) : 1);
        return (web, flange);
    }

    /// <summary>10.8.2 and Fig. 2C: the flange width beyond the semi-compact limit is left out.</summary>
    internal static Section Effective(Section s)
    {
        double Width(double b, double t) => Math.Min(b, 2 * 13.6 * s.Eps * t + (s.Rolled ? 0 : s.Tw));
        return s with { Bt = Width(s.Bt, s.Tt), Bb = Width(s.Bb, s.Tb) };
    }

    // ---------- 15.4 ----------
    internal static double ShearStrength(Section s, double stiffeners = 0)
    {
        double d = s.Web, c = stiffeners / d, kv = stiffeners <= 0 ? 5.35 : c < 1 ? 4 + 5.35 / (c * c) : 5.35 + 4 / (c * c), area = (s.Rolled ? s.D : s.Dw) * s.Tw, yield = s.Fy / Math.Sqrt(3), tau = yield;
        if (d / s.Tw > 67 * s.Eps * (stiffeners <= 0 ? 1 : Math.Sqrt(kv / 5.35)))
        {
            double critical = kv * Math.PI * Math.PI * E / (12 * (1 - .09) * Math.Pow(d / s.Tw, 2)), w = Math.Sqrt(yield / critical);
            tau = w <= .8 ? yield : w < 1.2 ? (1 - .8 * (w - .8)) * yield : yield / (w * w); // 15.4.2.2 (a)
        }
        return area * tau / G0;
    }

    // ---------- 14.1 ----------
    internal static double Alpha(string curve) => curve switch { "a0" => .13, "a" => .21, "b" => .34, "c" => .49, "d" => .76, _ => throw new ArgumentException(curve) };
    internal static double Chi(double slenderness, double alpha) { double f = .5 * (1 + alpha * (slenderness - .2) + slenderness * slenderness); return Math.Min(1, 1 / (f + Math.Sqrt(f * f - slenderness * slenderness))); }

    /// <summary>Table 10. Returns the buckling classes about z and y.</summary>
    internal static (string Z, string Y) Curves(Section s)
    {
        double t = Math.Max(s.Tt, s.Tb); bool high = s.Fy > 420;
        if (!s.Rolled) return t <= 40 ? ("b", "c") : ("c", "d");
        if (s.D / Math.Max(s.Bt, s.Bb) > 1.2) return t <= 40 ? high ? ("a0", "a") : ("a", "b") : high ? ("a", "b") : ("b", "c");
        return t <= 100 ? high ? ("a", "b") : ("b", "c") : high ? ("c", "c") : ("d", "d");
    }

    /// <summary>Design strength in axial compression about each axis, with the slenderness used.</summary>
    internal static (double Pz, double Lz, double Py, double Ly) Axial(Section s, double inPlane, double outOfPlane)
    {
        var e = Effective(s); double ae = e.At + e.Ab + (s.Dw - s.Web + Math.Min(s.Web, 37 * s.Eps * s.Tw)) * s.Tw, yield = ae * s.Fy / G0, unit = Math.PI * Math.PI * E; var (cz, cy) = Curves(s);
        double lz = Math.Sqrt(s.Fy / unit) * inPlane / s.Rz, pz = yield * Chi(lz, Alpha(cz)); if (outOfPlane <= 0) return (pz, lz, yield, 0);
        double fy = unit * s.Ry * s.Ry / (outOfPlane * outOfPlane), polar = (s.Iy + s.Iz) / s.A + s.Y0 * s.Y0, ly = Math.Sqrt(s.Fy / fy);
        // 14.1.2.2. The code gives no expression for the critical stress, so it is the elastic one for a section symmetric about its web.
        double ft = (G * s.It + unit * s.Iw / (outOfPlane * outOfPlane)) / (s.A * polar), h = 1 - s.Y0 * s.Y0 / polar;
        double coupled = (fy + ft - Math.Sqrt(Math.Pow(fy + ft, 2) - 4 * fy * ft * h)) / (2 * h), lt = Math.Sqrt(s.Fy / coupled), f = .5 * (1 + lt * lt / (ly * ly) * Alpha(cy) * Math.Max(0, ly - .2) + lt * lt);
        return (pz, lz, yield * Math.Min(Chi(ly, Alpha(cy)), Math.Min(1, 1 / (f + Math.Sqrt(f * f - lt * lt)))), Math.Max(ly, lt));
    }

    // ---------- 15.2 and Annex E ----------
    /// <summary>E-1.2 with uniform moment (c1 = c3 = 1), no warping restraint and the load at the shear centre.</summary>
    internal static double CriticalMoment(Section s, bool topCompressed, double length)
    {
        double f = (topCompressed ? s.IyTop : s.IyBottom) / (s.IyTop + s.IyBottom), yj = (f > .5 ? .8 : 1) * (2 * f - 1) * s.Hf / 2, euler = Math.PI * Math.PI * E * s.Iy / (length * length);
        return euler * (Math.Sqrt(s.Iw / s.Iy + G * s.It / euler + yj * yj) + yj);
    }

    /// <summary>Table 13.</summary>
    internal static double AlphaLt(Section s)
    {
        double t = Math.Max(s.Tt, s.Tb), root = Math.Sqrt(s.Ze / s.Zey);
        if (!s.Equal) return s.D / Math.Min(s.Bt, s.Bb) <= 2 ? s.Rolled ? .21 : .64 : s.Rolled ? .34 : .76;
        if (!s.Rolled) return t <= 40 ? Math.Min(.64, .21 * root) : Math.Min(.76, .25 * root);
        return s.D / s.Bt > 1.2 && t <= 40 ? Math.Min(.34, .12 * root) : Math.Min(.49, .16 * root);
    }

    /// <summary>15.2.2 with fm = 1. <paramref name="modulus"/> is βb·Zp.</summary>
    internal static double ChiLt(Section s, bool topCompressed, double length, double modulus)
    {
        if (length <= 0) return 1;
        double l = Math.Sqrt(modulus * s.Fy / CriticalMoment(s, topCompressed, length)); if (l < .4) return 1; // 15.2.2 (c)
        double ly = Math.Sqrt(s.Fy / (Math.PI * Math.PI * E)) * length / s.Ry, f = .5 * (1 + l * l / (ly * ly) * AlphaLt(s) * Math.Max(0, ly - .2) + l * l);
        return Math.Min(1, 1 / (f + Math.Sqrt(f * f - l * l)));
    }

    /// <summary>Section strength in bending under the forces acting with it.</summary>
    internal sealed record Bending(int Class, bool FlangesOnly, Section S, double Modulus, double Mdz, double Mdy);
    internal static Bending Flexure(Section s, double p, double m, double v, double vd)
    {
        var (web, flange) = Classes(s, p, m); int cls = Math.Max(web, flange); var e = flange == 4 ? Effective(s) : s; double unit = s.Fy / G0;
        // 15.2.1.1 (a): a slender web, or a web that can buckle in shear under high shear, carries shear only.
        bool alone = web == 4 || s.Web / s.Tw > 67 * s.Eps && v > .6 * vd; double flanges = Math.Min(e.At, e.Ab) * s.Hf;
        double z = alone ? flanges : cls <= 2 ? Math.Min(e.Zp, 1.2 * e.Ze) : e.Ze, mdz = z * unit;
        if (!alone && cls <= 2 && v > .6 * vd) mdz = Math.Min(mdz, e.Zp * unit - Math.Pow(2 * v / vd - 1, 2) * (e.Zp * unit - flanges * unit)); // 16.2.2 (a)
        return new(cls, alone, e, z, mdz, (cls <= 2 ? Math.Min(e.Zpy, 1.2 * e.Zey) : e.Zey) * unit);
    }

    /// <summary>16.3.1 at one station: the linear form, or the two flange forces when the web carries shear only.</summary>
    internal static double SectionRatio(Point x, Bending b)
    {
        double unit = x.S.Fy / G0, minor = Math.Abs(x.M2) / b.Mdy; if (!b.FlangesOnly) return Math.Abs(x.P) / (x.S.A * unit) + Math.Abs(x.M3) / b.Mdz + minor;
        double low = x.S.Y - x.S.Tb / 2, top = (x.P * low + x.M3) / x.S.Hf, bottom = x.P - top;
        return Math.Max(Math.Abs(top) / (b.S.At * unit), Math.Abs(bottom) / (b.S.Ab * unit)) + minor;
    }

    /// <summary>16.3.2.2 with Table 18. Equivalent moment factors are 1 (uniform moment), which is the safe side.</summary>
    internal static (double Weak, double Strong) Interaction(double p, double pz, double lz, double py, double ly, double minor, double major, int cls, bool twists)
    {
        double nz = p / pz, ny = p / py; bool plastic = cls <= 2;
        double kzz = 1 + (plastic ? Math.Clamp(lz - .2, 0, .8) : .6 * Math.Min(lz, 1)) * nz, kyy = 1 + (plastic ? Math.Clamp(2 * ly - .6, 0, 1.4) : .6 * Math.Min(ly, 1)) * ny;
        double kzy = (plastic ? .66 : 1) * kyy, kyz = twists ? 1 - (plastic ? .1 : .05) * Math.Min(ly, 1) * ny / .75 : (plastic ? .6 : .8) * kzz;
        return (ny + kyy * minor + kyz * major, nz + kzy * minor + kzz * major);
    }

    /// <summary>15.6.1 for webs with no longitudinal stiffener.</summary>
    internal static double WebRatio(Section s, double c = 0)
    {
        double d = s.Dw, r = d / s.Tw, e = s.Eps; bool stiff = c > 0 && c <= 3 * d;
        double service = !stiff || c >= d ? r / (200 * e) : c >= .74 * d ? c / s.Tw / (200 * e) : r / (270 * e);
        return Math.Max(service, r / (stiff && c < 1.5 * d ? 345 * e : 345 * e * e));
    }

    private static void Validate(Section s)
    {
        if (!new[] { s.D, s.Bt, s.Tt, s.Bb, s.Tb, s.Tw, s.Fy }.All(x => double.IsFinite(x) && x > 0) || s.Web <= 0 || Math.Min(s.Bt, s.Bb) <= s.Tw || s.Root < 0) throw new InvalidOperationException("The section sizes or yield stress are not valid.");
        if (s.Fy is < 200 or > 700) throw new InvalidOperationException($"Yield stress {s.Fy:0} MPa is outside 200 to 700 MPa.");
    }

    /// <summary>All strength checks of one member. Points are its stations under every combination.</summary>
    internal static Row[] Check(IReadOnlyList<Point> points, Lengths lengths)
    {
        if (points.Count == 0) throw new InvalidOperationException("No forces to check.");
        var sections = points.Select(x => x.S).Distinct().ToArray(); foreach (var s in sections) Validate(s);
        if (points.Any(x => !new[] { x.At, x.P, x.V2, x.V3, x.M2, x.M3 }.All(double.IsFinite))) throw new InvalidOperationException("The forces are not valid numbers.");
        if (new[] { lengths.InPlane, lengths.Top, lengths.Bottom }.Any(l => l < 0) || !(lengths.Stiffeners >= 0)) throw new InvalidOperationException("Lengths cannot be negative.");
        var rows = new List<Row>(); static string Status(double r) => r <= 1 + 1e-9 ? Pass : Fail; static string Place(Point x) => FormattableString.Invariant($"{x.Combo}, {x.At / 1000:0.00} m");
        void Add(string check, string clause, IEnumerable<(double Ratio, string Where)> all) { var top = all.MaxBy(x => double.IsFinite(x.Ratio) ? x.Ratio : double.PositiveInfinity); rows.Add(new(check, top.Ratio, Status(top.Ratio), top.Where, clause)); }

        Add("Web thickness", "15.6.1", sections.Select(s => (WebRatio(s, lengths.Stiffeners), FormattableString.Invariant($"depth {s.D:0} mm, d/tw {s.Dw / s.Tw:0}"))));
        var shear = sections.ToDictionary(s => s, s => ShearStrength(s, lengths.Stiffeners)); var bend = points.Select(x => Flexure(x.S, x.P, x.M3, Math.Abs(x.V2), shear[x.S])).ToArray();
        Add("Shear", "15.4", points.Select(x => (Math.Max(Math.Abs(x.V2) / shear[x.S], Math.Abs(x.V3) / ((x.S.At + x.S.Ab) * x.S.Fy / Math.Sqrt(3) / G0)), Place(x))));
        string[] names = ["plastic", "compact", "semi-compact", "slender"];
        Add("Section strength", "16.3.1", points.Select((x, i) => (SectionRatio(x, bend[i]), $"{Place(x)}, {names[bend[i].Class - 1]}{(bend[i].FlangesOnly ? ", flanges only" : "")}")));

        // The weakest section on the member sets each buckling strength, so a taper is never credited with its deep end.
        // ponytail: safe for tapers; a tapered critical load would save steel on strongly tapered columns.
        bool squeezed = points.Any(x => x.P > 1); double side = Math.Max(lengths.Top, lengths.Bottom);
        double[] chi = new double[points.Count]; string missing = "";
        for (int i = 0; i < points.Count; i++)
        {
            bool top = points[i].M3 >= 0; double l = top ? lengths.Top : lengths.Bottom; if (double.IsNaN(l) && points[i].M3 != 0) missing = "Enter the unbraced length of each compressed flange";
            chi[i] = double.IsNaN(l) ? double.NaN : ChiLt(bend[i].S, top, l, bend[i].Modulus);
        }
        double Least(bool top) => points.Select((x, i) => (x, i)).Where(t => t.x.M3 != 0 && t.x.M3 > 0 == top).Select(t => chi[t.i]).DefaultIfEmpty(1).Min();
        if (missing != "") rows.Add(new("Lateral torsional buckling", double.NaN, NotChecked, missing, "15.2.2"));
        double up = missing == "" ? Least(true) : double.NaN, down = missing == "" ? Least(false) : double.NaN; double Major(int i) => Math.Abs(points[i].M3) / Math.Min(bend[i].Mdz, (points[i].M3 >= 0 ? up : down) * bend[i].Modulus * points[i].S.Fy / G0);
        // 16.3.2.1: the relief a tension gives is left out.
        if (missing == "") Add("Lateral torsional buckling", "15.2.2", points.Select((x, i) => (Major(i), FormattableString.Invariant($"{Place(x)}, χLT {(x.M3 >= 0 ? up : down):0.00}"))));

        if (!squeezed) { rows.Add(new("Compression with bending", 0, NotNeeded, "No compression in these combinations", "16.3.2.2")); rows.Add(new("Slenderness", 0, NotNeeded, "No compression in these combinations", "Table 3")); return [.. rows]; }
        if (double.IsNaN(lengths.InPlane) || double.IsNaN(side) || missing != "") { rows.Add(new("Compression with bending", double.NaN, NotChecked, "Enter the in-plane effective length and both flange lengths", "16.3.2.2")); rows.Add(new("Slenderness", double.NaN, NotChecked, "Enter the in-plane effective length and both flange lengths", "Table 3")); return [.. rows]; }
        // The weak axis uses the longer flange length: a member held at one flange only can still twist about it.
        var axial = sections.Select(s => Axial(s, lengths.InPlane, side)).ToArray(); double pz = axial.Min(a => a.Pz), py = axial.Min(a => a.Py), lz = axial.Max(a => a.Lz), ly = axial.Max(a => a.Ly);
        var pressed = points.Select((x, i) => (x, i)).Where(t => t.x.P > 1).Select(t => (t.x, R: Interaction(t.x.P, pz, lz, py, ly, Math.Abs(t.x.M2) / bend[t.i].Mdy, Major(t.i), bend[t.i].Class, (t.x.M3 >= 0 ? up : down) < 1))).ToArray();
        Add("Compression with bending, weak axis", "16.3.2.2", pressed.Select(t => (t.R.Weak, Place(t.x)))); Add("Compression with bending, in plane", "16.3.2.2", pressed.Select(t => (t.R.Strong, Place(t.x))));
        double slender = sections.Max(s => Math.Max(lengths.InPlane / s.Rz, side / s.Ry));
        rows.Add(new("Slenderness", slender / 180, slender <= 180 ? Pass : slender <= 250 ? NotChecked : Fail, FormattableString.Invariant($"KL/r {slender:0}") + (slender is > 180 and <= 250 ? "; allowed only if wind or earthquake alone causes the compression" : ""), "Table 3"));
        return [.. rows];
    }

    // ---------- 12.6.1, Table 6 ----------
    internal static readonly (string Name, double Sway, double Rafter)[] Limits =
    [
        ("Metal sheeting", 150, 180), ("Masonry or brittle cladding", 240, 240),
        ("Metal sheeting, crane frame", 200, 180), ("Brittle cladding, cab crane frame", 400, 240)
    ];

    internal sealed record Joint(string Name, double X, double Y, double Z);
    internal sealed record Moved(double X, double Y, double Z);

    /// <summary>Sway of every column line and sag of every span between two column lines, for one combination. mm. Members are pairs of joints.</summary>
    internal static Row[] Deflection(string combo, int limits, IReadOnlyCollection<(Joint I, Joint J)> members, IReadOnlyDictionary<string, Moved> moved)
    {
        const double near = 20; var (_, sway, sag) = Limits[limits]; var rows = new List<Row>(); static double Plan(Joint a, Joint b) => double.Hypot(a.X - b.X, a.Y - b.Y);
        var upright = members.Where(m => Plan(m.I, m.J) < .1 * Math.Abs(m.I.Z - m.J.Z)).ToArray(); var rafters = members.Except(upright).ToArray(); var lines = new List<(Joint Base, Joint Top)>();
        foreach (var j in upright.SelectMany(m => new[] { m.I, m.J }))
        {
            int at = lines.FindIndex(l => Plan(l.Base, j) < near); if (at < 0) lines.Add((j, j)); else lines[at] = (j.Z < lines[at].Base.Z ? j : lines[at].Base, j.Z > lines[at].Top.Z ? j : lines[at].Top);
        }
        Row Make(string check, double value, double length, double limit, string where) => new(check, value / (length / limit), value <= length / limit + 1e-9 ? Pass : Fail, FormattableString.Invariant($"{combo}, {where}: {value:0.0} mm, limit {length / limit:0.0} mm (1/{limit:0})"), "12.6.1, Table 6");
        foreach (var (foot, top) in lines) { var a = moved[foot.Name]; var b = moved[top.Name]; rows.Add(Make("Column sway", double.Hypot(b.X - a.X, b.Y - a.Y), top.Z - foot.Z, sway, $"top joint {top.Name}")); }
        var joints = rafters.SelectMany(m => new[] { m.I, m.J }).Distinct().ToArray(); int spans = 0;
        for (int p = 0; p < lines.Count; p++) for (int q = p + 1; q < lines.Count; q++)
        {
            var a = lines[p].Top; var b = lines[q].Top; double span = Plan(a, b); if (span < near) continue;
            double Along(Joint j) => ((j.X - a.X) * (b.X - a.X) + (j.Y - a.Y) * (b.Y - a.Y)) / span; double Off(Joint j) => Math.Abs((j.X - a.X) * (b.Y - a.Y) - (j.Y - a.Y) * (b.X - a.X)) / span;
            if (lines.Where((_, k) => k != p && k != q).Any(l => Off(l.Top) < near && Along(l.Top) > near && Along(l.Top) < span - near)) continue; // a column between them
            var chain = new[] { a }.Concat(joints.Where(j => Off(j) < near && Along(j) > near && Along(j) < span - near).OrderBy(Along)).Append(b).ToArray();
            if (!chain.Zip(chain.Skip(1)).All(z => rafters.Any(m => m.I == z.First && m.J == z.Second || m.J == z.First && m.I == z.Second))) continue;
            spans++; string where = $"span {a.Name} to {b.Name}"; if (chain.Length < 3) { rows.Add(new("Rafter deflection", double.NaN, NotChecked, $"{combo}, {where}: add a joint inside the span", "12.6.1, Table 6")); continue; }
            double worst = chain[1..^1].Max(j => { double t = Along(j) / span; return Math.Abs(moved[j.Name].Z - moved[a.Name].Z * (1 - t) - moved[b.Name].Z * t); });
            rows.Add(Make("Rafter deflection", worst, span, sag, where));
        }
        if (rafters.Length > 0 && spans == 0) rows.Add(new("Rafter deflection", double.NaN, NotChecked, $"{combo}: no unbroken rafter between two selected columns", "12.6.1, Table 6"));
        return [.. rows];
    }
}
