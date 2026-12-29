using System.Windows.Forms;
using CSiNET8PluginExample1;
using ETABSv1;
using static WindLiveChecks;
using Check = CSiNET8PluginExample1.InputChecklist;
using Duct = CSiNET8PluginExample1.DuctileChecklist;
using Out = CSiNET8PluginExample1.OutputChecklist;
using Setup = CSiNET8PluginExample1.ProjectSetup;
using Tall = CSiNET8PluginExample1.TallComplianceChecklist;

/// <summary>
/// IS 13920 members and IS 16700 compliance: every calculated rule offline at and beyond its limit, and both windows on solved scratch models (--compliance-live).
/// Limits are typed here from IS 13920:2016 with Amendments 1 and 2, IS 16700:2023 and IS 456 Table 20, not read from the plugin.
/// </summary>
internal static partial class AssignmentLiveChecks
{
    private static Setup Close(Setup s, params (string Item, string Value)[] values) => values.Aggregate(s, (a, v) => Change(a, v.Item, i => i with { Value = v.Value, Status = Setup.Closed }));
    private static Setup Reopen(Setup s, string item) => Change(s, item, i => i with { Status = Setup.Open });

    /// <summary>A 100 m wall and moment frame building in zone III with every question answered Yes.</summary>
    private static Setup TallSetup()
    {
        var s = Close(AgreedSetup(), ("Building height used for the period", "100"), ("Period used, X", "2.1"), ("Period used, Y", "2"), ("Slab in-plane, ULS model", "1"), ("Slab bending, ULS model", "0.25"), ("Slab bending, SLS model", "0.35"),
            ("Foundation depth below ground, without pile length", "7"), ("Structural system (IS 16700 Tables 1 and 2)", "Structural wall + moment frame"), ("Tower plan above the podium, longer side", "50"), ("Tower plan above the podium, shorter side", "20"),
            ("Plan, elevation and surroundings simple enough to do without a wind tunnel", "Yes"), ("Wind tunnel study done", "No"), ("Building use for the acceleration limit", "Residential"), ("Largest combined acceleration in the 10-year wind", "0.18"),
            ("Boreholes at this building", "3"), ("Largest main bar in beams that meet columns", "25"), ("Coupled shear walls in the building", "No"));
        return Close(s, Setup.Questions.Select(q => (q.Text, "Yes")).ToArray());
    }

