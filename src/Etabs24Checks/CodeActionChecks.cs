using CSiNET8PluginExample1;
using Codes = CSiNET8PluginExample1.CodeCombinations;

/// <summary>American and Eurocode actions and detailing, offline. The expected numbers are typed from the standards or worked by hand, not read from the plugin.</summary>
internal static class CodeActionChecks
{
    internal static void Combinations(Action<bool, string> must)
    {
        Dictionary<string, string> D(params string[] pairs) => pairs.Select(p => p.Split('=')).ToDictionary(p => p[0], p => p[1]);
        static string Text(IEnumerable<KeyValuePair<string, double>> terms) => string.Join(" ", terms.OrderBy(t => t.Key, StringComparer.Ordinal).Select(t => FormattableString.Invariant($"{t.Key}{t.Value:0.####}")));
        static string Sort(string want) => string.Join(" ", want.Split(' ').OrderBy(x => new string([.. x.TakeWhile(char.IsLetter)]), StringComparer.Ordinal));
        void Set(string what, List<LoadStudies.Combination> got, string family, params string[] want)
        {
            var have = got.Where(c => c.Family == family).Select(c => Text(c.Terms)).ToArray(); var expected = want.Select(Sort).ToArray();
            must(have.Length == expected.Length && have.Order().SequenceEqual(expected.Order()),
                $"{what}: missing [{string.Join(", ", expected.Except(have))}], extra [{string.Join(", ", have.Except(expected))}], {have.Length} of {expected.Length}");
        }
        void Refused(string why, Action action, string says) { try { action(); must(false, "Accepted: " + why); } catch (ArgumentException ex) { must(ex.Message.Contains(says), $"{why}: {ex.Message}"); } }
        // Wind that acts together: pairs worked out by hand from the names of the wind window.
        var sets = Codes.WindSets(D("W_C1X=Wind", "W_C2XP=Wind", "W_C3B=Wind", "OLD=Wind", "W_RXP=" + Codes.RoofWind, "W_RXN=" + Codes.RoofWind, "W_RYP=" + Codes.RoofWind, "W_RYN=" + Codes.RoofWind, "W_AX=" + Codes.SideWind, "W_TX=" + Codes.SideWind)).Select(s => Text(s.Select(t => new KeyValuePair<string, double>(t.Case + "*", t.Factor)))).ToArray();
        string[] pairs = ["W_C1X*1", "W_C1X*-1", "W_C1X*1 W_RXP*1", "W_C1X*-1 W_RXN*1", "W_C2XP*1", "W_C2XP*-1", "W_C2XP*1 W_RXP*0.75", "W_C2XP*-1 W_RXN*0.75", "OLD*1", "OLD*-1", "W_C3B*1", "W_C3B*-1", "W_C3B*1 W_RXP*0.75", "W_C3B*1 W_RYN*0.75", "W_C3B*-1 W_RXN*0.75", "W_C3B*-1 W_RYP*0.75",
            .. from a in new[] { "1", "-1" } from t in new[] { "1", "-1" } from w in new[] { "1", "-1" } from roof in new[] { "", w == "1" ? " W_RXP*1" : " W_RXN*1" } select $"W_AX*{a} W_C1X*{w}{roof} W_TX*{t}"];
        must(sets.Order(StringComparer.Ordinal).SequenceEqual(pairs.Order(StringComparer.Ordinal)), $"wind sets: missing [{string.Join(", ", pairs.Except(sets))}], extra [{string.Join(", ", sets.Except(pairs))}]"); must(sets.All(s => !s.Contains("R") || !System.Text.RegularExpressions.Regex.IsMatch(s, @"R[XY][PN]\*-")), "wind sets: no roof pattern is ever reversed");
        Refused("roof pattern as ordinary wind, American", () => Us(D("D=Dead", "W_RXP=Wind")), "must not change its sign"); Refused("roof pattern as ordinary wind, Indian", () => LoadStudies.Generate(D("D=Dead", "W_RXP=Wind"), true, true, true, 1, "A", 1, 1001, 3001, null), "must not change its sign"); Refused("roof pattern without its wall wind", () => Us(D("D=Dead", "W_C1Y=Wind", "W_RXP=" + Codes.RoofWind)), "no wall wind case"); Refused("roof role on another name", () => Us(D("D=Dead", "WX=Wind", "UP=" + Codes.RoofWind)), "ends with RXP");
        List<LoadStudies.Combination> Us(Dictionary<string, string> r, Codes.Options? o = null) => Codes.Generate(Codes.Asce, r, o ?? new(true, true, true, 1), "A", 1, 5001);
        List<LoadStudies.Combination> Eu(Dictionary<string, string> r, Codes.Options? o = null) => Codes.Generate(Codes.Euro, r, o ?? new(true, true, true), "E", 1, 5001);

        // ---------- ASCE 7-22 ----------
        var all = D("D=Dead", "L=Live", "R=Roof live", "S=Snow", "W=Wind");
        Set("ASCE 7-22 2.3.1", Us(all), "ULS", "D1.4", "D1.2 L1.6 R0.5", "D1.2 L1.6 S0.3", "D1.2 L1 R1.6", "D1.2 R1.6 W0.5", "D1.2 R1.6 W-0.5", "D1.2 L1 S1", "D1.2 S1 W0.5", "D1.2 S1 W-0.5",
            "D1.2 L1 R0.5 W1", "D1.2 L1 S0.3 W1", "D1.2 W1", "D0.9 W1", "D1.2 L1 R0.5 W-1", "D1.2 L1 S0.3 W-1", "D1.2 W-1", "D0.9 W-1");
        Set("ASCE 7-22 2.4.1", Us(all), "SLS", "D1", "D1 L1", "D1 R1", "D1 S0.7", "D1 L0.75 R0.75", "D1 L0.75 S0.525", "D1 W0.6", "D1 W-0.6", "D0.6 W0.6", "D0.6 W-0.6",
            "D1 L0.75 R0.75 W0.45", "D1 L0.75 S0.525 W0.45", "D1 L0.75 R0.75 W-0.45", "D1 L0.75 S0.525 W-0.45");
        // SDS 1.0: Ev = 0.2 D, so 1.2 + 0.2 = 1.4 and 0.9 - 0.2 = 0.7; in service 1.14, 1.105 and 0.46.
        var quake = D("D=Dead", "L=Live", "S=Snow", "X=Spectrum X", "Y=Spectrum Y");
        Set("ASCE 7-22 2.3.6", [.. Us(quake).Where(c => c.Terms.ContainsKey("X"))], "ULS", "D1.4 L1 S0.15 X1 Y0.3", "D1.4 L1 S0.15 X0.3 Y1", "D1.4 X1 Y0.3", "D1.4 X0.3 Y1", "D0.7 X1 Y0.3", "D0.7 X0.3 Y1");
        Set("ASCE 7-22 2.4.5", [.. Us(quake).Where(c => c.Terms.ContainsKey("X"))], "SLS", "D1.14 X0.7 Y0.21", "D1.14 X0.21 Y0.7", "D1.105 L0.75 S0.1 X0.525 Y0.1575", "D1.105 L0.75 S0.1 X0.1575 Y0.525", "D0.46 X0.7 Y0.21", "D0.46 X0.21 Y0.7");
        Set("ASCE 7-22 redundancy 1.3, half the live load, one direction at a time", [.. Us(D("D=Dead", "L=Live", "F=Live, not reduced", "X=Static X", "Y=Static Y"), new(true, false, false, .5, 1.3, true)).Where(c => c.Terms.Keys.Any(k => k is "X" or "Y"))], "ULS",
            "D1.3 F1 L0.5 X1.3", "D1.3 F1 L0.5 X-1.3", "D1.3 X1.3", "D1.3 X-1.3", "D0.8 X1.3", "D0.8 X-1.3", "D1.3 F1 L0.5 Y1.3", "D1.3 F1 L0.5 Y-1.3", "D1.3 Y1.3", "D1.3 Y-1.3", "D0.8 Y1.3", "D0.8 Y-1.3");
        Set("ASCE 7-22 earth pressure", Us(D("D=Dead", "H=Earth pressure"), new(true, true, true)), "ULS", "D1.4 H1.6", "D1.2 H1.6", "D1.4", "D1.2");
        Set("ASCE 7-22 permanent earth pressure", Us(D("D=Dead", "H=Earth pressure", "W=Wind"), new(false, true, true, PermanentEarth: true)), "SLS", "D1 H1", "D1 H1 W0.6", "D1 H1 W-0.6", "D0.6 H1 W0.6", "D0.6 H1 W-0.6", "D1 H1 W0.45", "D1 H1 W-0.45",
            "D1 H0.6", "D1 H0.6 W0.6", "D1 H0.6 W-0.6", "D0.6 H0.6 W0.6", "D0.6 H0.6 W-0.6", "D1 H0.6 W0.45", "D1 H0.6 W-0.45");
        must(Us(all).Single(c => Text(c.Terms) == "D0.9 W1").Basis == "ASCE 7-22 2.3.1, combination 5a" && Us(quake).First(c => c.Terms["D"] == .7).Basis == "ASCE 7-22 2.3.6, combination 7", "ASCE combinations carry their number");

        // ---------- EN 1990 ----------
        var eu = D("D=Dead", "L=Live", "S=Snow", "W=Wind");
        Set("EN 1990 (6.10)", Eu(eu), "ULS", "D1.35", "D1.35 L1.5 S0.75", "D1.35 L1.05 S1.5", "D1.35 L1.5 S0.75 W0.9", "D1.35 L1.05 S1.5 W0.9", "D1.35 L1.05 S0.75 W1.5", "D1.35 W1.5", "D1 W1.5",
            "D1.35 L1.5 S0.75 W-0.9", "D1.35 L1.05 S1.5 W-0.9", "D1.35 L1.05 S0.75 W-1.5", "D1.35 W-1.5", "D1 W-1.5");
        Set("EN 1990 service", Eu(eu), "SLS", "D1", "D1 L1 S0.5", "D1 L0.7 S1", "D1 L1 S0.5 W0.6", "D1 L0.7 S1 W0.6", "D1 L0.7 S0.5 W1", "D1 L1 S0.5 W-0.6", "D1 L0.7 S1 W-0.6", "D1 L0.7 S0.5 W-1", "D1 W1", "D1 W-1",
            "D1 L0.5", "D1 L0.3 S0.2", "D1 L0.3 W0.2", "D1 L0.3 W-0.2", "D1 L0.3");
        Set("EN 1990 (6.10a) and (6.10b)", Eu(D("D=Dead", "L=Live", "W=Wind"), new(true, false, true, Split610: true)), "ULS", "D1.35", "D1.35 L1.05", "D1.35 L1.05 W0.9", "D1.35 L1.05 W-0.9", "D1.1475 L1.5", "D1.1475 L1.5 W0.9", "D1.1475 L1.5 W-0.9",
            "D1.1475 L1.05 W1.5", "D1.1475 L1.05 W-1.5", "D1.1475 W1.5", "D1.1475 W-1.5", "D1 W1.5", "D1 W-1.5");
        Set("EN 1990 6.4.3.4, shops, storage and snow above 1000 m", [.. Eu(D("D=Dead", "L=Live", "F=Live, not reduced", "R=Roof live", "S=Snow", "X=Spectrum X", "Y=Spectrum Y", "Z=Spectrum Z"), new(true, false, true, Category: "C, D or F", HighSnow: true)).Where(c => c.Terms.ContainsKey("X"))], "ULS",
            "D1 F0.8 L0.6 S0.2 X1 Y0.3 Z0.3", "D1 F0.8 L0.6 S0.2 X0.3 Y1 Z0.3", "D1 F0.8 L0.6 S0.2 X0.3 Y0.3 Z1", "D1 X1 Y0.3 Z0.3", "D1 X0.3 Y1 Z0.3", "D1 X0.3 Y0.3 Z1");
        Set("EN 1990 earth pressure both ways", Eu(D("D=Dead", "H=Earth pressure", "W=Wind"), new(true, false, true)), "ULS", "D1.35 H1.35", "D1 H1.35", "D1.35 H1", "D1.35 H1.35 W1.5", "D1.35 H1.35 W-1.5", "D1 H1 W1.5", "D1 H1 W-1.5", "D1.35 H1 W1.5", "D1.35 H1 W-1.5", "D1 H1.35 W1.5", "D1 H1.35 W-1.5");

        // ---------- refusals ----------
        Refused("no dead load", () => Us(D("L=Live")), "dead load"); Refused("unnamed gravity load", () => Us(D("D=Dead", "G=Other gravity")), "kind of load"); Refused("unknown role", () => Eu(D("D=Dead", "G=Something")), "roles");
        Refused("SDS missing", () => Us(quake, new(true, true, true)), "SDS"); Refused("redundancy factor 1.1", () => Us(quake, new(true, true, true, 1, 1.1)), "1.0 or 1.3"); Refused("vertical earthquake case", () => Us(D("D=Dead", "Z=Spectrum Z")), "0.2 SDS D");
        Refused("rain in EN 1990", () => Eu(D("D=Dead", "R=Rain")), "no rain load"); Refused("no family", () => Us(all, new(false, false, true)), "families"); Refused("overlapping numbers", () => Codes.Generate(Codes.Asce, all, new(true, true, true), "A", 1, 5), "overlap");
        Refused("a new role in the Indian set", () => LoadStudies.Generate(D("D=Dead", "S=Snow"), true, true, true, 1, "I", 1, 1001, 2001, null), "no factor for the role 'Snow'");
    }

