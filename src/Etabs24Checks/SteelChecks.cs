using CSiNET8PluginExample1;
using M = CSiNET8PluginExample1.SteelMember;

/// <summary>Steel members to IS 800:2026, offline. Expected numbers come from the code's printed tables, or from a separate calculation that adds up thin strips of the section.</summary>
internal static class SteelChecks
{
    internal static void Members(Action<bool, string> must)
    {
        void Near(double actual, double expected, double part, string what) => must(Math.Abs(actual - expected) <= Math.Abs(expected) * part, $"steel: {what} {actual:G6} (expected {expected:G6})");
        void Refuses(Action run, string what) { try { run(); must(false, "steel: must refuse " + what); } catch (InvalidOperationException ex) { must(true, $"steel: refuses {what}: {ex.Message}"); } }
        M.Row One(M.Row[] rows, string check) => rows.Single(r => r.Check == check);

        // Table 9 (a) to (c): design compressive stress for fy, KL/r and buckling class.
        foreach (var (curve, fy, kl, stress) in new[] { ("a", 250, 50, 205), ("a", 250, 100, 132), ("a", 450, 80, 215), ("b", 250, 60, 181), ("b", 300, 120, 95.4), ("c", 250, 50, 183), ("c", 250, 100, 107), ("c", 340, 80, 158), ("c", 250, 200, 36.3) })
            must(Math.Abs(M.Chi(kl * Math.Sqrt(fy / (Math.PI * Math.PI * M.E)), M.Alpha(curve)) * fy / 1.1 - stress) <= (stress < 100 ? .06 : .6), $"steel: Table 9 class {curve}, fy {fy}, KL/r {kl}");
        Near(M.Chi(100 * Math.Sqrt(250 / (Math.PI * Math.PI * M.E)), .13), .629, .001, "Table 8 (a), class a0"); must(M.Alpha("d") == .76, "steel: Table 7 class d");

        // Table 2. Pure compression 27/33/37, neutral axis at mid-depth 70/80/117, with the printed rounding of the formulas.
        must(M.WebClass(27.1, 1, 1, 1) == 1 && M.WebClass(27.2, 1, 1, 1) == 2 && M.WebClass(32.9, 1, 1, 1) == 2 && M.WebClass(33, 1, 1, 1) == 3 && M.WebClass(37, 1, 1, 1) == 3 && M.WebClass(37.1, 1, 1, 1) == 4, "steel: web limits in compression");
        must(M.WebClass(70, 1, .5, -1) == 1 && M.WebClass(70.1, 1, .5, -1) == 2 && M.WebClass(80, 1, .5, -1) == 2 && M.WebClass(80.1, 1, .5, -1) == 3 && M.WebClass(118, 1, .5, -1) == 3 && M.WebClass(118.1, 1, .5, -1) == 4, "steel: web limits in bending");
        M.Section flange = new(600, 206, 10, 206, 10, 6, 250); int Of(double b) => M.FlangeClass(flange with { Bt = 2 * b * 10 + 6 }, true);
        must(Of(8.7) == 1 && Of(8.71) == 2 && Of(9.7) == 2 && Of(9.71) == 3 && Of(13.6) == 3 && Of(13.61) == 4, "steel: flange limits"); Near(M.Effective(flange with { Bt = 400 }).Bt, 278, 1e-9, "effective flange, 2 x 13.6 t + tw");

        // Section properties and buckling moments against thin strips; the unequal section uses the approximation of E-1.2, which must stay on the safe side.
        M.Section even = new(600, 250, 12, 250, 12, 6, 350), odd = new(600, 250, 16, 200, 10, 8, 350);
        foreach (var (s, a, y, iz, zp, iy, zpy) in new[] { (even, 9456, 300, 6.1424e8, 2.2617e6, 3.126e7, 3.8018e5), (odd, 10591.6, 353.27, 6.1124e8, 2.2978e6, 2.7523e7, 3.5916e5) })
        { Near(s.A, a, 1e-4, "area"); Near(s.Y, y, 1e-4, "centroid"); Near(s.Iz, iz, 2e-4, "Iz"); Near(s.Zp, zp, 2e-4, "Zp"); Near(s.Iy, iy, 2e-4, "Iy"); Near(s.Zpy, zpy, 2e-4, "Zpy"); }
        Near(M.CriticalMoment(even, true, 6000), 5.4525e8, 2e-4, "Mcr, equal flanges"); double large = M.CriticalMoment(odd, true, 6000), small = M.CriticalMoment(odd, false, 6000);
        must(large < 7.0189e8 && large > .85 * 7.0189e8 && small < 2.8884e8 && small > .85 * 2.8884e8, $"steel: Mcr, unequal flanges {large:G5} and {small:G5}, below the exact 7.0189E+08 and 2.8884E+08");
        must(odd.Y0 > 0 && Math.Abs(even.Y0) < 1e-9, "steel: the shear centre moves towards the larger flange");

        // Shear: 600 x 6 web, fy 350, λw 1.388.
        Near(M.ShearStrength(even), 329685, 1e-5, "Vd, buckling web"); must(M.ShearStrength(even, 600) > M.ShearStrength(even), "steel: stiffeners raise the shear strength");
        M.Section rolled = new(400, 180, 13.5, 180, 13.5, 8.6, 250, true, 21); Near(M.ShearStrength(rolled), 451383, 1e-5, "Vd, rolled section");

        // Whole members, worked separately.
        const double kn = 1e3, knm = 1e6; M.Point P(M.Section s, double p, double v, double m, double minor = 0) => new(s, "C1", 0, p * kn, v * kn, 0, minor * knm, m * knm);
        var slender = M.Check([P(even, 150, 120, 250)], new(9000, 1500, 3000)); Near(One(slender, "Section strength").Ratio, .523988, 1e-4, "slender web: flanges only"); must(One(slender, "Section strength").Where.Contains("slender, flanges only"), "steel: slender web is named"); Near(One(slender, "Shear").Ratio, .363984, 1e-4, "shear ratio");
        var semi = M.Check([P(even, 20, 120, -250)], new(9000, 1500, 3000)); Near(One(semi, "Section strength").Ratio, .390397, 1e-4, "semi-compact section"); Near(One(semi, "Lateral torsional buckling").Ratio, .496362, 2e-4, "buckling with the -2 flange compressed");
        Near(One(semi, "Compression with bending, weak axis").Ratio, .508202, 3e-4, "weak-axis interaction"); Near(One(semi, "Compression with bending, in plane").Ratio, .507571, 3e-4, "in-plane interaction"); Near(One(semi, "Slenderness").Ratio, 52.17686 / 180, 1e-4, "slenderness");
        must(One(M.Check([P(even, 20, 120, 250)], new(9000, 1500, 3000)), "Lateral torsional buckling").Ratio < .4, "steel: the +2 flange uses its own shorter length");
        var hot = M.Check([P(rolled, 100, 100, 180, 5)], new(6000, 3000, 3000)); Near(One(hot, "Section strength").Ratio, .819667, 1e-4, "plastic section, two axes"); Near(One(hot, "Lateral torsional buckling").Ratio, .796063, 2e-4, "rolled beam buckling");
        Near(One(hot, "Compression with bending, weak axis").Ratio, 1.004037, 3e-4, "rolled weak-axis interaction"); must(One(hot, "Compression with bending, weak axis").Status == M.Fail && One(M.Check([P(rolled, 99, 100, 179, 5)], new(6000, 3000, 3000)), "Compression with bending, weak axis").Status == M.Pass, "steel: fails just past 1.0 and passes just below"); Near(One(hot, "Compression with bending, in plane").Ratio, 0.953861, 3e-4, "rolled in-plane interaction");
        double vd = M.ShearStrength(rolled); Near(M.Flexure(rolled, 0, 1, .8 * vd, vd).Mdz, 256.96284e6, 1e-5, "moment under high shear"); must(M.Flexure(rolled, 0, 1, .6 * vd, vd).Mdz > 281e6, "steel: no reduction at 0.6 Vd"); must(M.Flexure(even, 0, 1, .61 * 329685, 329685).FlangesOnly && !M.Flexure(even, 0, 1, .6 * 329685, 329685).FlangesOnly, "steel: a web that can buckle carries shear only above 0.6 Vd");
        // Unequal flanges, the smaller one compressed: 100 kN at the centroid and 200 kN·m, shared between flange centres 587 mm apart.
        var x = P(odd with { Tw = 4 }, 100, 0, -200); var b = M.Flexure(x.S, x.P, x.M3, 0, 1); double bottom = (100 * (584 + 8 - x.S.Y) / 587 + 200 / .587) * kn; must(b.FlangesOnly && !M.Flexure(x.S, x.P, -x.M3, 0, 1).FlangesOnly, "steel: 4 mm web is slender only when the smaller flange is compressed"); Near(M.SectionRatio(x, b), bottom / (2000 * 350 / 1.1), 1e-9, "flange forces");
        Near(M.Axial(even, 9000, 3000).Pz, 2034153, 1e-4, "Pdz"); Near(M.Axial(even, 9000, 3000).Py, 1650396, 1e-4, "Pdy"); must(M.Axial(odd, 9000, 6000).Py < M.Axial(odd with { Bt = 225, Tt = 13, Bb = 225, Tb = 13 }, 9000, 6000).Py, "steel: twisting lowers the strength of unequal flanges");
        // A taper: the deep end must not be credited to the shallow one.
        M.Section deep = even with { D = 900 }; double Alone(M.Section s, double m) => One(M.Check([P(s, 100, 50, m)], new(9000, 1500, 3000)), "Compression with bending, in plane").Ratio;
        must(One(M.Check([P(even, 100, 50, 50), P(deep, 100, 50, 300)], new(9000, 1500, 3000)), "Compression with bending, in plane").Ratio >= Math.Max(Alone(even, 50), Alone(deep, 300)) - 1e-12, "steel: a tapered member is never better than its sections");

        // 15.6.1: 200ε is reached first at fy 250, 345ε² at fy 1000 only; stiffeners closer than 0.74 d allow 270ε.
        must(Math.Abs(M.WebRatio(flange with { D = 1220 }) - 1) < 1e-12 && M.WebRatio(flange with { D = 1221 }) > 1 && M.WebRatio(flange with { D = 1640 }, 1100) <= 1 && M.WebRatio(flange with { D = 1646 }, 1100) > 1, "steel: web thickness limits");
        // Fail closed.
        var blank = M.Check([P(even, 20, 120, -250)], new(double.NaN, 1500, double.NaN)); must(One(blank, "Lateral torsional buckling").Status == M.NotChecked && One(blank, "Compression with bending").Status == M.NotChecked && One(blank, "Slenderness").Status == M.NotChecked, "steel: missing lengths are not checked");
        must(One(M.Check([P(even, -20, 120, 250)], new(double.NaN, 1500, double.NaN)), "Compression with bending").Status == M.NotNeeded, "steel: no compression, no in-plane length needed");
        must(One(M.Check([P(even, 20, 0, 1)], new(1000, 1000, 180 * even.Ry)), "Slenderness").Status == M.Pass && One(M.Check([P(even, 20, 0, 1)], new(1000, 1000, 181 * even.Ry)), "Slenderness").Status == M.NotChecked && One(M.Check([P(even, 20, 0, 1)], new(1000, 1000, 251 * even.Ry)), "Slenderness").Status == M.Fail, "steel: Table 3 limits 180 and 250");
        Refuses(() => M.Check([], new(1, 1, 1)), "no forces"); Refuses(() => M.Check([P(even, double.NaN, 0, 0)], new(1, 1, 1)), "forces that are not numbers"); Refuses(() => M.Check([P(even with { Tw = 0 }, 1, 0, 0)], new(1, 1, 1)), "no web"); Refuses(() => M.Check([P(even with { Fy = 35 }, 1, 0, 0)], new(1, 1, 1)), "wrong units of yield stress"); Refuses(() => M.Check([P(even, 1, 0, 0)], new(-1, 1, 1)), "a negative length");

        // Table 6 on a two-span gable: 6 m columns, 20 m spans, ridges at mid-span.
        M.Joint J(string n, double at, double z) => new(n, at * 1000, 0, z * 1000);
        M.Joint a0 = J("A0", 0, 0), a1 = J("A1", 0, 6), b0 = J("B0", 20, 0), b1 = J("B1", 20, 6), c0 = J("C0", 40, 0), cm = J("CM", 40, 3), c1 = J("C1", 40, 6), r1 = J("R1", 10, 7), r2 = J("R2", 30, 7);
        (M.Joint, M.Joint)[] frame = [(a0, a1), (b0, b1), (c0, cm), (cm, c1), (a1, r1), (r1, b1), (b1, r2), (c1, r2)];
        Dictionary<string, M.Moved> Moves(double sway, double sag) => frame.SelectMany(m => new[] { m.Item1, m.Item2 }).Distinct().ToDictionary(j => j.Name, j => new M.Moved(j == a1 ? sway : 0, 0, j == r1 ? sag - 1 : j == a1 ? -2 : 0));
        var good = M.Deflection("S1", 0, frame, Moves(40, -20000 / 180d)); must(good.Count(r => r.Check == "Column sway") == 3 && good.Count(r => r.Check == "Rafter deflection") == 2 && good.All(r => r.Status == M.Pass), "steel: two spans and three columns at the limit pass");
        must(M.Deflection("S1", 0, frame, Moves(40.1, 0)).Count(r => r.Status == M.Fail) == 1 && M.Deflection("S1", 0, frame, Moves(0, -111.2)).Count(r => r.Status == M.Fail) == 1 && M.Deflection("S1", 3, frame, Moves(16, 0)).Count(r => r.Status == M.Fail) == 1, "steel: sway and rafter deflection fail just past the limit");
        must(M.Deflection("S1", 0, [(a0, a1), (b0, b1), (a1, b1)], Moves(0, 0)).Any(r => r.Status == M.NotChecked), "steel: a rafter with no inner joint is not checked"); must(M.Deflection("S1", 0, [(a0, a1), (b0, b1), (a1, r1)], Moves(0, 0)).Any(r => r.Check == "Rafter deflection" && r.Status == M.NotChecked), "steel: a broken rafter is not checked");
    }
}