    /// <summary>Called by --apply-ui-offline.</summary>
    internal static void ComplianceOffline(Action<bool, string> must)
    {
        static Check.Fact<T> Fact<T>(T value) => new(value);
        static Check.Fact<T> None<T>() => new("Not read here.", false);
        double[] frame = [1, 1, 1, .1, .7, .7, 1, 1], beam = [1, 1, 1, .1, .35, .35, 1, 1], wall = [.7, .7, 1, 1, 1, 1, 1, 1, 1, 1], slab = [1, 1, 1, .25, .25, .25, 1, 1, 1, 1];
        Check.Member[] members = [new("C1", Check.Role.Column, "S1", "COL", true, 40, frame), new("B1", Check.Role.Beam, "S1", "BM", true, 30, beam), new("W1", Check.Role.Wall, "S1", "WL", true, 40, wall), new("F1", Check.Role.Slab, "S1", "SL", true, 30, slab)];
        Check.Seismic eqx = new("EQX", "0.16", "II", "1.2", "5", "User Defined", "2.1", true, false, "S3", "Base"), eqy = eqx with { Name = "EQY", Period = "2", X = false, Y = true };
        var input = new Check.Facts(Fact((0d, new Check.Storey[] { new("S3", 3, 100) })), Fact(members), Fact<Check.Seismic[]>([eqx, eqy]), Fact<string[]>([]), Fact<Check.Spectrum[]>([]), Fact<(string, double)[]>([]), Fact<string[]>([]), Fact<(string, double)[]>([]),
            Fact(("Iterative Based on Loads", new Check.DeltaLoad[] { new("Dead", 1.2, false, true, "dead"), new("Live", .5, false, false, "live") })), Fact<string[]>([]), Fact(1d), Fact<(string, bool)[]>([]), Fact<(double, (string, string)[])>((1, [])),
            Fact<Check.Bars[]>([new("COL", Check.Role.Column, true, 500, 415, [40])]), Fact<(string, double)[]>([]), Fact<(string, double?)[]>([]), None<Check.Combination[]>(), Fact(new Dictionary<string, string[]>()), None<(string, double, bool?)>(), Fact<string[]>([]));

        // ---------- IS 13920 ----------
        var good = new Duct.Facts(Fact<Duct.Beam[]>([new("B1", 300, 600, 5000, 900, true), new("B2", 200, 500, 2000, 900, true)]), Fact<Duct.Column[]>([new("C1", 500, 1250, 625000, 40, false), new("C2", 600, 600, 282743, 30, true)]),
            Fact<Duct.Wall[]>([new("W1", 160, 3000, 40)]), Fact<Duct.Pier[]>([new("P1", 4000, 200, 40)]), Fact(new Dictionary<string, double> { ["C1"] = 10000, ["C2"] = 3392 }),
            Fact(new Dictionary<string, Duct.Force> { ["P1"] = new(2560, false) }), Fact<Duct.Coupling[]>([new("S1", 1500, 1000, 200, 25, 135)]), Fact<Duct.Joint[]>([new("C1", .8, 1.4)]));
        var setup = TallSetup();
        void Is(string want, string item, Duct.Facts f, string why, Setup? s = null, string says = "", Check.Facts? i = null)
        {
            var row = Duct.Compare(s ?? setup, i ?? input, f).Single(r => r.Item == item);
            must(row.Result == want && $"{row.Model} {row.Note}".Contains(says) && (want != Check.NotChecked || row.Note != ""), $"IS 13920, {why}: {item} = {row.Result} {row.Model} {row.Note}");
        }
        Duct.Facts B(Func<Duct.Beam, Duct.Beam> edit) => good with { Beams = Fact(good.Beams.Value.Select((b, k) => k == 0 ? edit(b) : b).ToArray()) };
        Duct.Facts C(Func<Duct.Column, Duct.Column> edit) => good with { Columns = Fact(good.Columns.Value.Select((b, k) => k == 0 ? edit(b) : b).ToArray()) };
        const string grade = "Concrete grade", steel = "Steel grade of beams and columns", shape = "Beam width / depth", width = "Beam width", span = "Beam depth / clear span", wide = "Beam width / width allowed by the column", axial = "Column axial stress / fck, earthquake combinations",
            least = "Least column size", bars = "Least column size / beam bar", aspect = "Column width / depth", strong = "Column strength / beam strength at joints, from ETABS", joint = "Joint shear stress / strength, from ETABS",
            thick = "Wall thickness", longer = "Wall length / thickness", shear = "Wall shear stress / τc,max", diagonal = "Coupling beam shear stress / 0.1 √fck (Ls / D)";
        foreach (string item in new[] { grade, steel, shape, width, span, wide, axial, least, bars, aspect, joint, thick, longer, shear, diagonal }) Is(Check.Pass, item, good, "at or within the limit");
        Check.Facts Graded(double g, bool? known = true) => input with { Members = Fact(members.Select((m, k) => k == 1 ? m with { GradeMPa = g, Concrete = known } : m).ToArray()) };
        Is(Check.Pass, grade, good, "M25 above 15 m", i: Graded(25)); Is(Check.Fail, grade, good, "M20 above 15 m in zone III", i: Graded(20), says: "B1");
        Is(Check.Pass, grade, good, "M20 in zone II", Close(setup, ("Seismic zone", "II")), i: Graded(20)); Is(Check.Pass, grade, good, "M20 at 15 m", Close(setup, ("Building height used for the period", "15")), i: Graded(20));
        Is(Check.NotChecked, grade, good, "M20 with the zone open", Reopen(setup, "Seismic zone"), "not closed", Graded(20)); Is(Check.NotChecked, grade, good, "a material that is not readable", i: Graded(double.NaN, null), says: "B1");
        Is(Check.Fail, steel, good, "Fe 600", i: input with { Bars = Fact<Check.Bars[]>([new("COL", Check.Role.Column, true, 600, 415, [40])]) }, says: "COL"); Is(Check.Fail, steel, good, "Fe 250 links", i: input with { Bars = Fact<Check.Bars[]>([new("COL", Check.Role.Column, true, 500, 250, [40])]) });
        Is(Check.NotChecked, shape, B(b => b with { Width = 180 }), "0.30 is only not preferred", says: "prefers"); Is(Check.Fail, width, B(b => b with { Width = 199 }), "199 mm", says: "B1"); Is(Check.NotChecked, width, B(b => b with { Width = double.NaN }), "a beam that is not rectangular", says: "B1");
        Is(Check.Pass, span, B(b => b with { Depth = 1250 }), "a quarter"); Is(Check.Fail, span, B(b => b with { Depth = 1260 }), "over a quarter", says: "B1"); Is(Check.NotChecked, span, B(b => b with { Depth = 1260, Whole = false }), "a short piece of a beam", says: "pieces"); Is(Check.Pass, span, B(b => b with { Whole = false }), "a piece that is long enough");
        Is(Check.Fail, wide, B(b => b with { Width = 901 }), "wider than the column allows"); Is(Check.Pass, wide, B(b => b with { Widest = double.PositiveInfinity }), "framing into walls only"); Is(Check.NotChecked, wide, B(b => b with { Widest = double.NaN }), "a column at an angle");
        must(Duct.WidestBeam(400, 600) == 400 + 2 * 400 && Duct.WidestBeam(600, 400) == 600 + 2 * 300, "IS 13920 6.1.4: 1200 mm for a 400 x 600 column either way round");
        void Axial(string want, double kn, string why) => Is(want, axial, good with { AxialKN = Fact(new Dictionary<string, double> { ["C1"] = kn, ["C2"] = 3392 }) }, why); // 0.40 x 40 x 625000 = 10 000 kN
        Axial(Check.Fail, 10010, "10 010 kN on 500 x 1250 M40"); Is(Check.NotChecked, axial, good with { AxialKN = Fact(new Dictionary<string, double> { ["C1"] = 9000 }) }, "a column without forces", says: "C2");
        Is(Check.Pass, least, C(c => c with { Least = 300 }), "300 mm"); Is(Check.Fail, least, C(c => c with { Least = 299 }), "299 mm"); Is(Check.Fail, bars, good, "32 mm bars need 640 mm", Close(setup, ("Largest main bar in beams that meet columns", "32"))); Is(Check.NotChecked, bars, good, "bar still open", Reopen(setup, "Largest main bar in beams that meet columns"), "not closed");
        Is(Check.Fail, aspect, C(c => c with { Least = 495 }), "0.396", says: "clause 10");
        Is(Check.NotChecked, strong, good, "ETABS shows no failure, which is no proof", says: "least"); Is(Check.Fail, strong, good with { Joints = Fact<Duct.Joint[]>([new("C1", .8, 1.39)]) }, "1.39"); foreach (var (n, want) in new[] { (4, Check.Fail), (5, Check.NotChecked) }) Is(want, strong, good with { Joints = Fact<Duct.Joint[]>([new("C1", .8, 1.5), new("C2", .8, 1, true)]) }, $"a weak roof column in {n} storeys", i: input with { Storeys = Fact((0d, Enumerable.Range(1, n).Select(k => new Check.Storey("S" + k, 3, 3 * k)).ToArray())) }, says: n > 4 ? "7.2.1.3" : "C2"); Is(Check.NotChecked, strong, good with { Joints = Fact<Duct.Joint[]>([new("C1", .8, double.NaN)]) }, "no ratio");
        Is(Check.NotChecked, joint, good with { Joints = Fact<Duct.Joint[]>([new("C1", .84, 1.5)]) }, "0.84 may rest on 1.2 √fck", says: "opposite"); Is(Check.Fail, joint, good with { Joints = Fact<Duct.Joint[]>([new("C1", 1.01, 1.5)]) }, "1.01");
        Is(Check.Fail, thick, good, "160 mm with coupled walls", Close(setup, ("Coupled shear walls in the building", "Yes"))); Is(Check.Fail, thick, good with { Walls = Fact<Duct.Wall[]>([new("W1", 149, 3000, 40)]) }, "149 mm"); Is(Check.NotChecked, thick, good, "coupled walls not answered", Reopen(setup, "Coupled shear walls in the building"), "not closed");
        Is(Check.Fail, longer, good with { Piers = Fact<Duct.Pier[]>([new("P1", 790, 200, 40)]) }, "3.95"); Is(Check.NotChecked, longer, good with { Piers = Fact<Duct.Pier[]>([new("P1", double.NaN, double.NaN, 40)]) }, "an L-shaped pier", says: "P1");
        Duct.Facts Pier(double kn, bool tension) => good with { PierForces = Fact(new Dictionary<string, Duct.Force> { ["P1"] = new(kn, tension) }) }; // 4.0 x 200 x 0.8 x 4000 = 2560 kN
        Is(Check.Fail, shear, Pier(2570, false), "2570 kN on 4000 x 200 M40"); Is(Check.Pass, shear, Pier(2560, true), "tension does not change the IS 13920 limit");
        Is(Check.NotChecked, diagonal, good with { Couplings = Fact<Duct.Coupling[]>([new("S1", 1500, 1000, 200, 25, 136)]) }, "136 kN on 1500 x 1000 x 200 M25, limit 135", says: "diagonal");
        foreach (var (fck, most) in new[] { (15, 2.5), (20, 2.8), (25, 3.1), (30, 3.5), (35, 3.7), (40, 4.0), (60, 4.0) }) must(Duct.ShearMax(fck) == most, $"IS 456 Table 20: M{fck} {most}"); must(Duct.ShearMax(39.9999) == 4 && double.IsNaN(Duct.ShearMax(double.NaN)), "IS 456 Table 20: M40 read in other units, and no grade");
        var empty = new Duct.Facts(None<Duct.Beam[]>(), None<Duct.Column[]>(), None<Duct.Wall[]>(), None<Duct.Pier[]>(), None<Dictionary<string, double>>(), None<Dictionary<string, Duct.Force>>(), None<Duct.Coupling[]>(), None<Duct.Joint[]>());
        must(Duct.Compare(setup, input with { Members = None<Check.Member[]>(), Bars = None<Check.Bars[]>() }, empty).All(r => r.Result == Check.NotChecked && r.Note != ""), "IS 13920: nothing read, nothing passes");
        var bare = new Duct.Facts(Fact<Duct.Beam[]>([]), Fact<Duct.Column[]>([]), Fact<Duct.Wall[]>([]), Fact<Duct.Pier[]>([]), Fact(new Dictionary<string, double>()), Fact(new Dictionary<string, Duct.Force>()), Fact<Duct.Coupling[]>([]), Fact<Duct.Joint[]>([]));
        must(Duct.Compare(setup, input with { Members = Fact<Check.Member[]>([]), Bars = Fact<Check.Bars[]>([]) }, bare).All(r => r.Result == Check.NotChecked && r.Note != ""), "IS 13920: a model without members, nothing passes");

        // ---------- IS 16700 ----------
        var level = Fact(new Out.Terrace("corners", [[200, 200, 200, 200]])); var drift = Fact<Out.Drift[]>([new("S3", .001), new("S2", .002), new("S1", .001)]); var stiff = Fact<Out.Stiffness[]>([new("S3", [100]), new("S2", [70]), new("S1", [150])]);
        var output = new Out.Facts(None<Out.Deflection>(), Fact(Modes((2.4, .7, 0, 0), (2, 0, .7, 0), (1.8, 0, 0, .7))), level, level, level, level, Fact(new Out.Shear(100, 1100, 1)), Fact(new Out.Shear(100, 1100, 1)), stiff, stiff, drift, drift, Fact<string[]>(["S3", "S2", "S1"]),
            None<Out.Loading>(), None<Out.Floor[]>(), None<Out.Floor[]>(), drift, drift, Fact(100000d));
        // Largest coefficient without R: 2000 x 0.002 / 30 = 0.1333, and 1.5 times that is exactly 0.2.
        Check.Fact<Tall.Cut[]> Cuts(double gravity) => Fact<Tall.Cut[]>([new("S3", 100, 30, 30), new("S2", gravity, 30, 30), new("S1", 100, 30, 30)]); var cuts = Cuts(1999);
        void Row(string want, string clause, string item, string why, Setup? s = null, Check.Facts? i = null, Out.Facts? o = null, Duct.Facts? d = null, Check.Fact<Tall.Cut[]>? c = null, bool uls = true, string says = "")
        {
            var row = Tall.Compare(s ?? setup, i ?? input, o ?? output, d ?? good, c ?? cuts, uls).Single(r => r.Ref == clause && r.Item == item);
            must(row.Result == want && $"{row.Model} {row.Note}".Contains(says) && (want is not (Check.NotChecked or Check.NotNeeded) || row.Note != ""), $"IS 16700 {clause}, {why}: {row.Result} {row.Model} {row.Note}");
        }
        const string system = "Structural system (IS 16700 Tables 1 and 2)", high = "Building height used for the period", zone = "Seismic zone", tunnel = "Wind tunnel study done";
        foreach (bool uls in new[] { true, false })
        {
            // Table 5, serviceability: columns and walls 0.9, beams 0.7, slabs 0.35.
            var service = input with { Members = Fact(members.Zip([[1, 1, 1, .1, .9, .9, 1, 1], [1, 1, 1, .1, .7, .7, 1, 1], [.9, .9, 1, 1, 1, 1, 1, 1, 1, 1], new[] { 1, 1, 1, .35, .35, .35, 1, 1, 1, 1 }], (m, k) => m with { Factors = k }).ToArray()) };
            var all = Tall.Compare(setup, uls ? input : service, output, good, cuts, uls); var wrong = all.Where(r => r.Result is Check.Fail || r.Result == Check.NotChecked && !r.Note.Contains("LS model")).Select(r => $"{r.Ref} {r.Item}: {r.Result} {r.Note}").ToArray();
            must(wrong.Length == 0 && all.Count(r => r.Result == Check.Pass) > 40, $"IS 16700: a compliant {(uls ? "ULS" : "SLS")} model has {all.Count(r => r.Result == Check.Pass)} passes and nothing open. {string.Join("; ", wrong)}");
            must(all.Select(r => r.Ref).First() == "1.1" && all.Last().Ref == "11.3.2" && all.All(r => Setup.Questions.All(q => q.Text != r.Item) || r.Result == Check.NotNeeded || r.Note.Contains("not calculated")), "IS 16700: rows in the order of the code, answers are marked as answers");
        }
        // Tables 1 and 2, typed from the code: moment frame, distributed walls, wall + moment frame, wall + perimeter frame, wall + tube.
        foreach (var (z, heights, slender) in new[] { ("V", new[] { 0, 120, 150, 150, 180 }, new[] { 0, 8, 8, 9, 9 }), ("IV", [0, 150, 200, 200, 225], [0, 8, 8, 9, 9]), ("III", [60, 200, 225, 225, 250], [4, 8, 8, 9, 10]), ("II", [80, 250, 250, 250, 250], [5, 9, 9, 10, 10]) })
            for (int k = 0; k < 5; k++)
            {
                var s = Close(setup, (zone, z), (system, Setup.TallSystems[k])); s = Change(s, "Podium: backstay checked with the upper and lower stiffness of Table 6", i => i with { Status = Setup.NotNeeded, Note = "No podium" });
                Setup H(double h, double b) => Close(s, (high, FormattableString.Invariant($"{h}")), ("Tower plan above the podium, shorter side", FormattableString.Invariant($"{b}")));
                if (heights[k] == 0) { Row(Check.Fail, "5.1.1", "Height for the structural system", $"moment frame in zone {z}", H(60, 20), says: "not allowed"); Row(Check.Fail, "5.1.2", "Height / width", $"moment frame in zone {z}", H(60, 20)); continue; }
                Row(Check.Pass, "5.1.1", "Height for the structural system", $"zone {z}, system {k + 1}, {heights[k]} m", H(heights[k], 40)); Row(Check.Fail, "5.1.1", "Height for the structural system", $"zone {z}, system {k + 1}, over {heights[k]} m", H(heights[k] + .1, 40));
                Row(Check.Pass, "5.1.2", "Height / width", $"zone {z}, system {k + 1}, {slender[k]}", H(10 * slender[k] + 20, 10 + 20d / slender[k])); Row(Check.Fail, "5.1.2", "Height / width", $"zone {z}, system {k + 1}, over {slender[k]}", H(100, 99d / slender[k]));
            }
        Row(Check.NotChecked, "5.1.2", "Height / width", "slender with a podium", Close(setup, ("Tower plan above the podium, shorter side", "12")), says: "podium");
        Row(Check.Pass, "1.1", "Height", "250 m", Close(setup, (high, "250"))); Row(Check.Fail, "1.1", "Height", "251 m", Close(setup, (high, "251")));
        must(Tall.Compare(Close(setup, (high, "50")), input, output, good, cuts, true).All(r => r.Result is Check.NotChecked && r.Note.Contains("above 50 m") || r.Note.Contains("LS model")), "IS 16700: nothing is judged for 50 m");
        must(Tall.Compare(Reopen(setup, high), input, output, good, cuts, true).All(r => r.Result == Check.NotChecked), "IS 16700: nothing is judged while the height is open");
        Row(Check.Fail, "5.2.2", "Plan length / width", "101 / 20", Close(setup, ("Tower plan above the podium, longer side", "101"))); Row(Check.Pass, "5.2.2", "Plan length / width", "sides entered the other way round", Close(setup, ("Tower plan above the podium, longer side", "20"), ("Tower plan above the podium, shorter side", "50")), says: "2.5");
        Row(Check.Fail, "5.3 a", "Storey stiffness / storey above, X", "0.69", o: output with { StiffX = Fact<Out.Stiffness[]>([new("S3", [100]), new("S2", [69]), new("S1", [150])]) }, says: "S2"); Row(Check.NotChecked, "5.3 a", "Storey stiffness / storey above, Y", "no stiffness", o: output with { StiffY = Fact<Out.Stiffness[]>([new("S3", []), new("S2", [])]) });
        Row(Check.Fail, "5.4.1", "Movement of the top floor, wind X", "201 mm on 100 m", o: output with { WindX = Fact(new Out.Terrace("c", [[201, 200, 200, 200]])) }, uls: false); Row(Check.Fail, "5.4.1", "Storey drift in earthquake", "0.0041", o: output with { DriftY = Fact<Out.Drift[]>([new("S3", .001), new("S2", .0041), new("S1", .001)]) });
        Row(Check.Fail, "5.5.1", "Twisting period / shorter sideways period", "1.82 / 2", o: output with { Modes = Fact(Modes((2.4, .7, 0, 0), (2, 0, .7, 0), (1.82, 0, 0, .7))) });
        Row(Check.Pass, "5.7.1.1", "Lowest concrete grade", "M30"); Row(Check.Fail, "5.7.1.1", "Lowest concrete grade", "M25", i: Graded(25));
        const string crush = "Concrete above M70 tested for a crushing strain of 0.002"; Row(Check.Pass, "5.7.1.2", "Highest concrete grade", "M70", i: Graded(70)); Row(Check.NotChecked, "5.7.1.2", "Highest concrete grade", "M75, not answered", i: Graded(75)); Row(Check.Fail, "5.7.1.2", "Highest concrete grade", "M75 without tests", Close(setup, (crush, "No")), Graded(75)); Row(Check.Pass, "5.7.1.2", "Highest concrete grade", "M75 with tests", Close(setup, (crush, "Yes")), Graded(75));
        var slow = output with { Modes = Fact(Modes((5.1, .7, 0, 0), (2, 0, .7, 0), (1.8, 0, 0, .7))) };
        Row(Check.Fail, "6.2.1", "Wind tunnel study", "period 5.1 s without a study", o: slow, says: "5.1"); Row(Check.Pass, "6.2.1", "Wind tunnel study", "period 5.1 s with a study", Close(setup, (tunnel, "Yes")), o: slow); Row(Check.Fail, "6.2.1", "Wind tunnel study", "151 m", Close(setup, (high, "151"))); Row(Check.Pass, "6.2.1", "Wind tunnel study", "150 m", Close(setup, (high, "150")));
        Row(Check.NotChecked, "6.2.1", "Wind tunnel study", "no modes read", o: output with { Modes = None<CSiNET8PluginExample1.SeismicReviewEngine.Mode[]>() }); Row(Check.Fail, "6.2.1", "Wind tunnel study", "complex shape", Close(setup, ("Plan, elevation and surroundings simple enough to do without a wind tunnel", "No")));
        Row(Check.NotNeeded, "6.2.2.2", "Tunnel study: design base shear at least 70 % of IS 875 (Part 3)", "no study"); Row(Check.NotChecked, "6.2.2.2", "Tunnel study: design base shear at least 70 % of IS 875 (Part 3)", "a study, not answered", Close(setup, (tunnel, "Yes")));
        const string sway = "Largest combined acceleration in the 10-year wind"; Row(Check.Fail, "6.2.3", "Largest acceleration in the 10-year wind", "0.19 residential", Close(setup, (sway, "0.19"))); Row(Check.Pass, "6.2.3", "Largest acceleration in the 10-year wind", "0.25 mercantile", Close(setup, (sway, "0.25"), ("Building use for the acceleration limit", "Mercantile")));
        Row(Check.NotNeeded, "6.3.1", "Vertical earthquake", "zone III"); Row(Check.NotChecked, "6.3.1", "Vertical earthquake", "zone V, nothing in the model", Close(setup, (zone, "V"))); Row(Check.Fail, "6.3.1", "Vertical earthquake", "zone V, agreed without", Close(setup, (zone, "V"), ("Vertical earthquake applied", "No"))); Row(Check.Pass, "6.3.1", "Vertical earthquake", "zone V with a case", Close(setup, (zone, "V")), input with { VerticalCases = Fact<string[]>(["SPECZ"]) });
        Row(Check.Fail, "6.3.3", "Least base shear", "1.09 % in zone III", o: output with { ShearY = Fact(new Out.Shear(100, 1090, 1)) });
        // 100 m: 0.0672 x 100^0.75 = 2.125 s for walls, 0.0644 x 100^0.9 = 4.063 s for frames.
        Check.Facts Period(string x) => input with { Seismic = Fact<Check.Seismic[]>([eqx with { Period = x }, eqy]) };
        Row(Check.Fail, "6.3.4", "Period used for the base shear", "2.13 s with walls", Close(setup, ("Period used, X", "2.13")), Period("2.13"), says: "2.125"); Row(Check.Pass, "6.3.4", "Period used for the base shear", "4.06 s, moment frame", Close(setup, ("Period used, X", "4.06"), (system, "Moment frame")), Period("4.06")); Row(Check.Fail, "6.3.4", "Period used for the base shear", "the model has another period", i: Period("2.4"));
        Row(Check.Fail, "7.2", "Stiffness factors, ULS model", "agreed walls at 0.6", Close(setup, ("Wall in-plane, ULS model", "0.6")), says: "Wall"); Row(Check.Fail, "7.2", "Stiffness factors, ULS model", "gross columns in the model", i: input with { Members = Fact(members.Select((m, k) => k == 0 ? m with { Factors = [1, 1, 1, 1, 1, 1, 1, 1] } : m).ToArray()) }, says: "C1");
        Row(Check.Fail, "7.2 d", "Loads for P-Delta", "other loads agreed", Close(setup, ("Loads in P-Delta", "Gravity with self-weight"))); Row(Check.Fail, "7.3.9", "P-Delta effects", "switched off", i: input with { PDelta = Fact(("None", Array.Empty<Check.DeltaLoad>())) });
        const string theta = "Drift stability coefficient, X"; Row(Check.Pass, "7.3.10", theta, "0.2 with 1.5 times gravity", says: "S2"); Row(Check.NotChecked, "7.3.10", theta, "just above", c: Cuts(2010), says: "Tall building stability"); Row(Check.NotChecked, "7.3.10", theta, "0.2 with R of 5", c: Cuts(14900)); Row(Check.Fail, "7.3.10", theta, "0.201 with R of 5", c: Cuts(15100));
        Row(Check.NotChecked, "7.3.10", theta, "a storey without shear", c: Fact<Tall.Cut[]>([new("S3", 100, 0, 0), new("S2", 100, 30, 30)]), says: "S3");
        Row(Check.NotNeeded, "7.3.13", "Construction sequence", "100 m"); Row(Check.Fail, "7.3.13", "Construction sequence", "160 m", Close(setup, (high, "160"))); Row(Check.Pass, "7.3.13", "Construction sequence", "160 m, staged", Close(setup, (high, "160")), input with { Staged = Fact<string[]>(["SEQ"]) });
        Duct.Facts Thick(double t, double h) => good with { Walls = Fact<Duct.Wall[]>([new("W1", t, h, 40)]) };
        Row(Check.Fail, "8.5.1", "Wall thickness", "159 mm", d: Thick(159, 3000)); Row(Check.Fail, "8.5.1", "Wall thickness", "200 mm for 4.2 m", d: Thick(200, 4200)); Row(Check.Pass, "8.5.1", "Wall thickness", "210 mm for 4.2 m", d: Thick(210, 4200));
        Row(Check.Fail, "8.5.8", "Wall shear stress / limit", "tension halves the limit", d: Pier(1290, true)); Row(Check.Pass, "8.5.8", "Wall shear stress / limit", "half with tension", d: Pier(1280, true));
        Row(Check.Pass, "8.5.8", "Coupling beam shear stress / limit", "279 kN = 0.5 x 3.1", d: good with { Couplings = Fact<Duct.Coupling[]>([new("S1", 1500, 1000, 200, 25, 279)]) }); Row(Check.Fail, "8.5.8", "Coupling beam shear stress / limit", "280 kN", d: good with { Couplings = Fact<Duct.Coupling[]>([new("S1", 1500, 1000, 200, 25, 280)]) });
        Row(Check.Fail, "9.4", "Foundation depth", "6 m raft for 100 m", Close(setup, ("Foundation depth below ground, without pile length", "6"))); Row(Check.Pass, "9.3.1", "Boreholes: number and depth", "3 boreholes, 40 m for a 20 m raft", setup); Row(Check.Fail, "9.3.1", "Boreholes: number and depth", "2 boreholes", Close(setup, ("Boreholes at this building", "2"))); Row(Check.NotChecked, "9.8.1", "Settlement and angular distortion", "100 mm on sand", Close(setup, ("Largest calculated settlement under gravity", "100"))); Row(Check.Fail, "9.8.1", "Settlement and angular distortion", "126 mm", Close(setup, ("Largest calculated settlement under gravity", "126")));
        var asked = Setup.Questions.Single(q => q.Clause == "8.5.13 b"); Row(Check.NotNeeded, asked.Clause, asked.Text, "zone III"); Row(Check.Pass, asked.Clause, asked.Text, "zone IV", Close(setup, (zone, "IV")));
        foreach (var (z, h, needed) in new[] { ("V", "60", true), ("IV", "150", false), ("IV", "151", true), ("III", "151", true), ("II", "200", false) }) Row(needed ? Check.Pass : Check.NotNeeded, "11.1", "Accelerometers planned", $"zone {z}, {h} m", Close(setup, (zone, z), (high, h)));
        var plain = Setup.Questions.Single(q => q.Clause == "5.6.2.2"); Row(Check.Fail, plain.Clause, plain.Text, "answered No", Close(setup, (plain.Text, "No"))); Row(Check.NotChecked, plain.Clause, plain.Text, "still open", Reopen(setup, plain.Text)); Row(Check.NotNeeded, plain.Clause, plain.Text, "marked not needed", Change(setup, plain.Text, i => i with { Status = Setup.NotNeeded, Note = "One floor only" }), says: "One floor only");
        must(Setup.Questions.Select(q => q.Text).Distinct().Count() == Setup.Questions.Length, "IS 16700: every question has its own wording");

        foreach (var form in new ChecklistForm[] { new TallComplianceForm(null!), new DuctileChecklistForm(null!) }) using (form)
        {
            _ = form.Handle; foreach (var c in Tree(form)) _ = c.Handle; Press(form, "Check model");
            must(Status(form).Contains("ULS or SLS") && !Named<Button>(form, "Export…").Enabled, form.Text + " window: asks which model this is");
        }
    }