    /// <summary>Expected values are worked by hand, from the code's own table, or from a printed example.</summary>
    internal static void Wind(Action<bool, string> must)
    {
        void Near(double actual, double expected, double tolerance, string what) => must(Math.Abs(actual - expected) <= tolerance, $"wind: {what} {actual:0.#####} (expected {expected})");
        void Refuses(Action run, string what) { try { run(); must(false, "wind: must refuse " + what); } catch (Exception ex) when (ex is InvalidOperationException or ArgumentException) { must(true, $"wind: refuses {what}: {ex.Message}"); } }

        // ASCE 7-22 Table 26.10-1. The formula of its note 1 is used; it runs up to 1 % above the printed table for exposure D.
        foreach (var (e, z, k) in new[] { ("B", 30.5, .95), ("C", 30.5, 1.26), ("D", 30.5, 1.43), ("B", 152.4, 1.46), ("C", 152.4, 1.74), ("D", 152.4, 1.89) })
            must(CodeWind.Kz(e, z) >= k - .0075 && CodeWind.Kz(e, z) <= k * 1.01, $"wind: Kz {e} at {z} m {CodeWind.Kz(e, z):0.####}, table {k}");
        must(CodeWind.Kz("C", 1) == CodeWind.Kz("C", 4.6), "wind: Kz is constant below 4.6 m");
        Near(CodeWind.AsceLeeward(.5), -.5, 0, "leeward Cp, L/B 0.5"); Near(CodeWind.AsceLeeward(1.34613), -.430774, 1e-6, "leeward Cp, L/B 1.346");
        Near(CodeWind.AsceLeeward(3), -.25, 1e-12, "leeward Cp, L/B 3"); Near(CodeWind.AsceLeeward(9), -.2, 0, "leeward Cp, L/B 9");

        // Gust factor against an independent worksheet for the 2016 edition: its mean speed is reached here by scaling V.
        const double h = 144.3, b = 25.55125, l = 34.395, v16 = 42.5823; double z0 = .6 * h;
        var a = new CodeWind.Asce(v16 / (.66 * Math.Pow(z0 / 10, 1 / 6.4)), "C", Damping: .015); var g = CodeWind.AsceGust(a, h, b, l, .2257);
        Near(g.Iz, .13957, 1e-5, "Iz"); Near(g.Background, .812736, 1e-5, "Q"); Near(g.Resonance, .933891, 1e-4, "R"); Near(g.Gr, 3.81826, 1e-4, "gR"); Near(g.G, 1.05999, 1e-4, "Gf");
        must(CodeWind.AsceGust(a, h, b, l, 1).G == .85 && !CodeWind.AsceGust(a, h, b, l, 1).Flexible && CodeWind.AsceGust(a, h, b, l, .9999).Flexible, "wind: 1 Hz divides rigid from flexible");

        // Rigid box 20 x 40 m, three storeys of 4 m, V 50 m/s, exposure C. Kz 12 m: 2.41 (12/750)^(2/9.8) = 1.03629, qh = 0.613 x 1.03629 x 2.5 = 1.58811.
        CodeWind.Storey[] box = [new("S3", 12, 4, 20, 40), new("S2", 8, 4, 20, 40), new("S1", 4, 4, 20, 40)];
        var us = CodeWind.American(box, new(50, "C"), new(2), new(2));
        double q3 = .613 * 2.41 * Math.Pow(12 / 750d, 2 / 9.8) * 2.5, q2 = .613 * 2.41 * Math.Pow(8 / 750d, 2 / 9.8) * 2.5, q1 = .613 * 2.41 * Math.Pow(4.6 / 750, 2 / 9.8) * 2.5;
        Near(q3, 1.588, .001, "qh of the box"); Near(us.X.B, 40, 1e-9, "width for wind along X"); Near(us.Y.B, 20, 1e-9, "width for wind along Y");
        Near(us.X.Rows[0].Force, .85 * .85 * (.8 * q3 + .5 * q3) * 40 * 2, 1e-6, "roof force along X, half a storey");
        Near(us.X.Rows[1].Force, .85 * .85 * (.8 * q2 + .5 * q3) * 40 * 4, 1e-6, "second floor force along X");
        Near(us.Y.Rows[2].Force, .85 * .85 * (.8 * q1 + .3 * q3) * 20 * 4, 1e-6, "first floor force along Y, L/B 2");
        CodeWind.Load P(CodeWind.Result r, string name) => r.Patterns.Single(p => p.Name == name).Loads[0]; double fx = us.X.Rows[0].Force, fy = us.Y.Rows[0].Force;
        must(us.Patterns.Length == 12 && us.Patterns.Select(p => p.Name).Distinct().Count() == 12, "wind: twelve patterns for the four cases");
        must(P(us, "C1X") == new CodeWind.Load("S3", fx, 0, 0) && P(us, "C1Y") == new CodeWind.Load("S3", 0, fy, 0), "wind: case 1 is the full force along one axis");
        Near(P(us, "C2XP").Fx, .75 * fx, 1e-9, "case 2 force"); Near(P(us, "C2XP").Mz, .75 * fx * 6, 1e-6, "case 2 torsion, 0.15 x 40 m"); Near(P(us, "C2YN").Mz, -.75 * fy * 3, 1e-6, "case 2 torsion along Y, 0.15 x 20 m");
        Near(P(us, "C3B").Fx, .75 * fx, 1e-9, "case 3 X"); Near(P(us, "C3B").Fy, -.75 * fy, 1e-9, "case 3 Y");
        Near(P(us, "C4AN").Mz, -.563 * (fx * 6 + fy * 3), 1e-6, "case 4 torsion"); Near(P(us, "C4AN").Fy, .563 * fy, 1e-9, "case 4 Y");
        Near(CodeWind.American(box, new(20, "B"), new(2), new(2)).Y.Rows[0].Pressure, .77, 0, "minimum pressure 0.77 kN/m² (27.1.5)");
        // (27.3-4) for the worksheet tower: 3.0649 m with no offset, which is less than the rigid 0.15 B, so 0.15 B stays.
        CodeWind.Storey[] tower = [new("T", 100, 100, 30, 30)]; var still = CodeWind.American(tower, new(50, "C"), new(.2), new(.2)); var offset = CodeWind.American(tower, new(50, "C"), new(.2, 20), new(.2));
        Near(still.X.Rows[0].Torsion / still.X.Rows[0].Force, 4.5, 1e-9, "flexible eccentricity, no offset"); var gt = CodeWind.AsceGust(new(50, "C"), 100, 30, 30, .2);
        double back = 1.7 * gt.Iz, bq = 3.4 * gt.Background, rr = gt.Gr * gt.Resonance;
        Near(offset.X.Rows[0].Torsion / offset.X.Rows[0].Force, (4.5 + back * Math.Sqrt(bq * bq * 20.25 + rr * rr * 400)) / (1 + back * Math.Sqrt(bq * bq + rr * rr)), 1e-9, "flexible eccentricity, 20 m offset");
        must(offset.X.Rows[0].Torsion > still.X.Rows[0].Torsion, "wind: a shear centre offset raises the torsion of a flexible building");
        // A setback: the floor below takes half of each storey at its own width.
        var step = CodeWind.American([new("U", 8, 4, 10, 10), new("L", 4, 4, 10, 30)], new(50, "C"), new(2), new(2)); Near(step.X.Rows[1].Area, 2 * 10 + 2 * 30, 1e-9, "wall area at a setback");

        // EN 1991-1-4, printed example: vb 25.95 m/s, terrain III, 5 m.
        var eu = new CodeWind.Euro(25.95, "III"); var peak = CodeWind.Peak(eu, 5);
        Near(peak.Mean, 15.73, .01, "vm"); Near(peak.Turbulence, .3554, .0001, "Iv"); Near(peak.Qp, .53915, .0005, "qp"); must(CodeWind.Peak(eu, 2) == peak, "wind: the profile is constant below zmin"); Near(CodeWind.Peak(eu, 17).Turbulence, .2478, .0002, "Iv at 17 m");
        Near(CodeWind.EuroWindward(.45), .7267, .0001, "zone D, h/d 0.45"); Near(CodeWind.EuroLeeward(.45), -.3533, .0001, "zone E, h/d 0.45");
        Near(CodeWind.EuroLeeward(3), -.6, 1e-12, "zone E, h/d 3"); Near(CodeWind.EuroLeeward(8), -.7, 0, "zone E, h/d 8");
        Near(CodeWind.EuroCorrelation(.5), .85, 0, "correlation, h/d 0.5"); Near(CodeWind.EuroCorrelation(3), .925, 1e-12, "correlation, h/d 3"); Near(CodeWind.EuroCorrelation(6), 1, 0, "correlation, h/d 6");
        // Printed example for cs cd: b 20, h 60, n1 0.5 Hz, decrement 0.05, terrain 0, vm(36 m) 37.4 m/s.
        var plain = new CodeWind.Euro(20, "0", Decrement: .05); var c = CodeWind.EuroStructural(plain with { Speed = 20 * 37.4 / CodeWind.Peak(plain, 36).Mean }, 60, 20, .5);
        Near(c.B2, .629, .001, "B²"); Near(c.R2, .944, .012, "R²"); Near(c.Kp, 3.48, .01, "kp"); Near(c.CsCd, 1.102, .01, "cs cd");

        // Strips of Figure 7.4 on a 10 x 10 x 36 m block of 4 m storeys: h > 2b, so 10 m at the bottom, 10 m at the top and strips between.
        CodeWind.Storey[] block = [.. Enumerable.Range(1, 9).Reverse().Select(i => new CodeWind.Storey("F" + i, 4 * i, 4, 10, 10))];
        var en = CodeWind.European(block, new(26, "II"), new(1.2), new(1.2)); double Q(double z) => CodeWind.Peak(new(26, "II"), z).Qp;
        Near(en.X.Rows[^1].Q, Q(10), 1e-12, "bottom strip uses b"); Near(en.X.Rows[4].Q, Q(22), 1e-12, "middle strip uses its top"); Near(en.X.Rows[1].Q, Q(36), 1e-12, "top strip uses h");
        double cs = CodeWind.EuroStructural(new(26, "II"), 36, 10, 1.2).CsCd, factor = .85 + .15 * 2.6 / 4, rear = .5 + .2 * 2.6 / 4;
        Near(en.X.Rows[4].Force, cs * factor * (.8 * Q(22) + rear * Q(36)) * 40, 1e-9, "storey force of the block");
        var low = CodeWind.European([new("R", 8, 8, 20, 20)], new(26, "II"), new(3), new(3)); Near(low.X.Rows[0].Q, Q(8), 1e-12, "h not above b: one height");
        var mid = CodeWind.European([new("R", 16, 4, 10, 10), new("M", 12, 4, 10, 10), new("N", 8, 8, 10, 10)], new(26, "II"), new(3), new(3)); Near(mid.X.Rows[2].Q, Q(10), 1e-12, "between b and 2b: lower part uses b"); Near(mid.X.Rows[1].Q, Q(16), 1e-12, "between b and 2b: upper part uses h");
        // Figure 7.1: a triangle of windward pressure and a uniform leeward one, integrated numerically.
        var row = en.X.Rows[4]; double w = .8 * Q(22), e0 = rear * Q(36), force = 0, moment = 0; const int n = 20000;
        for (int i = 0; i < n; i++) { double y = (i + .5) / n * 10 - 5, p = w * (y + 5) / 10 + e0; force += p * 10 / n; moment += p * y * 10 / n; }
        Near(row.TorsionForce, cs * factor * force * 4, 1e-6, "Figure 7.1 force"); Near(row.Torsion, cs * factor * moment * 4, 1e-5, "Figure 7.1 torsion");
        must(en.Patterns.Length == 6 && P(en, "YTN").Mz == -en.Y.Rows[0].Torsion && P(en, "YTN").Fx == 0 && P(en, "XTP").Fx == en.X.Rows[0].TorsionForce, "wind: six Eurocode patterns");

        Refuses(() => CodeWind.American(box, new(0, "C"), new(2), new(2)), "no wind speed"); Refuses(() => CodeWind.American(box, new(50, "A"), new(2), new(2)), "exposure A");
        Refuses(() => CodeWind.American(box, new(50, "C"), new(0), new(2)), "no frequency"); Refuses(() => CodeWind.American([box[0], box[2]], new(50, "C"), new(2), new(2)), "a missing storey");
        Refuses(() => CodeWind.European([new("R", 201, 201, 40, 40)], new(26, "II"), new(.2), new(.2)), "a height above 200 m"); Refuses(() => CodeWind.European([], new(26, "II"), new(1), new(1)), "no storeys");
        Refuses(() => CodeWind.European(box, new(26, "V"), new(1), new(1)), "terrain V"); Refuses(() => CodeWind.American([box[0] with { WidthX = double.NaN }, box[1], box[2]], new(50, "C"), new(2), new(2)), "a missing width");
    }