    internal static int RunCompliance(string folder, int? pid = null)
    {
        using var answers = new DialogAnswers();
        return Session(folder, pid, [("members", Members), ("american", American), ("eurocode", Eurocode)]);
    }

    /// <summary>Separate members with hand sums, and a small ductile frame designed by ETABS.</summary>
    private static void Members(cSapModel m, string folder, string name)
    {
        Start(m, 2); Ok(m.PropMaterial.SetWeightAndMass("QA_C", 1, 25), "Unit weight"); Ok(m.PropMaterial.SetOConcrete_1("QA_C", 40000, false, 0, 1, 1, .002, .0035, -.1, 0, 0), "Concrete grade"); string steel = "QA_500"; Ok(m.PropMaterial.SetMaterial(steel, eMatType.Rebar), "Rebar"); Ok(m.PropMaterial.SetORebar_1(steel, 5e5, 5.5e5, 5e5, 5.5e5, 2, 1, .01, .09, -.1, false), "Rebar strength");
        Ok(m.PropFrame.SetRectangle("QA_C46", "QA_C", .4, .6), "Column 400 along X, 600 along Y"); Ok(m.PropFrame.SetCircle("QA_CO", "QA_C", .5), "Round column"); Ok(m.PropFrame.SetRectangle("QA_WIDE", "QA_C", .5, 1.3), "Wide beam");
        foreach (var (p, type) in new[] { ("EQX", eLoadPatternType.Quake), ("QA_LL", eLoadPatternType.Live) }) Ok(m.LoadPatterns.Add(p, type, 0, true), "Pattern " + p);
        void Combo(string c, params (string Case, double Factor)[] parts) { Ok(m.RespCombo.Add(c, 0), "Combination"); foreach (var (k, f) in parts) { var t = eCNameType.LoadCase; Ok(m.RespCombo.SetCaseList(c, ref t, k, f), "Combination part"); } }
        Combo("U1", ("Dead", 1.5), ("QA_LL", 1.5)); Combo("U2", ("Dead", 1.2), ("QA_LL", 1.2), ("EQX", 1.2)); Combo("U3", ("Dead", .9), ("EQX", 1.5)); Combo("U4", ("Dead", .9), ("EQX", -1.5));

        // One ductile bay each way on two storeys: beams of 500 x 300 on 400 x 600 columns.
        (double X, double Y)[] at = [(0, 0), (6, 0), (6, 6), (0, 6)]; var tops = new List<string>();
        for (int k = 0; k < 2; k++) for (int i = 0; i < 4; i++)
        {
            var (x, y) = at[i]; var (x2, y2) = at[(i + 1) % 4]; string id = "", p = "", q = "";
            Ok(m.FrameObj.AddByCoord(x, y, k * Hc, x, y, (k + 1) * Hc, ref id, "QA_C46"), "Column"); Ok(m.FrameObj.GetPoints(id, ref p, ref q), "Joints"); if (k == 0) Fix(m, p); tops.Add(q);
            Ok(m.FrameObj.AddByCoord(x, y, (k + 1) * Hc, x2, y2, (k + 1) * Hc, ref id, "QA_BM"), "Beam"); Ok(m.FrameObj.SetLoadDistributed(id, "QA_LL", 1, 10, 0, 1, 20, 20), "Beam load");
        }
        foreach (string p in tops) Load(m, p, "EQX", fx: 60);
        // Stand-alone members at Story1, away from the frame.
        var post = Frame(m, 20, 0, 0, 20, 0, Hc, "QA_CO", false); Load(m, post.J, "QA_LL", fz: -2000); Load(m, post.J, "EQX", fz: -500);
        var turned = Frame(m, 30, 0, 0, 30, 0, Hc, "QA_C46", false); Ok(m.FrameObj.SetLocalAxes(turned.Name, 30), "Column at 30 degrees");
        string wide = "", skew = "", other = ""; Ok(m.FrameObj.AddByCoord(20, 0, Hc, 25, 0, Hc, ref wide, "QA_WIDE"), "Wide beam on the round column"); Ok(m.FrameObj.AddByCoord(30, 0, Hc, 35, 0, Hc, ref skew, "QA_WIDE"), "Wide beam on the turned column"); Ok(m.FrameObj.AddByCoord(30, 10, Hc, 35, 10, Hc, ref other, "QA_BM"), "Beam on nothing");
        foreach (string b in new[] { wide, skew, other }) { string p = "", q = ""; Ok(m.FrameObj.GetPoints(b, ref p, ref q), "Joints"); Fix(m, q); if (b == other) Fix(m, p); }
        // A straight pier of 1.5 + 2.5 m, 0.2 m thick; an L-shaped pier; a pier with a coupling beam 1.5 m long and 1 m deep on its free edge.
        string A(double[] x, double[] y, double[] z, string pier, string spandrel = "")
        {
            string id = ""; Ok(m.AreaObj.AddByCoord(4, ref x, ref y, ref z, ref id, "QA_WL"), "Wall"); if (pier != "") Ok(m.AreaObj.SetPier(id, pier), "Pier label"); if (spandrel != "") Ok(m.AreaObj.SetSpandrel(id, spandrel), "Spandrel label");
            if (z[0] == 0) { int n = 0; string[] p = []; Ok(m.AreaObj.GetPoints(id, ref n, ref p), "Joints"); foreach (string q in p) { double a = 0, b = 0, c = 0; Ok(m.PointObj.GetCoordCartesian(q, ref a, ref b, ref c), "Joint"); if (c == 0) Fix(m, q); } } return id;
        }
        foreach (string p in new[] { "P1", "P2", "P3" }) if (m.PierLabel.GetPier(p) != 0) Ok(m.PierLabel.SetPier(p), "Pier"); Ok(m.SpandrelLabel.SetSpandrel("S1", false), "Spandrel");
        A([40, 41.5, 41.5, 40], [0, 0, 0, 0], [0, 0, Hc, Hc], "P1"); string right = A([41.5, 44, 44, 41.5], [0, 0, 0, 0], [0, 0, Hc, Hc], "P1"); A([60, 62, 62, 60], [0, 0, 0, 0], [0, 0, Hc, Hc], "P3"); string link = A([62, 63.5, 63.5, 62], [0, 0, 0, 0], [Hc - 1, Hc - 1, Hc, Hc], "", "S1");
        A([50, 53, 53, 50], [0, 0, 0, 0], [0, 0, Hc, Hc], "P2"); A([50, 50, 50, 50], [0, 3, 3, 0], [0, 0, Hc, Hc], "P2");
        string Corner(string area, double x, double z) { int n = 0; string[] p = []; Ok(m.AreaObj.GetPoints(area, ref n, ref p), "Joints"); return p.First(q => { double a = 0, b = 0, c = 0; Ok(m.PointObj.GetCoordCartesian(q, ref a, ref b, ref c), "Joint"); return Math.Abs(a - x) + Math.Abs(c - z) < 1e-6; }); }
        Load(m, Corner(right, 44, Hc), "EQX", fx: 400, fz: 900); Load(m, Corner(link, 63.5, Hc), "EQX", fz: -80);

        string file = Path.Combine(folder, "NOT_FOR_CONSTRUCTION_members.EDB"); SaveNew(m, file); Close(TallSetup(), ("Building height used for the period", "8")).Save(Setup.PathFor(file));
        Duct.Facts Read() => Duct.Read(m, Check.Read(m));
        string Why<T>(Check.Fact<T> f) { try { _ = f.Value; return ""; } catch (InvalidOperationException ex) { return ex.Message; } }
        var early = Read(); Expect(early.Columns.Value.Length == 10 && Why(early.AxialKN).Contains("Run the analysis") && Why(early.PierForces).Contains("Run the analysis") && Why(early.Joints).Contains("design") | Why(early.Joints).Contains("not IS 456"), $"without results: sizes are read, forces are not ({Why(early.Joints)})");
        Expect(!m.GetModelIsLocked(), "the analysis was not run by the check");
        Ok(m.DesignConcrete.SetCode("IS 456:2000"), "Concrete design code");
        Ok(m.PropFrame.SetRebarColumn("QA_C46", "QA_500", "QA_500", 1, 1, .06, 0, 4, 4, "25", "10", .15, 3, 3, false), "Column bars, 12 of 25 mm"); foreach (string s in new[] { "QA_BM", "QA_WIDE" }) Ok(m.PropFrame.SetRebarBeam(s, "QA_500", "QA_500", .06, .06, 0, 0, 0, 0), "Beam bars");
        int fn = 0; string[] all = []; Ok(m.FrameObj.GetNameList(ref fn, ref all), "Frames");
        foreach (string id in all) { Ok(m.DesignConcrete.Indian_IS_456_2000.SetOverwrite(id, 1, 1), "Ductile"); string sec = "", auto = ""; Ok(m.FrameObj.GetSection(id, ref sec, ref auto), "Section"); if (sec == "QA_BM") for (int k = 13; k <= 16; k++) Ok(m.DesignConcrete.Indian_IS_456_2000.SetOverwrite(id, k, .002), "Beam bars 2000 mm²"); }
        Solve(m, file); Ok(m.DesignConcrete.StartDesign(), "Concrete frame design");
        string before = Setup.Hash(file); Ok(m.Results.Setup.DeselectAllCasesAndCombosForOutput(), "Output"); Ok(m.Results.Setup.SetCaseSelectedForOutput("Dead"), "Output");
        var r = Read(); string Label(string id) { string a = "", s = ""; Ok(m.FrameObj.GetLabelFromName(id, ref a, ref s), "Label"); return $"{a} {s}"; }

        var beams = r.Beams.Value; Expect(beams.Length == 10 && beams.All(b => b.Name != Label(other)), $"beams that meet a column: {beams.Length} of 11");
        var alongX = beams.Where(b => b.Depth is > 499 and < 501 && Math.Abs(b.Width - 300) < 1 && Math.Abs(b.Clear - 5600) < 1).ToArray(); var alongY = beams.Where(b => Math.Abs(b.Width - 300) < 1 && Math.Abs(b.Clear - 5400) < 1).ToArray();
        Expect(alongX.Length == 4 && alongY.Length == 4, $"clear spans 5600 and 5400 mm between 400 x 600 columns: {string.Join(", ", beams.Select(b => $"{b.Clear:0}").Distinct())}");
        // 6.1.4 by hand: beam along X, column 600 across and 400 along: 600 + 2 min(600, 300) = 1200; along Y: 400 + 2 min(400, 450) = 1200; round 500: 500 + 2 min(500, 375) = 1250.
        Expect(alongX.Concat(alongY).All(b => Math.Abs(b.Widest - 1200) < 1), "width allowed by the 400 x 600 columns: 1200 mm"); var w = beams.Single(b => b.Name == Label(wide)); Expect(Math.Abs(w.Widest - 1250) < 1 && Math.Abs(w.Clear - 4750) < 1 && !w.Whole, $"on the round column: {w}");
        // EN 1998-1 (5.6) by hand: along X min(600 + 500, 1200) = 1100, along Y min(400 + 500, 800) = 800, round min(500 + 500, 1000) = 1000.
        var europe = Duct.Read(m, Check.Read(m), Duct.Code.Eurocode); double Wide(string b) => europe.Beams.Value.Single(q => q.Name == b).Widest; Expect(alongX.All(b => Math.Abs(Wide(b.Name) - 1100) < 1) && alongY.All(b => Math.Abs(Wide(b.Name) - 800) < 1) && Math.Abs(Wide(w.Name) - 1000) < 1, "beam widths allowed by EN 1998-1: 1100, 800 and 1000 mm"); Expect(Why(europe.Joints).Contains("not Eurocode 2-2004"), "joints of an IS 456 design are not taken for Eurocode 2");
        Expect(double.IsNaN(beams.Single(b => b.Name == Label(skew)).Widest), "a wide beam on a column at 30 degrees is not judged");
        var round = r.Columns.Value.Single(c => c.Round); Expect(Math.Abs(round.AreaMm2 - Math.PI * 62500) < 10 && round.Fck is > 39.9 and < 40.1, $"round column: {round}");
        double own = Math.PI / 16 * Hc * 25, beamEnd = 0; { int n = 0; string[] o = [], e = [], lc = [], st = []; double[] sn = [], fx = [], fy = [], fz = [], mx = [], my = [], mz = []; foreach (string c in new[] { "Dead", "QA_LL", "EQX" }) { Ok(m.Results.Setup.DeselectAllCasesAndCombosForOutput(), "Output"); Ok(m.Results.Setup.SetCaseSelectedForOutput(c), "Output"); Ok(m.Results.JointReact(post.I, eItemTypeElm.ObjectElm, ref n, ref o, ref e, ref lc, ref st, ref sn, ref fx, ref fy, ref fz, ref mx, ref my, ref mz), "Reaction"); beamEnd += 1.2 * fz[0]; } }
        // The gravity combination would give more, but only combinations with an earthquake count.
        Compare("axial force of the round column, U2 (kN)", r.AxialKN.Value[round.Name], beamEnd, beamEnd); Expect(beamEnd > 1.2 * (own + 2000) && beamEnd < 1.5 * (own + 2000) + 600, $"U2 of the combinations with an earthquake: {beamEnd:0}");
        var p1 = r.Piers.Value.Single(p => p.Name == "P1 Story1"); Expect(Math.Abs(p1.Length - 4000) < 1 && Math.Abs(p1.Thickness - 200) < .5, $"straight pier of two pieces: {p1}"); Expect(double.IsNaN(r.Piers.Value.Single(p => p.Name == "P2 Story1").Length), "an L-shaped pier is not judged");
        Compare("pier shear (kN)", r.PierForces.Value["P1 Story1"].ShearKN, 1.5 * 400, 600); Expect(r.PierForces.Value["P1 Story1"].Tension, "tension in 0.9 dead + 1.5 earthquake is found"); Expect(!r.PierForces.Value["P2 Story1"].Tension, "a pier under its own weight has no tension"); Compare("greatest pier compression with an earthquake (kN)", r.PierForces.Value["P1 Story1"].CompressionKN, 1.5 * (4 * .2 * Hc * 25 + 900), 1470);
        var s1 = r.Couplings.Value.Single(); Expect(Math.Abs(s1.Clear - 1500) < 1 && Math.Abs(s1.Depth - 1000) < 1 && Math.Abs(s1.Thickness - 200) < .5 && Math.Abs(s1.Fck - 40) < .1, $"coupling beam: {s1}"); Compare("coupling beam shear (kN)", s1.ShearKN, 1.5 * (1.5 * .2 * 25 + 80), 131.25); // ETABS adds 1.5 dead + 1.5 earthquake when it designs
        Expect(r.Walls.Value.Length == 6 && r.Walls.Value.All(x => Math.Abs(x.Thickness - 200) < .5 && Math.Abs(x.StoreyMm - 1000 * Hc) < 1), $"walls: {r.Walls.Value.Length}");

        // Strength of the roof corner by strain compatibility (IS 456 38.1 and 39.1, no axial force, bars at 82.5 mm in the column and 60 mm in the beam), worked out apart from the plugin:
        // column 318 kNm about its weak and 553 about its strong axis, beam 339 kNm; so 0.94 along X and 1.63 along Y. The ETABS table shows 1.4 x beam / column.
        var joints = r.Joints.Value.Where(j => j.Name.StartsWith("C1 ")).ToDictionary(j => j.Name); var corner = joints["C1 Story2"]; Expect(corner.Roof && !joints["C1 Story1"].Roof && Math.Abs(corner.ColumnBeam / .94 - 1) < .02, $"column / beam strength at the roof corner: {corner.ColumnBeam:0.000}, by hand 0.94");
        foreach (System.Data.DataRow q in ModelTablesTab.Read(m, "Concrete Joint Design Summary - IS 456-2000").Rows.Cast<System.Data.DataRow>().Where(q => $"{q["DesignSect"]}" == "QA_C46" && $"{q["BCMinRatio"]}" != "")) // a post with one beam has one direction only
        {
            double T(string f) => AnalysisTables.Value(q, f); var j = r.Joints.Value.Single(x => x.Name == $"{q["Label"]} {q["Story"]}");
            Expect(Math.Abs(j.ColumnBeam * Math.Max(T("BCMajRatio"), T("BCMinRatio")) - 1.4) < .005 && Math.Abs(j.Shear - Math.Max(T("JSMajRatio"), T("JSMinRatio"))) < .001, $"{j.Name}: column / beam {j.ColumnBeam:0.000} and joint shear {j.Shear:0.000} agree with the ETABS table");
        }

        Dictionary<string, (string Model, string Result, string Note)>? first = null;
        foreach (var units in new[] { eUnits.kN_m_C, eUnits.N_mm_C, eUnits.kip_ft_F })
        {
            Ok(m.SetPresentUnits(units), "Units"); Ok(m.Results.Setup.DeselectAllCasesAndCombosForOutput(), "Output"); Ok(m.Results.Setup.SetCaseSelectedForOutput("Dead"), "Output");
            using var form = Shown(new DuctileChecklistForm(m)); Named<ComboBox>(form, "This model is").SelectedItem = "ULS"; Press(form, "Check model"); Expect(Status(form).StartsWith("ULS model:"), Status(form));
            var rows = GridOf(form, "grid").Rows.Cast<DataGridViewRow>().ToDictionary(q => $"{q.Cells["Item"].Value}", q => (Model: $"{q.Cells["In the model"].Value}", Result: $"{q.Cells["Result"].Value}", Note: $"{q.Cells["Note"].Value}")); first ??= rows;
            var differ = rows.Where(q => q.Value.Model != first[q.Key].Model || q.Value.Result != first[q.Key].Result).Select(q => $"{q.Key}: {first[q.Key].Model} / {q.Value.Model}").ToArray(); Expect(differ.Length == 0 && m.GetPresentUnits() == units, $"same rows with the model shown in {units} {string.Join("; ", differ)}");
            using var sls = Shown(new DuctileChecklistForm(m)); Named<ComboBox>(sls, "This model is").SelectedItem = "SLS"; Press(sls, "Check model"); Expect(Status(sls).Contains("Open the ULS model"), "SLS model: " + Status(sls));
        }
        Expect(first!["Beam width / width allowed by the column"].Result == Check.Fail && first["Beam width / width allowed by the column"].Note.Contains(Label(wide)), "1300 mm on a 500 mm round column fails, 1250 is allowed"); Expect(first["Column strength / beam strength at joints, from ETABS"].Result == Check.Fail, "weak columns fail: " + first["Column strength / beam strength at joints, from ETABS"]);
        bool dead = false, combo = true; Ok(m.Results.Setup.GetCaseSelectedForOutput("Dead", ref dead), "Output"); Ok(m.Results.Setup.GetComboSelectedForOutput("U2", ref combo), "Output"); Expect(dead && !combo && m.GetModelIsLocked() && Setup.Hash(file) == before, "output choice, results and model file unchanged");
    }
}