    /// <summary>Each limit is worked by hand, then tried at the limit and just past it.</summary>
    internal static void Detailing(Action<bool, string> must)
    {
        const string aci = CodeDetailing.Aci, dcm = CodeDetailing.Dcm, dch = CodeDetailing.Dch, pass = CodeDetailing.Pass, fail = CodeDetailing.Fail, none = CodeDetailing.NotNeeded;
        void Near(double actual, double expected, double tolerance, string what) => must(Math.Abs(actual - expected) <= tolerance, $"detailing: {what} {actual:0.#####} (expected {expected:0.#####})");
        void Refuses(Action run, string what) { try { run(); must(false, "detailing: must refuse " + what); } catch (InvalidOperationException ex) { must(true, $"detailing: refuses {what}: {ex.Message}"); } }
        CodeDetailing.Row One(CodeDetailing.Row[] rows, string check) => rows.Single(r => r.Check == check);
        CodeDetailing.Beam Beam(Action<CodeDetailing.Beam>? change = null)
        {
            // 400 x 600, cover 40, hoop 10, bars 25: d = 537.5.
            var m = new CodeDetailing.Beam { Width = 400, Depth = 600, Cover = 40, Fc = 30, Fy = 420, HoopFy = 420, HoopDiameter = 10, BarDiameter = 25, TopBars = 5, BottomBars = 3, TopThrough = 2, BottomThrough = 3, HoopLegs = 3, FirstHoop = 50, EndLength = 1200, EndSpacing = 130, MiddleSpacing = 260, Q0 = 3.9, T1 = 1, Tc = .6 };
            change?.Invoke(m); return m;
        }
        CodeDetailing.Column Column(Action<CodeDetailing.Column>? change = null)
        {
            // 600 x 600, cover 40, hoop 12, 12 bars of 25: core 520, pitch (600 - 80 - 24 - 25) / 3 = 157.
            var m = new CodeDetailing.Column { Width = 600, Depth = 600, ClearHeight = 3000, Cover = 40, Fc = 40, Fy = 420, HoopFy = 420, HoopDiameter = 12, BarDiameter = 25, BarsOnWidth = 4, BarsOnDepth = 4, LegsOnWidth = 4, LegsOnDepth = 4, EndLength = 600, EndSpacing = 100, MiddleSpacing = 150, Axial = 4000, Q0 = 3, T1 = 1, Tc = .6 };
            change?.Invoke(m); return m;
        }
        CodeDetailing.Wall Wall(Action<CodeDetailing.Wall>? change = null)
        {
            var m = new CodeDetailing.Wall { Length = 6000, Thickness = 400, Height = 60000, StoreyHeight = 3200, Storeys = 18, Cover = 40, Fc = 40, Fy = 420, HoopFy = 420, HoopDiameter = 12, BarDiameter = 25, Curtains = 2, VerticalDiameter = 12, VerticalSpacing = 200, HorizontalDiameter = 12, HorizontalSpacing = 200,
                BoundaryLength = 1200, BoundaryHeight = 6400, BarsAlong = 8, BarsAcross = 3, LegsAcross = 8, LegsAlong = 3, HoopSpacing = 100, Overlapping = true, Axial = 15000, Moment = 40000, Shear = 2500, DesignShear = 5000, NeutralAxis = 1500, Displacement = 600, Q0 = 3, T1 = 1.5, Tc = .6, MomentRatio = .8 };
            change?.Invoke(m); return m;
        }
        void At<T>(string code, Func<Action<T>?, T> make, Func<string, T, CodeDetailing.Row[]> check, string row, Action<T> good, Action<T> bad)
        {
            string a = One(check(code, make(good)), row).Status, b = One(check(code, make(bad)), row).Status; must(a == pass && b == fail, $"detailing: {code} {row}: {a} at the limit, {b} past it");
        }
        void AtBeam(string code, string row, Action<CodeDetailing.Beam> good, Action<CodeDetailing.Beam> bad) => At(code, Beam, CodeDetailing.Check, row, good, bad);
        void AtColumn(string code, string row, Action<CodeDetailing.Column> good, Action<CodeDetailing.Column> bad) => At(code, Column, CodeDetailing.Check, row, good, bad);
        void AtWall(string code, string row, Action<CodeDetailing.Wall> good, Action<CodeDetailing.Wall> bad) => At(code, Wall, CodeDetailing.Check, row, good, bad);

        Near(CodeDetailing.So(350), 100, 1e-9, "so at hx 350"); Near(CodeDetailing.So(275), 125, 1e-9, "so at hx 275"); Near(CodeDetailing.So(150), 150, 0, "so at hx 150"); Near(CodeDetailing.So(400), 100, 0, "so at hx 400");
        Near(CodeDetailing.Curvature(3.9, 1, .6, false), 6.8, 1e-9, "μφ, long period"); Near(CodeDetailing.Curvature(3, .4, .6, false), 7, 1e-9, "μφ, short period"); Near(CodeDetailing.Curvature(3, 1, .6, true), 7.5, 1e-9, "μφ, class B steel");
        must(CodeDetailing.Gaps(5, 3, 100).SequenceEqual([200, 200]) && CodeDetailing.Gaps(4, 3, 100).SequenceEqual([200, 100]) && CodeDetailing.Gaps(4, 2, 100).SequenceEqual([300]), "detailing: held bars are spread evenly");

        // ACI beams. d/4 = 134.4, 6 x 25 = 150, 5 x 25 = 125.
        must(CodeDetailing.Check(aci, Beam()).All(r => r.Status != fail), "detailing: ACI beam within all limits");
        AtBeam(aci, "Hoop spacing in the end zone", m => m.EndSpacing = 134.3, m => m.EndSpacing = 134.5);
        AtBeam(aci, "Hoop spacing in the end zone", m => { m.Fy = 550; m.EndSpacing = 125; }, m => { m.Fy = 550; m.EndSpacing = 126; });
        AtBeam(aci, "Hoop spacing in the end zone", m => { m.Depth = 900; m.EndSpacing = 150; }, m => { m.Depth = 900; m.EndSpacing = 151; });
        AtBeam(aci, "First hoop", m => m.FirstHoop = 50, m => m.FirstHoop = 51); AtBeam(aci, "End zone length", m => m.EndLength = 1200, m => m.EndLength = 1199);
        AtBeam(aci, "Stirrup spacing elsewhere", m => m.MiddleSpacing = 268, m => m.MiddleSpacing = 269); AtBeam(aci, "Hoop diameter", m => m.BarDiameter = 32, m => { m.BarDiameter = 36; m.HoopLegs = 2; m.TopBars = 2; m.BottomBars = 2; m.TopThrough = 2; m.BottomThrough = 2; });
        // 0.025 x 400 x 537.5 = 5375 mm²: 10 bars of 25 are 4909; 0.02 gives 4300: 8 are 3927, 9 are 4418. The width goes up with the bars, so use 700: 0.02 x 700 x 537.5 = 7525, 15 bars 7363, 16 bars 7854.
        AtBeam(aci, "Steel ratio at each face", m => { m.Fy = 550; m.Width = 700; m.TopBars = 15; m.Cover = 40; m.BarDiameter = 25; m.HoopLegs = 4; }, m => { m.Fy = 550; m.Width = 700; m.BarDiameter = 25.9; m.TopBars = 15; m.HoopLegs = 4; });
        AtBeam(aci, "Distance between held bars", m => { m.HoopLegs = 3; }, m => { m.Width = 500; m.TopBars = 3; m.TopThrough = 2; m.HoopLegs = 2; });
        AtBeam(aci, "Bottom strength at the support", m => m.BottomBars = 3, m => { m.BottomBars = 2; m.BottomThrough = 2; }); AtBeam(aci, "Bars along the whole beam", m => m.TopThrough = 2, m => m.TopThrough = 1);
        // 9.6.1.2: 1.4 / 420 x 400 x 537.5 = 716.7 mm²; two bars of 25 are 982, two of 20 are 628.
        AtBeam(aci, "Smallest steel, full length bars", m => m.TopThrough = 2, m => m.BarDiameter = 20);

        // ACI columns. Pu / Ag f'c = 0.278. Ash / s bc: Ag / Ach = 360000 / 270400 = 1.3314; 0.3 x 0.3314 x 40 / 420 = 0.009468.
        must(CodeDetailing.Check(aci, Column(m => m.EndSpacing = 90)).All(r => r.Status != fail), "detailing: ACI column within all limits");
        // 4 x 113.10 / (520 s) = 0.009468: s = 91.89.
        AtColumn(aci, "Hoop area, legs parallel to the depth", m => m.EndSpacing = 91.8, m => m.EndSpacing = 91.95);
        AtColumn(aci, "Hoop area, legs parallel to the width", m => m.EndSpacing = 91.8, m => { m.EndSpacing = 91.8; m.LegsOnDepth = 3; });
        AtColumn(aci, "End zone length", m => m.EndLength = 600, m => m.EndLength = 599); AtColumn(aci, "End zone length", m => { m.ClearHeight = 4800; m.EndLength = 800; }, m => { m.ClearHeight = 4800; m.EndLength = 799; });
        AtColumn(aci, "Hoop spacing in the end zone", m => m.EndSpacing = 150, m => m.EndSpacing = 150.5); AtColumn(aci, "Hoop spacing in the end zone", m => { m.Width = 400; m.BarsOnWidth = m.LegsOnWidth = 3; m.EndSpacing = 100; }, m => { m.Width = 400; m.BarsOnWidth = m.LegsOnWidth = 3; m.EndSpacing = 101; });
        // 2 legs hold 4 bars: hx = 471, more than 350; 3 legs: 314.
        AtColumn(aci, "Distance between held bars hx", m => m.LegsOnWidth = 3, m => m.LegsOnWidth = 2);
        // Heavy load from 0.3 x 360000 x 40 = 4320 kN: every bar held and hx 200.
        must(CodeDetailing.Check(aci, Column(m => m.Axial = 4320)).All(r => r.Check != "Every bar held") && One(CodeDetailing.Check(aci, Column(m => m.Axial = 4321)), "Every bar held").Status == pass, "detailing: ACI heavy column rule starts above 0.3 Ag f'c");
        AtColumn(aci, "Every bar held", m => m.Axial = 4400, m => { m.Axial = 4400; m.LegsOnWidth = 3; });
        // (c): 0.2 kf kn Pu / (fyt Ach), kf 1, kn 12 / 10: 0.2 x 1.2 x 10000000 / (420 x 270400) = 0.021133; s = 4 x 113.10 / (520 x 0.021133) = 41.17.
        AtColumn(aci, "Hoop area, legs parallel to the depth", m => { m.Axial = 10000; m.EndSpacing = 41.1; }, m => { m.Axial = 10000; m.EndSpacing = 41.3; });
        // Round 600: Ag / Ach = (600 / 520)² = 1.3314; 0.45 x 0.3314 x 40 / 420 = 0.014201; 4 x 113.10 / (520 s): s = 61.26.
        AtColumn(aci, "Hoop volume ratio", m => { m.Round = true; m.Axial = 3000; m.BarsOnWidth = 10; m.EndSpacing = 61.2; }, m => { m.Round = true; m.Axial = 3000; m.BarsOnWidth = 10; m.EndSpacing = 61.3; });
        // The same column at 4000 kN is above 0.3 Ag f'c (3393 kN): (f) 0.35 x 4000000 / (420 x 212372) = 0.015696, s = 55.43.
        AtColumn(aci, "Hoop volume ratio", m => { m.Round = true; m.BarsOnWidth = 10; m.EndSpacing = 55.4; }, m => { m.Round = true; m.BarsOnWidth = 10; m.EndSpacing = 55.5; });
        AtColumn(aci, "Steel ratio", m => m.BarDiameter = 25, m => m.BarDiameter = 19); AtColumn(aci, "Hoop spacing elsewhere", m => m.MiddleSpacing = 150, m => m.MiddleSpacing = 151);

        // ACI walls. Trigger: drift 0.01, limit c = 6000 / (900 x 0.01) = 666.7 mm.
        CodeDetailing.Row Need(Action<CodeDetailing.Wall> change) => One(CodeDetailing.Check(aci, Wall(change)), "Special boundary element");
        must(Need(m => m.NeutralAxis = 667).Status == "NEEDED" && Need(m => m.NeutralAxis = 666).Status == none, "detailing: ACI boundary element trigger at c 666.7 mm");
        must(Need(m => { m.Displacement = 60; m.NeutralAxis = 1334; }).Status == "NEEDED" && Need(m => { m.Displacement = 60; m.NeutralAxis = 1333; }).Status == none, "detailing: ACI drift is not taken below 0.005");
        // Stress route: 15000 kN / 2.4 m² = 6.25; 6 M / (0.4 x 36) for 1.75 MPa = 4200 kNm. Limit 0.2 x 40 = 8 MPa.
        must(Need(m => { m.Displacement = 0; m.Moment = 4201; }).Status == "NEEDED" && Need(m => { m.Displacement = 0; m.Moment = 4199; }).Status == none && Need(m => { m.Displacement = 0; m.Moment = 4201; }).Clause.StartsWith("18.10.6.3"), "detailing: ACI stress trigger at 0.2 f'c");
        // c - 0.1 lw = 900, c / 2 = 750. Extent: lw 6000, Mu / 4Vu = 4000.
        AtWall(aci, "Boundary length", m => { m.BoundaryLength = 900; m.BarsAlong = m.LegsAcross = 6; }, m => { m.BoundaryLength = 899; m.BarsAlong = m.LegsAcross = 6; }); AtWall(aci, "Boundary height", m => m.BoundaryHeight = 6000, m => m.BoundaryHeight = 5999);
        AtWall(aci, "Boundary height", m => { m.Moment = 70000; m.BoundaryHeight = 7000; }, m => { m.Moment = 70000; m.BoundaryHeight = 6999; });
        AtWall(aci, "Boundary thickness", m => m.StoreyHeight = 6400, m => m.StoreyHeight = 6401); AtWall(aci, "Thickness with a deep compression zone", m => { m.NeutralAxis = 2250; m.Thickness = 300; m.BarsAcross = m.LegsAlong = 2; }, m => { m.NeutralAxis = 2250; m.Thickness = 299; m.BarsAcross = m.LegsAlong = 2; });
        // Spacing: 400 / 3 = 133.3, 6 x 25 = 150, 4 x 25 = 100 for 690 bars.
        AtWall(aci, "Boundary hoop spacing", m => m.HoopSpacing = 133.3, m => m.HoopSpacing = 133.4); AtWall(aci, "Boundary hoop spacing", m => { m.Fy = 690; m.HoopSpacing = 100; }, m => { m.Fy = 690; m.HoopSpacing = 100.5; });
        // Ag = 480000, Ach = 1120 x 320 = 358400: 0.3 x 0.33929 x 40 / 420 = 0.0096939. Length direction, 3 legs over 320: s = 109.4. Thickness direction, 8 legs over 1120: s = 83.3.
        AtWall(aci, "Hoop area, legs parallel to the thickness", m => m.HoopSpacing = 83.3, m => m.HoopSpacing = 83.4); AtWall(aci, "Hoop area, legs parallel to the length", m => m.HoopSpacing = 109.3, m => m.HoopSpacing = 109.5);
        AtWall(aci, "Hoop shape", m => m.Overlapping = true, m => m.Overlapping = false); AtWall(aci, "Web layers", m => m.Curtains = 2, m => { m.Curtains = 1; m.VerticalDiameter = m.HorizontalDiameter = 20; });
        // 0.0025 x 400 x 200 = 200 mm² for two bars: 11.28 mm.
        AtWall(aci, "Web horizontal ratio", m => m.HorizontalDiameter = 11.3, m => m.HorizontalDiameter = 11.2); AtWall(aci, "Web bar spacing", m => m.VerticalSpacing = 450, m => m.VerticalSpacing = 451);
        // Drift capacity with b 250: 4 - (6000/250)(1500/250)/50 - 5000000/(0.66 x 6.3246 x 1500000) = 0.3214: raised to 0.015; asked 0.015 at drift 0.01.
        AtWall(aci, "Drift capacity", m => { m.Thickness = 74; m.Cover = 5; m.HoopDiameter = 6; m.BarDiameter = 12; m.BarsAcross = m.LegsAlong = 2; m.DesignShear = 1000; m.Displacement = 600; }, m => { m.Thickness = 74; m.Cover = 5; m.HoopDiameter = 6; m.BarDiameter = 12; m.BarsAcross = m.LegsAlong = 2; m.DesignShear = 1000; m.Displacement = 601; });
        // No element needed: edge ratio 18 x 490.87 / 480000 = 0.0184, above 2.8 / 420 = 0.0067, so ties at 150 mm; bars of 14 are 0.00577 and need none.
        AtWall(aci, "Boundary tie spacing", m => { m.NeutralAxis = 600; m.HoopSpacing = 150; }, m => { m.NeutralAxis = 600; m.HoopSpacing = 151; });
        must(One(CodeDetailing.Check(aci, Wall(m => { m.NeutralAxis = 600; m.BarDiameter = 14; })), "Boundary ties").Status == none, "detailing: ACI light wall ends need no ties");
        must(One(CodeDetailing.Check(aci, Wall(m => { m.Displacement = 0; m.NeutralAxis = 0; })), "Boundary length") is { Status: not CodeDetailing.NotChecked } depth && !depth.Required.Contains("Enter"), "detailing: ACI boundary length uses the neutral axis of the section when c is left blank");

        // EN 1998-1 beams. fcd 20, fyd 365.2, μφ 6.8: 0.0018 / (6.8 x 0.0018261) x 20 / 365.2 = 0.0079383 above ρ'. b d = 215000: ρ' = 3 x 490.87 / 215000 = 0.0068494; limit 0.0147877 = 3179 mm², 6.48 bars.
        must(CodeDetailing.Check(dcm, Beam()).All(r => r.Status != fail), "detailing: DCM beam within all limits");
        AtBeam(dcm, "Top steel ratio at the support", m => { m.TopBars = 6; m.Width = 400; m.BottomBars = 3; }, m => { m.TopBars = 7; m.BarDiameter = 25; });
        AtBeam(dcm, "Bottom steel at the support", m => { m.TopBars = 6; m.BottomBars = 3; }, m => { m.TopBars = 7; });
        // Spacing: h/4 150, 24 x 10 = 240, 225, 8 x 25 = 200; DCH 6 x 25 = 150, 175.
        AtBeam(dcm, "Hoop spacing in the end zone", m => m.EndSpacing = 150, m => m.EndSpacing = 151); AtBeam(dcm, "Hoop spacing in the end zone", m => { m.Depth = 1200; m.EndSpacing = 200; }, m => { m.Depth = 1200; m.EndSpacing = 201; }); AtBeam(dcm, "Hoop spacing in the end zone", m => { m.Depth = 1200; m.BarDiameter = 32; m.EndSpacing = 225; }, m => { m.Depth = 1200; m.BarDiameter = 32; m.EndSpacing = 226; });
        AtBeam(dch, "Hoop spacing in the end zone", m => { m.Depth = 1200; m.BarDiameter = 32; m.EndSpacing = 175; }, m => { m.Depth = 1200; m.BarDiameter = 32; m.EndSpacing = 176; }); AtBeam(dcm, "End zone length", m => m.EndLength = 600, m => m.EndLength = 599); AtBeam(dch, "End zone length", m => m.EndLength = 900, m => m.EndLength = 899);
        // ρmin = 0.5 x 2.8965 / 420 = 0.0034482: 741.4 mm², bars of 25: 2 are 982; of 20: 2 are 628.
        AtBeam(dcm, "Tension steel ratio, top at support and bottom along", m => m.BottomThrough = 2, m => { m.BottomThrough = 2; m.BarDiameter = 20; }); AtBeam(dch, "Bars along the whole beam", m => m.TopThrough = 2, m => m.TopThrough = 1);
        AtBeam(dch, "Steel class", m => m.ClassB = false, m => m.ClassB = true); AtBeam(dch, "Top steel along the whole beam", m => { m.TopBars = 8; m.Width = 600; m.TopThrough = 2; }, m => { m.TopBars = 9; m.Width = 600; m.TopThrough = 2; });

        // EN columns. fcd 26.667, bo = 600 - 80 - 12 = 508, gaps 157: αn = 1 - 12 x 157² / (6 x 508²) = 0.80897; αs at 100 = (1 - 100/1016)² = 0.81284.
        var (omega, alpha) = CodeDetailing.Confinement(508, 508, 4, 4, [157, 157, 157], [157, 157, 157], Math.PI * 36, 100, 420 / 1.15 / (40 / 1.5));
        Near(alpha, .80897 * .81284, 1e-4, "α of the column"); Near(omega, 8 * 113.097 / (508 * 100) * 13.6957, 1e-4, "ωwd of the column");
        // α ωwd = 0.65756 x 0.24393 = 0.16040. Needed 30 x 5 x νd x 0.0018261 x 600 / 508 - 0.035: νd = 0.60398, N = 5798 kN. q0 3: μφ 5.
        AtColumn(dcm, "Confinement α ωwd", m => { m.AtBase = true; m.Axial = 5797; }, m => { m.AtBase = true; m.Axial = 5800; });
        must(One(CodeDetailing.Check(dcm, Column()), "Confinement α ωwd").Status == none && One(CodeDetailing.Check(dch, Column()), "Confinement α ωwd").Status == pass, "detailing: DCM confines the base only, DCH every critical region");
        // DCH above the base: 2/3 q0 = 2, μφ 3: νd = (0.16040 + 0.035) / (30 x 3 x 0.0018261 x 1.18110) = 1.007, so νd 0.55 governs: 5280 kN.
        AtColumn(dch, "Axial force ratio νd", m => m.Axial = 5279, m => m.Axial = 5281); AtColumn(dcm, "Axial force ratio νd", m => m.Axial = 6239, m => m.Axial = 6241);
        AtColumn(dch, "Confinement α ωwd", m => { m.AtBase = true; m.Q0 = 4.5; m.Axial = 3600; }, m => { m.AtBase = true; m.Q0 = 4.5; m.Axial = 3650; });
        // Spacing: DCM min(254, 175, 200); DCH min(496 / 3, 125, 150).
        AtColumn(dcm, "Hoop spacing in the end zone", m => m.EndSpacing = 175, m => m.EndSpacing = 176); AtColumn(dch, "Hoop spacing in the end zone", m => m.EndSpacing = 125, m => m.EndSpacing = 126);
        AtColumn(dcm, "End zone length", m => m.EndLength = 600, m => m.EndLength = 599); AtColumn(dch, "End zone length", m => m.EndLength = 900, m => m.EndLength = 899); AtColumn(dcm, "End zone length", m => { m.ClearHeight = 1790; m.EndLength = 1790; }, m => { m.ClearHeight = 1790; m.EndLength = 1789; });
        AtColumn(dcm, "Distance between held bars", m => m.LegsOnWidth = 4, m => m.LegsOnWidth = 3); AtColumn(dcm, "Bar between the corners", m => { m.BarsOnWidth = m.LegsOnWidth = 3; }, m => { m.BarsOnWidth = m.LegsOnWidth = 2; });
        AtColumn(dch, "Hoop diameter", m => m.HoopDiameter = 10, m => m.HoopDiameter = 9.9); AtColumn(dcm, "Hoop diameter", m => m.HoopDiameter = 6, m => m.HoopDiameter = 5.9);
        // ωwd 0.08 at the base: legs of 6 mm, 8 x 28.274 / (514 s) x 13.6957: s = 75.3.
        AtColumn(dcm, "Hoop volume ωwd", m => { m.AtBase = true; m.HoopDiameter = 6; m.EndSpacing = 75; }, m => { m.AtBase = true; m.HoopDiameter = 6; m.EndSpacing = 76; });
        // Round 600: Do 508, ωwd = 4 x 113.097 / (508 s) x 13.6957; α = (1 - s/1016)²; at s 100 0.12196 x 0.81284 = 0.09914: νd = 0.13414 / 0.32353 = 0.41461, Ac 282743: 3126 kN.
        AtColumn(dcm, "Confinement α ωwd", m => { m.AtBase = m.Round = true; m.BarsOnWidth = 10; m.Axial = 3120; }, m => { m.AtBase = m.Round = true; m.BarsOnWidth = 10; m.Axial = 3132; });

        // EN walls. νd = N / (2400000 x 26.667): 0.15 at 9600 kN, 0.4 at 25600, 0.35 at 22400.
        must(One(CodeDetailing.Check(dcm, Wall(m => m.Axial = 9599)), "Confined boundary element").Status == none && CodeDetailing.Check(dcm, Wall(m => m.Axial = 9601)).Any(r => r.Check == "Boundary height") && CodeDetailing.Check(dch, Wall(m => m.Axial = 9599)).Any(r => r.Check == "Boundary height"), "detailing: DCM needs no boundary element up to νd 0.15, DCH always");
        AtWall(dcm, "Axial force ratio νd", m => m.Axial = 25599, m => m.Axial = 25601); AtWall(dch, "Axial force ratio νd", m => m.Axial = 22399, m => m.Axial = 22401);
        // Critical height: max(6000, 10000) within 12000 and 2 x 3200 = 6400 for 18 storeys; 3200 for 6. DCH one storey more.
        AtWall(dcm, "Boundary height", m => m.BoundaryHeight = 6400, m => m.BoundaryHeight = 6399); AtWall(dcm, "Boundary height", m => { m.Storeys = 6; m.BoundaryHeight = 3200; }, m => { m.Storeys = 7; m.BoundaryHeight = 3200; }); AtWall(dch, "Boundary height", m => m.BoundaryHeight = 9600, m => m.BoundaryHeight = 9599);
        // νd 0.234375, ωv = 2 x 113.097 / (200 x 400) x 13.6957 = 0.038724, bo = 308, xu = 0.273099 x 6000 x 400 / 308 = 2128 mm.
        var wall = CodeDetailing.Check(dcm, Wall()); must(One(wall, "Boundary length").Clause.Contains("xu 2,128 mm") && One(wall, "Confinement α ωwd").Clause.Contains("μφ 3.8") && One(wall, "Confinement α ωwd").Clause.Contains("ωv 0.039"), "detailing: wall neutral axis, μφ 2 x 3 x 0.8 - 1 and ωv");
        // Needed α ωwd: 30 x 3.8 x 0.273099 x 0.0018261 x 400 / 308 - 0.035 = 0.03883.
        must(One(wall, "Confinement α ωwd").Required.Contains("0.0388"), "detailing: wall confinement " + One(wall, "Confinement α ωwd").Required);
        // Up to a length of 0.2 x 6000 = 1200 the limit is hs / 15, above it hs / 10.
        AtWall(dcm, "Boundary thickness", m => { m.BoundaryLength = 1201; m.StoreyHeight = 4000; }, m => { m.BoundaryLength = 1201; m.StoreyHeight = 4001; }); AtWall(dcm, "Boundary thickness", m => { m.StoreyHeight = 6000; m.BoundaryLength = 1200; }, m => { m.StoreyHeight = 6001; m.BoundaryLength = 1200; });
        AtWall(dcm, "Web thickness", m => m.StoreyHeight = 8000, m => m.StoreyHeight = 8001); AtWall(dch, "Web bar spacing", m => m.VerticalSpacing = 250, m => m.VerticalSpacing = 251); AtWall(dch, "Web layers", m => m.Curtains = 2, m => m.Curtains = 1);
        AtWall(dcm, "Boundary hoop spacing", m => m.HoopSpacing = 154, m => m.HoopSpacing = 155); AtWall(dch, "Boundary hoop spacing", m => m.HoopSpacing = 98.6, m => m.HoopSpacing = 98.7);
        // 0.15 lw = 900 and 1.5 bw = 600 against the core length lbe - 92.
        AtWall(dcm, "Boundary length", m => { m.Axial = 9601; m.BoundaryLength = 1800; m.BarsAlong = m.LegsAcross = 12; }, m => { m.BoundaryLength = 990; m.BarsAlong = m.LegsAcross = 7; });

        Refuses(() => CodeDetailing.Check(aci, new CodeDetailing.Beam()), "an empty beam"); Refuses(() => CodeDetailing.Check(aci, Column(m => m.Fy = 600)), "bars above 550 MPa in a column"); Refuses(() => CodeDetailing.Check(aci, Column(m => m.LegsOnWidth = 5)), "more legs than bars");
        Refuses(() => CodeDetailing.Check(dcm, Column(m => m.Q0 = 0)), "no behaviour factor"); Refuses(() => CodeDetailing.Check(dcm, Wall(m => m.MomentRatio = 1.1)), "a wall that is not strong enough"); Refuses(() => CodeDetailing.Check(aci, Beam(m => m.TopBars = 12)), "bars that do not fit");
        Refuses(() => CodeDetailing.Check("IS 13920", Beam()), "another code"); Refuses(() => CodeDetailing.Check(aci, Wall(m => m.NeutralAxis = double.NaN)), "no number for c"); Refuses(() => CodeDetailing.Check(aci, Beam(m => m.Fc = 20)), "weak concrete");
    }
}
