using System.Windows.Forms;
using CSiNET8PluginExample1;
using ETABSv1;
using static WindLiveChecks;
using Check = CSiNET8PluginExample1.InputChecklist;
using Duct = CSiNET8PluginExample1.DuctileChecklist;
using Out = CSiNET8PluginExample1.OutputChecklist;
using Setup = CSiNET8PluginExample1.ProjectSetup;
using Tall = CSiNET8PluginExample1.TallComplianceChecklist;
using Us = CSiNET8PluginExample1.UsTallChecklist;

/// <summary>
/// ASCE/SEI 7-22 and ACI 318M-25 high-rise rules: each offline at and beyond its limit, and the window on a solved scratch model (part of --compliance-live).
/// Limits and hand sums are typed here from the two standards, not read from the plugin.
/// </summary>
internal static partial class AssignmentLiveChecks
{
    /// <summary>Called by --apply-ui-offline.</summary>
    internal static void AmericanOffline(Action<bool, string> must)
    {
        static Check.Fact<T> Fact<T>(T value) => new(value);
        static Check.Fact<T> None<T>() => new("Not read here.", false);
        static bool Close(double a, double b) => Math.Abs(a - b) <= 1e-3 * Math.Max(Math.Abs(b), 1e-9);
        double inf = double.PositiveInfinity;

        // ---------- the equations ----------
        // Table 12.2-1, typed again from the page: R, Ω0, Cd and heights in ft for categories B to F.
        (string Name, double[] Factors, double[] Feet)[] table =
        [
            ("Bearing wall: special walls", [5, 2.5, 5], [inf, inf, 160, 160, 100]), ("Bearing wall: ductile coupled walls", [8, 2.5, 8], [inf, inf, 160, 160, 100]), ("Bearing wall: ordinary walls", [4, 2.5, 4], [inf, inf, 0, 0, 0]),
            ("Building frame: special walls", [6, 2.5, 5], [inf, inf, 160, 160, 100]), ("Building frame: ductile coupled walls", [8, 2.5, 8], [inf, inf, 160, 160, 100]), ("Building frame: ordinary walls", [5, 2.5, 4.5], [inf, inf, 0, 0, 0]),
            ("Special moment frame", [8, 3, 5.5], [inf, inf, inf, inf, inf]), ("Intermediate moment frame", [5, 3, 4.5], [inf, inf, 0, 0, 0]), ("Ordinary moment frame", [3, 3, 2.5], [inf, 0, 0, 0, 0]),
            ("Dual, special frames: special walls", [7, 2.5, 5.5], [inf, inf, inf, inf, inf]), ("Dual, special frames: ductile coupled walls", [8, 2.5, 8], [inf, inf, inf, inf, inf]), ("Dual, special frames: ordinary walls", [6, 2.5, 5], [inf, inf, 0, 0, 0]),
            ("Dual, intermediate frames: special walls", [6.5, 2.5, 5], [inf, inf, 160, 100, 100])
        ];
        must(Us.Systems.Length == table.Length && table.All(t => Us.Systems.Single(s => s.Name == t.Name) is var s && new[] { s.R, s.Omega, s.Cd }.SequenceEqual(t.Factors) && s.Feet.SequenceEqual(t.Feet)), "ASCE Table 12.2-1: 13 concrete systems");
        foreach (var (risk, sds, sd1, s1, want) in new[] { ("I or II", .166, .066, 0, 'A'), ("I or II", .167, .05, 0, 'B'), ("I or II", .1, .067, 0, 'B'), ("IV", .167, .05, 0, 'C'), ("III", .33, .05, 0, 'C'), ("IV", .33, .05, 0, 'D'), ("I or II", .1, .133, 0, 'C'), ("IV", .1, .133, 0, 'D'), ("I or II", .5, .05, 0, 'D'), ("I or II", .1, .2, .74, 'D'), ("III", 1, .6, .75, 'E'), ("IV", 1, .6, .75, 'F') })
            must(Us.Category(risk, sds, sd1, s1) == want, $"ASCE 11.6: risk {risk}, SDS {sds}, SD1 {sd1}, S1 {s1} is {want}");
        must(Us.Importance("I or II") == 1 && Us.Importance("III") == 1.25 && Us.Importance("IV") == 1.5 && Us.DriftLimit("I or II") == .02 && Us.DriftLimit("III") == .015 && Us.DriftLimit("IV") == .01, "ASCE Tables 1.5-2 and 12.12-1");
        must(Close(Us.LongestPeriod(false, 45, .6), 1.18702) && Close(Us.LongestPeriod(true, 45, .3), 2.00634) && Close(Us.LongestPeriod(false, 45, .25), .84787 * 1.45) && Close(Us.LongestPeriod(false, 45, .12), .84787 * 1.66) && Close(Us.LongestPeriod(false, 45, .05), .84787 * 1.7), "ASCE 12.8.2: Cu Ta by hand");
        Us.Project P(string risk, double sds, double sd1, double s1, double tl) => new("", risk, sds, sd1, s1, tl, 45, 1.3, 500);
        must(Close(Us.Coefficient(P("I or II", 1, .6, .5, 8), 6, .3).Cs, 1 / 6d) && Close(Us.Coefficient(P("I or II", 1, .6, .5, 8), 6, 1.18702).Cs, .0842447) && Close(Us.Coefficient(P("IV", 1, .6, .5, 8), 6, 1.18702).Cs, .0842447 * 1.5), "ASCE 12.8.1.1: plateau, velocity part and importance");
        must(Close(Us.Coefficient(P("I or II", .2, .6, .2, 4), 8, 5).Cs, .012) && Close(Us.Coefficient(P("I or II", 1, .6, .5, 4), 8, 5).Cs, .044) && Close(Us.Coefficient(P("I or II", 1, .6, .7, 4), 8, 5).Cs, .044) && Close(Us.Coefficient(P("I or II", .5, .6, .7, 4), 8, 5).Cs, .04375) && Close(Us.Coefficient(P("I or II", .1, .02, .02, 4), 8, 5).Cs, .01), "ASCE 12.8.1.1: beyond TL and the least values");
        must(Close(Us.GreatestTheta(5.5, 1), .1) && Close(Us.GreatestTheta(4, 1), .125) && Close(Us.GreatestTheta(5, .5), .2) && Close(Us.GreatestTheta(2.5, .5), .25), "ASCE 12.8.7: θmax between 0.10 and 0.25");
        must(Close(Us.WallDemand(45, 4000), 2.24024) && Close(Us.WallDemand(45, 25000), 2.80030) && Close(Us.WallDemand(2, 500), 2), "ACI 18.10.3.3: Ωv ωv / φ by hand");
        must(Duct.WidestBeam(400, 600, .7) == 1200 && Close(Duct.WidestBeam(600, 400, .7), 1160), "ACI 18.6.2.1: beam width on a 400 x 600 column");

        // ---------- a compliant 45 m building of category D ----------
        double[] frame = [1, 1, 1, .1, .7, .7, 1, 1], beam = [1, 1, 1, .1, .35, .35, 1, 1], wall = [.35, .35, 1, 1, 1, 1, 1, 1, 1, 1], slab = [1, 1, 1, .25, .25, .25, 1, 1, 1, 1];
        Check.Member[] parts = [new("C1", Check.Role.Column, "S1", "COL", true, 40, frame), new("B1", Check.Role.Beam, "S1", "BM", true, 30, beam), new("W1", Check.Role.Wall, "S1", "WL", true, 40, wall), new("F1", Check.Role.Slab, "S1", "SL", true, 30, slab)];
        var input = new Check.Facts(Fact((0d, new Check.Storey[] { new("S5", 3, 45) })), Fact(parts), None<Check.Seismic[]>(), Fact<string[]>([]), Fact<Check.Spectrum[]>([]), Fact<(string, double)[]>([]), Fact<string[]>([]), Fact<(string, double)[]>([]),
            Fact(("None", Array.Empty<Check.DeltaLoad>())), Fact<string[]>([]), Fact(1d), Fact<(string, bool)[]>([]), Fact<(double, (string, string)[])>((1, [])), Fact<Check.Bars[]>([new("COL", Check.Role.Column, true, 420, 420, [40])]), Fact<(string, double)[]>([]), Fact<(string, double?)[]>([]),
            None<Check.Combination[]>(), Fact(new Dictionary<string, string[]>()), None<(string, double, bool?)>(), Fact<string[]>([]));
        Check.Fact<Out.Drift[]> Drift(params double[] d) => Fact(d.Select((v, i) => new Out.Drift($"S{d.Length - i}", v)).ToArray()); Check.Fact<Out.Stiffness[]> Stiff(params double[] k) => Fact(k.Select((v, i) => new Out.Stiffness($"S{k.Length - i}", [v])).ToArray());
        const double weight = 100000, v = 8424.47, g6 = 9.80665 / 6; // V = 0.6 / (1.18702 x 6) x 100 000 kN
        var output = new Out.Facts(None<Out.Deflection>(), Fact(Modes((2.4, .95, 0, 0), (2, 0, .95, 0), (1.8, 0, 0, .9))), None<Out.Terrace>(), None<Out.Terrace>(), None<Out.Terrace>(), None<Out.Terrace>(), Fact(new Out.Shear(v, v, g6)), Fact(new Out.Shear(v, v, g6)), Stiff(100, 100, 100, 100, 100), Stiff(100, 100, 100, 100, 100),
            Drift(.001, .002, .002, .002, .001), Drift(.001, .002, .002, .002, .001), Fact<string[]>(["S5", "S4", "S3", "S2", "S1"]), None<Out.Loading>(), None<Out.Floor[]>(), None<Out.Floor[]>(), Drift(.002, .002, .002, .002, .002), Drift(.002, .002, .002, .002, .002), Fact(weight));
        Check.Fact<Tall.Cut[]> Cuts(double theta) => Fact(Enumerable.Range(1, 5).Select(i => new Tall.Cut($"S{i}", i == 3 ? 1000 * theta / .002 : 100, 1000, 1000)).ToArray()); var cuts = Cuts(.05);
        var good = new Duct.Facts(Fact<Duct.Beam[]>([new("B1", 300, 600, 5000, 1000, true), new("B2", 250, 500, 2000, 1000, true)]), Fact<Duct.Column[]>([new("C1", 500, 1250, 625000, 40, false), new("C2 S5", 600, 600, 282743, 30, true)]), Fact<Duct.Wall[]>([new("W1", 300, 4800, 40)]),
            Fact<Duct.Pier[]>([new("P1", 4000, 200, 40)]), Fact(new Dictionary<string, double> { ["C1"] = 7500, ["C2 S5"] = 800 }), Fact(new Dictionary<string, Duct.Force> { ["P1"] = new(1490, false) }), Fact<Duct.Coupling[]>([new("S1", 2000, 1000, 200, 25, 622)]), Fact<Duct.Joint[]>([new("C1", .8, 1.2), new("C2 S5", .8, .5, true)]));
        Us.Twist Twist(double r, bool both = true) => new([("S1 D1", 1.05), ("S2 D1", r)], both);
        Us.Pattern Auto(string name, string way) => new(name, 6, 1, 2.5, 5, 1, .6, .5, 8, 1.187, way);
        var facts = new Us.Facts(Fact(Twist(1.2)), Fact(Twist(1.1)), Fact<Us.Pattern[]>([Auto("EQX", "X"), Auto("EQY", "Y")]), 1);
        var walls = new Us.Project("Building frame: special walls", "I or II", 1, .6, .5, 8, 45, 1.3, 500); var frames = walls with { System = "Special moment frame" }; var dual = walls with { System = "Dual, special frames: special walls" };
        var service = input with { Members = Fact(parts.Select(m => m with { Factors = m.Factors!.Select(k => k is .7 or .35 or .25 ? 1.4 * k : k).ToArray() }).ToArray()) };

        void Is(string want, string item, string why, Us.Project? p = null, Check.Facts? i = null, Out.Facts? o = null, Duct.Facts? d = null, Check.Fact<Tall.Cut[]>? c = null, Us.Facts? f = null, bool uls = true, string says = "")
        {
            var row = Us.Compare(p ?? walls, i ?? input, o ?? output, d ?? good, c ?? cuts, f ?? facts, uls).Single(r => r.Item == item);
            must(row.Result == want && $"{row.Model} {row.Note}".Contains(says) && (want is not (Check.NotChecked or Check.NotNeeded) || row.Note != ""), $"US, {why}: {item} = {row.Result} | {row.Model} | {row.Note}");
        }
        const string height = "Height for the structural system", share = "Dual system: share of the moment frames", values = "Earthquake values in the model", period = "Period in the earthquake patterns", twistX = "Torsional irregularity ratio, X", rho = "Redundancy factor ρ", soft = "Soft storey, X", factors = "Stiffness factors, ULS model",
            still = "Static base shear / V, X", spectrum = "Spectrum base shear / V, X", mass = "Mass in all modes, X", drift = "Design storey drift, X", theta = "Stability coefficient θ, X", wind = "Storey drift in wind, X", grade = "Concrete strength f'c", steel = "Steel strength in beams and columns",
            span = "Beam clear span / depth", width = "Beam width / least width", wide = "Beam width / width allowed by the column", least = "Least column size", aspect = "Column width / depth", strong = "Column strength / beam strength at joints, from ETABS", axial = "Column axial load / (Ag f'c), earthquake combinations",
            joint = "Joint shear / strength, from ETABS", shear = "Wall shear / greatest strength", link = "Coupling beam shear / greatest strength", diagonal = "Coupling beams that need diagonal bars", thick = "Wall thickness / least at a boundary element";
        string[] open = ["Combinations, vertical earthquake, weak storeys, diaphragms, bars, links, boundary elements and foundations"], byEtabs = [share, strong];
        var first = Us.Compare(walls, input, output, good, cuts, facts, true).Where(r => r.Result is Check.Fail or Check.NotChecked && !open.Contains(r.Item) && !r.Note.Contains("SLS model")).ToArray(); must(first.Length == 0, "US: a compliant wall building, strength model, has nothing open. " + string.Join("; ", first.Select(r => $"{r.Item}: {r.Result} {r.Model} {r.Note}")));
        first = Us.Compare(dual, input, output with { ShearX = Fact(new Out.Shear(v, v, 1.4)), ShearY = Fact(new Out.Shear(v, v, 1.4)) }, good, cuts, facts with { Patterns = Fact(facts.Patterns.Value.Select(x => x with { R = 7, Cd = 5.5 }).ToArray()) }, true).Where(r => r.Result is Check.Fail or Check.NotChecked && !open.Contains(r.Item) && !byEtabs.Contains(r.Item) && !r.Note.Contains("SLS model")).ToArray(); must(first.Length == 0, "US: a compliant dual building leaves only the frame share and column strength open. " + string.Join("; ", first.Select(r => $"{r.Item}: {r.Result} {r.Model} {r.Note}")));
        first = Us.Compare(walls, service, output, good, cuts, facts, false).Where(r => r.Result is Check.Fail or Check.NotChecked && !open.Contains(r.Item) && !r.Note.Contains("ULS model")).ToArray(); must(first.Length == 0, "US: a compliant service model has nothing open. " + string.Join("; ", first.Select(r => $"{r.Item}: {r.Result} {r.Model} {r.Note}")));

        // ---------- ASCE 7-22, at and beyond ----------
        Is(Check.Pass, height, "48.7 m of 160 ft", walls with { HeightM = 48.7 }); Is(Check.NotChecked, height, "49 m may go to 240 ft", walls with { HeightM = 49 }, says: "60 %"); Is(Check.NotChecked, height, "73.1 m of 240 ft", walls with { HeightM = 73.1 }); Is(Check.Fail, height, "73.3 m", walls with { HeightM = 73.3 });
        Is(Check.Fail, height, "49 m with a torsional ratio of 1.41", walls with { HeightM = 49 }, f: facts with { TwistY = Fact(Twist(1.41)) }, says: "1.4"); Is(Check.Pass, height, "300 m in category C", walls with { HeightM = 300, Sds = .4, Sd1 = .15 }, says: "no limit"); Is(Check.Pass, height, "300 m dual", dual with { HeightM = 300 });
        Is(Check.Fail, height, "ordinary walls in D", walls with { System = "Building frame: ordinary walls" }, says: "not permitted"); Is(Check.Fail, height, "49 m in F", walls with { HeightM = 49, Risk = "IV", S1 = .75 }); Is(Check.NotChecked, height, "48 m in F, to 160 ft", walls with { HeightM = 48, Risk = "IV", S1 = .75 }); Is(Check.Fail, height, "31 m in E, dual with intermediate frames", walls with { System = "Dual, intermediate frames: special walls", HeightM = 31, S1 = .75 }); Is(Check.NotChecked, height, "no system", walls with { System = "" }, says: "Choose the structural system"); Is(Check.NotChecked, height, "no height", walls with { HeightM = double.NaN }, says: "hn");
        Is(Check.NotNeeded, share, "not a dual system"); Is(Check.NotChecked, share, "dual", dual, says: "25 %"); Is(Check.NotChecked, "Seismic design category", "category A", walls with { Sds = .1, Sd1 = .05, S1 = .04 }); Is(Check.NotChecked, "Seismic design category", "no S1", walls with { S1 = double.NaN }, says: "S1");
        Us.Facts Pat(Func<Us.Pattern, Us.Pattern> e) => facts with { Patterns = Fact(facts.Patterns.Value.Select((x, i) => i == 1 ? e(x) : x).ToArray()) };
        Is(Check.Fail, values, "R 5 in EQY", f: Pat(x => x with { R = 5 }), says: "EQY: R 5, entered 6"); Is(Check.Fail, values, "SDS 0.9", f: Pat(x => x with { Sds = .9 })); Is(Check.Fail, values, "Ie 1 for risk III", walls with { Risk = "III" }, says: "Ie"); Is(Check.Fail, values, "a value that is not readable", f: Pat(x => x with { Cd = double.NaN })); Is(Check.NotChecked, values, "no automatic pattern", f: facts with { Patterns = Fact<Us.Pattern[]>([]) });
        Is(Check.Pass, period, "1.187 s"); Is(Check.Fail, period, "1.20 s", f: Pat(x => x with { PeriodUsed = 1.2 }), says: "EQY"); Is(Check.NotChecked, period, "period not read", f: Pat(x => x with { PeriodUsed = double.NaN }), says: "EQY");
        Is(Check.Pass, twistX, "1.20"); Is(Check.NotChecked, twistX, "1.21", f: facts with { TwistX = Fact(Twist(1.21)) }, says: "12.8.4.3"); Is(Check.NotChecked, twistX, "1.5 has Ax 1.56", f: facts with { TwistX = Fact(Twist(1.5)) }, says: "1.56"); Is(Check.NotChecked, twistX, "1.61", f: facts with { TwistX = Fact(Twist(1.61)) }, says: "12.9.1.5"); Is(Check.NotChecked, twistX, "1.0 without eccentricity", f: facts with { TwistX = Fact(Twist(1, false)) }, says: "eccentricity"); Is(Check.NotChecked, twistX, "a ratio not read", f: facts with { TwistX = Fact(Twist(double.NaN)) });
        Is(Check.Pass, rho, "1.3 in D"); Is(Check.NotChecked, rho, "1.0 in D", walls with { Rho = 1 }, says: "12.3.4.2"); Is(Check.Fail, rho, "1.0 in D with 1.41 both ways", walls with { Rho = 1 }, f: facts with { TwistX = Fact(Twist(1.41)), TwistY = Fact(Twist(1.41)) }); Is(Check.NotChecked, rho, "1.0 in D with 1.41 one way", walls with { Rho = 1 }, f: facts with { TwistX = Fact(Twist(1.41)) }); Is(Check.Pass, rho, "1.0 in C", walls with { Rho = 1, Sds = .4, Sd1 = .15 }); Is(Check.Fail, rho, "1.1", walls with { Rho = 1.1 });
        var steep = Drift(.001, .002, .002, .002, .003); Out.Facts Soft(params double[] k) => output with { StiffX = Stiff(k), DriftX = steep }; var e = walls with { S1 = .75 };
        Is(Check.Pass, soft, "70 %", o: Soft(100, 100, 100, 100, 80), says: "static"); Is(Check.Pass, soft, "69 % is allowed in D", o: Soft(100, 100, 100, 100, 69), says: "Type 1b"); Is(Check.Pass, soft, "61 % of one and 71 % of three is type 1a", e, o: Soft(100, 100, 74, 116, 71), says: "Type 1a:"); Is(Check.Fail, soft, "59 % in E", e, o: Soft(100, 100, 100, 100, 59), says: "S1"); Is(Check.Fail, soft, "69 % of three in E", e, o: Soft(100, 100, 100, 100, 69)); Is(Check.Pass, soft, "79 % of three in E", e, o: Soft(100, 100, 100, 100, 79), says: "Type 1a");
        Is(Check.Pass, soft, "59 % in E with drifts within 130 %", e, o: Soft(100, 100, 100, 100, 59) with { DriftX = Drift(.001, .002, .002, .002, .0026) }, says: "12.3.2.2"); Is(Check.Fail, soft, "drift 131 %", e, o: Soft(100, 100, 100, 100, 59) with { DriftX = Drift(.001, .002, .002, .002, .00262) }); Is(Check.NotChecked, soft, "a storey without stiffness", o: Soft(100, 100, 0, 100, 100));
        Check.Facts Stiffer(int k, double[] x) => input with { Members = Fact(parts.Select((m, j) => j == k ? m with { Factors = x } : m).ToArray()) };
        Is(Check.Fail, factors, "columns at 1.0", i: Stiffer(0, [1, 1, 1, 1, 1, 1, 1, 1]), says: "C1"); Is(Check.Fail, factors, "beams at 0.5 with columns at 0.7", i: Stiffer(1, [1, 1, 1, .1, .5, .5, 1, 1]), says: "B1"); Is(Check.NotChecked, factors, "walls uncracked", i: Stiffer(2, [.7, .7, 1, 1, 1, 1, 1, 1, 1, 1]), says: "uncracked"); Is(Check.NotChecked, factors, "softer slabs", i: Stiffer(3, [1, 1, 1, .1, .1, .1, 1, 1, 1, 1]), says: "Softer"); Is(Check.NotChecked, factors, "factors not read", i: input with { Members = Fact(parts.Select(m => m with { Factors = null }).ToArray()) }, says: "Not read");
        Is(Check.Pass, factors, "0.5 for all", i: input with { Members = Fact(parts.Select(m => m with { Factors = [.5, .5, .5, .5, .5, .5, 1, 1, 1, 1] }).ToArray()) }, says: "6.6.3.1.2"); Is(Check.Fail, "Stiffness factors, SLS model", "whole columns in the service model", i: Stiffer(0, [1, 1, 1, 1, 1, 1, 1, 1]), uls: false);
        Out.Facts Base(double fixedKN, double spec, double sf = g6) => output with { ShearX = Fact(new Out.Shear(fixedKN, spec, sf)) }; // least: 0.044 x 100 000 = 4400 kN
        Is(Check.Pass, still, "99.1 % of V", o: Base(8350, v)); Is(Check.NotChecked, still, "8300 kN", o: Base(8300, v), says: "Method 1"); Is(Check.Fail, still, "4300 kN, below the least", o: Base(4300, v)); Is(Check.NotChecked, still, "no weight", o: output with { WeightKN = None<double>() });
        Is(Check.Pass, spectrum, "99.6 % of V", o: Base(v, 8391)); Is(Check.NotChecked, spectrum, "7000 kN", o: Base(v, 7000), says: "1.203"); Is(Check.Fail, spectrum, "4300 kN", o: Base(v, 4300), says: "1.959"); Is(Check.NotChecked, spectrum, "no TL", walls with { Tl = double.NaN }, says: "TL");
        Is(Check.Pass, mass, "90 %", o: output with { Modes = Fact(Modes((2.4, .9, 0, 0), (2, 0, .9, 0))) }); Is(Check.Fail, mass, "89.9 %", o: output with { Modes = Fact(Modes((2.4, .899, 0, 0), (2, 0, .9, 0))) });
        Out.Facts Sway(double d, double sf = g6) => Base(v, v, sf) with { DriftX = Drift(.001, d, .001, .001, .001) };
        Is(Check.Pass, drift, "0.004 x 5 = 0.020", o: Sway(.004), says: "S4"); Is(Check.Fail, drift, "0.0205", o: Sway(.0041)); Is(Check.Fail, drift, "0.0128 with Ie 1.25 is 0.0160 over 0.015", walls with { Risk = "III" }, o: Sway(.004, 1.25 * g6)); Is(Check.Fail, drift, "risk IV, 0.0107", walls with { Risk = "IV" }, o: Sway(.0032, 1.5 * g6));
        Is(Check.NotChecked, drift, "0.030 in a case scaled up by 1.5", o: Sway(.006, 1.5 * g6), says: "1.5"); Is(Check.Fail, drift, "0.0305 in a case scaled up by 1.5", o: Sway(.0061, 1.5 * g6));
        double g8 = 9.80665 / 8; Is(Check.Pass, drift, "frames in D: 0.0154 / 1.3", frames, o: Sway(.0027, g8), says: "12.12.1.1"); Is(Check.Fail, drift, "frames in D: 0.0160", frames, o: Sway(.0029, g8)); Is(Check.Pass, drift, "frames in C: no ρ", frames with { Sds = .4, Sd1 = .15 }, o: Sway(.0029, g8)); // S1 0.7: floor 0.5 x 0.7 / 6 x 100 000 = 5833 kN
        Is(Check.Fail, drift, "S1 0.7: shear of 5000 kN raises the drift by 1.167", walls with { S1 = .7 }, o: Base(v, 5000) with { DriftX = Drift(.001, .0036, .001, .001, .001) }, says: "1.167"); Is(Check.Pass, drift, "S1 0.7: shear above the floor", walls with { S1 = .7 }, o: Sway(.0036));
        var delta = input with { PDelta = Fact(("Iterative Based on Loads", Array.Empty<Check.DeltaLoad>())) }; var stiffCd = walls with { System = "Bearing wall: ordinary walls", Sds = .4, Sd1 = .15 }; // Cd 4: θmax 0.125, and 0.25 with β 0.5
        Is(Check.Pass, theta, "0.10", c: Cuts(.1), says: "S3"); Is(Check.NotChecked, theta, "0.11 without P-Delta, Cd 4", stiffCd, c: Cuts(.11), says: "1.124"); Is(Check.Pass, theta, "0.11 with P-Delta, Cd 4", stiffCd, i: delta, c: Cuts(.11)); Is(Check.Pass, theta, "0.142 / 1.142 = 0.124 with P-Delta, Cd 4", stiffCd, i: delta, c: Cuts(.142)); Is(Check.NotChecked, theta, "0.145 with P-Delta, Cd 4", stiffCd, i: delta, c: Cuts(.145), says: "β"); Is(Check.Fail, theta, "0.26, Cd 4", stiffCd, c: Cuts(.26), says: "redesign"); Is(Check.Fail, theta, "0.34 / 1.34 = 0.254 with P-Delta", stiffCd, i: delta, c: Cuts(.34)); Is(Check.NotChecked, theta, "a storey without shear", c: Fact<Tall.Cut[]>([new("S1", 10, 0, 0), new("S2", 10, 100, 100)]), says: "S1");
        Is(Check.Pass, wind, "1 / 500", uls: false); Is(Check.Fail, wind, "1 / 498", o: output with { WindDriftX = Drift(.00201, .001) }, uls: false, says: "S2"); Is(Check.NotChecked, wind, "no agreed limit", walls with { WindLimit = double.NaN }, uls: false);

        // ---------- ACI 318M-25, at and beyond ----------
        Check.Facts Graded(double g, bool? known = true) => input with { Members = Fact(parts.Select((m, k) => k == 1 ? m with { GradeMPa = g, Concrete = known } : m).ToArray()) }; Check.Facts Barred(double a, double b) => input with { Bars = Fact<Check.Bars[]>([new("COL", Check.Role.Column, true, a, b, [40])]) };
        Is(Check.Pass, grade, "21 MPa", i: Graded(21)); Is(Check.Fail, grade, "20 MPa with special walls", i: Graded(20), says: "B1"); Is(Check.Pass, grade, "20 MPa with ordinary walls", stiffCd, i: Graded(20)); Is(Check.Fail, grade, "16 MPa", stiffCd, i: Graded(16)); Is(Check.NotChecked, grade, "not readable", i: Graded(double.NaN, null));
        Is(Check.Pass, steel, "550 in a special frame", dual, i: Barred(550, 550)); Is(Check.Fail, steel, "690 main bars in a special frame", dual, i: Barred(690, 420)); Is(Check.Pass, steel, "690 main bars in a wall building", i: Barred(690, 420)); Is(Check.Fail, steel, "550 stirrups in a wall building", i: Barred(420, 550));
        Duct.Facts B(Func<Duct.Beam, Duct.Beam> x) => good with { Beams = Fact(good.Beams.Value.Select((b, k) => k == 0 ? x(b) : b).ToArray()) }; Duct.Facts C(Func<Duct.Column, Duct.Column> x) => good with { Columns = Fact(good.Columns.Value.Select((b, k) => k == 0 ? x(b) : b).ToArray()) };
        foreach (string item in new[] { span, width, wide, least, aspect, strong, axial, joint }) Is(Check.NotNeeded, item, "a building without special frames");
        Is(Check.Pass, span, "4 h", dual); Is(Check.NotChecked, span, "3.5 h", dual, d: B(b => b with { Clear = 2100 }), says: "4 d"); Is(Check.Fail, span, "3.1 h", dual, d: B(b => b with { Clear = 1860 }), says: "B1"); Is(Check.NotChecked, span, "3.1 h in pieces", dual, d: B(b => b with { Clear = 1860, Whole = false }));
        Is(Check.Pass, width, "250 mm", dual); Is(Check.Fail, width, "249 mm", dual, d: B(b => b with { Width = 249 })); Is(Check.Fail, width, "290 mm on a depth of 1000", dual, d: B(b => b with { Width = 290, Depth = 1000 })); Is(Check.Pass, wide, "1000 of 1000 mm", dual, d: B(b => b with { Width = 1000 })); Is(Check.Fail, wide, "1010 of 1000 mm", dual, d: B(b => b with { Width = 1010 }));
        Is(Check.Pass, least, "300 mm", dual, d: C(c => c with { Least = 300 })); Is(Check.Fail, least, "299 mm", dual, d: C(c => c with { Least = 299 })); Is(Check.Pass, aspect, "0.4", dual); Is(Check.Fail, aspect, "0.396", dual, d: C(c => c with { Least = 495 }));
        Is(Check.NotChecked, strong, "1.2 in ETABS is no proof", dual, says: "1 roof joints left out"); Is(Check.Fail, strong, "1.19", dual, d: good with { Joints = Fact<Duct.Joint[]>([new("C1", .8, 1.19)]) }); Is(Check.Fail, strong, "a roof column with 0.1 Ag f'c", dual, d: good with { AxialKN = Fact(new Dictionary<string, double> { ["C1"] = 7500, ["C2 S5"] = 849 }) }, says: "C2 S5");
        Is(Check.Pass, axial, "7500 kN on 500 x 1250, 40 MPa", dual); Is(Check.NotChecked, axial, "7510 kN", dual, d: good with { AxialKN = Fact(new Dictionary<string, double> { ["C1"] = 7510, ["C2 S5"] = 1 }) }, says: "expression (c)"); Is(Check.NotChecked, axial, "80 MPa", dual, d: C(c => c with { Fck = 80 }), says: "70 MPa");
        Is(Check.Pass, joint, "0.8", dual); Is(Check.Fail, joint, "1.01", dual, d: good with { Joints = Fact<Duct.Joint[]>([new("C1", 1.01, 1.5)]) });
        // 4000 x 200, 40 MPa: 1490.6 kN with the whole increase, 3779.6 kN without any; ordinary walls 2504.5 kN.
        Duct.Facts Pier(double kn) => good with { PierForces = Fact(new Dictionary<string, Duct.Force> { ["P1"] = new(kn, false) }) };
        Is(Check.Pass, shear, "1490 kN"); Is(Check.NotChecked, shear, "1492 kN", d: Pier(1492), says: "earthquake part"); Is(Check.NotChecked, shear, "3779 kN", d: Pier(3779)); Is(Check.Fail, shear, "3781 kN", d: Pier(3781)); Is(Check.Pass, shear, "ordinary walls, 2504 kN", stiffCd, d: Pier(2504)); Is(Check.Fail, shear, "ordinary walls, 2506 kN", stiffCd, d: Pier(2506)); Is(Check.NotChecked, shear, "an L-shaped pier", d: good with { Piers = Fact<Duct.Pier[]>([new("P1", double.NaN, double.NaN, 40)]) }, says: "P1");
        // 1000 x 200, 25 MPa: 622.5 kN with φ 0.75, 705.5 kN with 0.85, diagonal bars from 330 kN below two depths.
        Duct.Facts Link(double kn, double clear = 2000) => good with { Couplings = Fact<Duct.Coupling[]>([new("S1", clear, 1000, 200, 25, kn)]) };
        Is(Check.Pass, link, "622 kN"); Is(Check.NotChecked, link, "623 kN", d: Link(623), says: "diagonal"); Is(Check.NotChecked, link, "705 kN", d: Link(705)); Is(Check.Fail, link, "706 kN", d: Link(706)); Is(Check.NotChecked, link, "ordinary walls", stiffCd, says: "22.5.1.2"); Is(Check.Pass, diagonal, "two depths long"); Is(Check.NotChecked, diagonal, "1990 mm, 330 kN", d: Link(330, 1990), says: "S1"); Is(Check.Pass, diagonal, "1990 mm, 329 kN", d: Link(329, 1990)); Is(Check.NotNeeded, diagonal, "ordinary walls", stiffCd, d: Link(600, 1000));
        Is(Check.Pass, thick, "300 mm in 4.8 m"); Is(Check.NotChecked, thick, "299 mm", d: good with { Walls = Fact<Duct.Wall[]>([new("W1", 299, 3000, 40)]) }, says: "special boundary element"); Is(Check.NotChecked, thick, "300 mm in 5 m", d: good with { Walls = Fact<Duct.Wall[]>([new("W1", 300, 5000, 40)]) });

        // Nothing entered or nothing read: nothing passes.
        var blank = new Us.Project("", "", double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN); foreach (bool uls in new[] { true, false }) must(Us.Compare(blank, input, output, good, cuts, facts, uls).Where(r => r.Result != Check.NotChecked).All(r => r.Item.StartsWith("Stiffness factors") || r.Item.StartsWith("Torsional") || r.Item.StartsWith("Mass")), "US: with nothing entered only the rows that need no project value are judged");
        var noOutput = new Out.Facts(None<Out.Deflection>(), None<SeismicReviewEngine.Mode[]>(), None<Out.Terrace>(), None<Out.Terrace>(), None<Out.Terrace>(), None<Out.Terrace>(), None<Out.Shear>(), None<Out.Shear>(), None<Out.Stiffness[]>(), None<Out.Stiffness[]>(), None<Out.Drift[]>(), None<Out.Drift[]>(), None<string[]>(), None<Out.Loading>(), None<Out.Floor[]>(), None<Out.Floor[]>(), None<Out.Drift[]>(), None<Out.Drift[]>(), None<double>());
        var noMembers = new Duct.Facts(None<Duct.Beam[]>(), None<Duct.Column[]>(), None<Duct.Wall[]>(), None<Duct.Pier[]>(), None<Dictionary<string, double>>(), None<Dictionary<string, Duct.Force>>(), None<Duct.Coupling[]>(), None<Duct.Joint[]>());
        foreach (bool uls in new[] { true, false }) { var rows = Us.Compare(dual, input with { Members = None<Check.Member[]>(), Bars = None<Check.Bars[]>() }, noOutput, noMembers, None<Tall.Cut[]>(), new(None<Us.Twist>(), None<Us.Twist>(), None<Us.Pattern[]>(), 1), uls); must(rows.Where(r => r.Result != Check.NotChecked).All(r => r.Item is height or "Seismic design category" or rho) && rows.All(r => r.Result == Check.Pass || r.Note != ""), "US: nothing read, only entered values are judged. " + string.Join("; ", rows.Where(r => r.Result != Check.NotChecked).Select(r => r.Item))); }
        must(Us.Compare(dual, input, output, good, cuts, facts, true).All(r => !$"{r.Ref}{r.Item}{r.Expected}{r.Note}".Contains("IS 1")), "US: no Indian clause in an American row");

        using var form = new UsTallForm(null!); _ = form.Handle; foreach (var c in Tree(form)) _ = c.Handle; Press(form, "Check model"); must(Status(form).Contains("ULS or SLS") && !Named<Button>(form, "Export…").Enabled && Tree(form).All(c => c.Text != "Choose setup file…"), "US window: asks which model this is, and needs no Indian setup file");
    }

    /// <summary>Four columns on a square bay with rigid floors, one side with deep beams, wind and live loads. Returns the top joint of each column by storey and corner.</summary>
    private static Dictionary<(int Storey, int Corner), string> FiveStoreys(cSapModel m, double[] columnK, double[] beamK)
    {
        const int storeys = 5; double[] slabK = [1, 1, 1, .25, .25, .25, 1, 1, 1, 1];
        Start(m, storeys); Ok(m.PropMaterial.SetWeightAndMass("QA_C", 1, 25), "Unit weight"); Ok(m.PropMaterial.SetOConcrete_1("QA_C", 40000, false, 0, 1, 1, .002, .0035, -.1, 0, 0), "Concrete strength");
        Ok(m.PropFrame.SetRectangle("QA_C46", "QA_C", .4, .6), "Column 400 along X, 600 along Y"); Ok(m.PropFrame.SetRectangle("QA_DEEP", "QA_C", 1, .3), "Deep beam"); Ok(m.Diaphragm.SetDiaphragm(Dia, false), "Rigid diaphragm");
        foreach (var (p, type) in new[] { ("EQX", eLoadPatternType.Quake), ("EQY", eLoadPatternType.Quake), ("QA_LL", eLoadPatternType.Live), ("WX", eLoadPatternType.Wind), ("WY", eLoadPatternType.Wind) }) Ok(m.LoadPatterns.Add(p, type, 0, true), "Pattern " + p);
        (double X, double Y)[] at = [(0, 0), (L, 0), (L, L), (0, L)]; var ends = new Dictionary<(int Storey, int Corner), string>();
        for (int k = 1; k <= storeys; k++)
        {
            for (int i = 0; i < 4; i++)
            {
                var (x, y) = at[i]; var (x2, y2) = at[(i + 1) % 4]; string id = "", p = "", q = ""; Ok(m.FrameObj.AddByCoord(x, y, (k - 1) * Hc, x, y, k * Hc, ref id, x == 0 ? "QA_COL" : "QA_C46"), "Column"); Ok(m.FrameObj.GetPoints(id, ref p, ref q), "Joints"); Ok(m.FrameObj.SetModifiers(id, ref columnK), "Column factors"); if (k == 1) Fix(m, p); ends[(k, i)] = q;
                Load(m, q, "WX", fx: 5); Load(m, q, "WY", fy: 5); Ok(m.FrameObj.AddByCoord(x, y, k * Hc, x2, y2, k * Hc, ref id, i == 3 ? "QA_DEEP" : "QA_BM"), "Beam"); Ok(m.FrameObj.SetModifiers(id, ref beamK), "Beam factors");
            }
            double[] xs = [0, L, L, 0], ys = [0, 0, L, L], zs = [k * Hc, k * Hc, k * Hc, k * Hc]; string slab = ""; Ok(m.AreaObj.AddByCoord(4, ref xs, ref ys, ref zs, ref slab, "QA_SL"), "Slab"); Ok(m.AreaObj.SetDiaphragm(slab, Dia), "Slab diaphragm"); Ok(m.AreaObj.SetModifiers(slab, ref slabK), "Slab factors"); Ok(m.AreaObj.SetLoadUniform(slab, "QA_LL", -2, 6, true, "Global"), "Live load");
        }
        return ends;
    }

    /// <summary>A five-storey special moment frame, stiffer on one side, with the ASCE 7-22 pattern and the ACI 318-19 design of ETABS.</summary>
    private static void American(cSapModel m, string folder, string name)
    {
        const int storeys = 5; const double r = 8, cd = 5.5, omega = 3, sds = 1, sd1 = .6, s1 = .5, tl = 8, hn = storeys * Hc;
        var ends = FiveStoreys(m, [1, 1, 1, .1, .7, .7, 1, 1], [1, 1, 1, .1, .35, .35, 1, 1]);
        const string steel = "QA_420"; Ok(m.PropMaterial.SetMaterial(steel, eMatType.Rebar), "Rebar"); Ok(m.PropMaterial.SetORebar_1(steel, 4.2e5, 5.5e5, 4.2e5, 5.5e5, 2, 1, .01, .09, -.1, false), "Rebar strength");
        void Import(string table, string[] fields, params string[][] rows) => EccentricityWriteForm.Import(m, table, new(EccentricityWriteForm.ReadTable(m, table).Version, fields, [], [], []), rows);
        string[] Quake(string p, bool x, bool eccentric = true) { string e = eccentric ? "Yes" : "No", a = x ? "Yes" : "No", b = x ? "No" : "Yes", ae = x ? e : "No", be = x ? "No" : e; return [p, "No", a, ae, ae, b, be, be, "0.05", $"Story{storeys}", "Base", "Program Calculated", "0.016; 0.9", "1", "0.6", "8", "D", "0.5", "8", "1", "3", "5.5"]; }
        string[] quakeFields = ["Name", "IsAuto", "XDir", "XDirPlusE", "XDirMinusE", "YDir", "YDirPlusE", "YDirMinusE", "EccRatio", "TopStory", "BotStory", "PeriodType", "CtAndX", "Sds", "Sd1", "TL", "SiteClass", "S1", "R", "I", "Omega", "Cd"]; const string quakeTable = "Load Pattern Definitions - Auto Seismic - ASCE 7-22";
        Import(quakeTable, quakeFields, Quake("EQX", true, false), Quake("EQY", false)); // eccentricity along X comes later
        Import("Functions - Response Spectrum - IS1893 2016", ["Name", "Zone", "I", "SoilType", "R", "DampRatio"], ["QA_RS", "III", "1", "II", "5", "0.05"]); // only a shape: the shears are read back
        void Spectrum(double factor) { foreach (var (c, way) in new[] { ("SPECX", "U1"), ("SPECY", "U2") }) { string[] d = [way], fn = ["QA_RS"], axes = ["Global"]; double[] sf = [factor], ang = [0]; Ok(m.LoadCases.ResponseSpectrum.SetCase(c), "Spectrum case"); Ok(m.LoadCases.ResponseSpectrum.SetLoads(c, 1, ref d, ref fn, ref sf, ref axes, ref ang), "Spectrum load"); } }
        Spectrum(9.80665);
        void Combo(string c, params (string Case, double Factor)[] list) { Ok(m.RespCombo.Add(c, 0), "Combination"); foreach (var (k, f) in list) { var t = eCNameType.LoadCase; Ok(m.RespCombo.SetCaseList(c, ref t, k, f), "Combination part"); } }
        Combo("101", ("Dead", 1), ("QA_LL", 1)); Combo("U1", ("Dead", 1.2), ("QA_LL", .5), ("SPECX", 1)); Combo("U2", ("Dead", 1.2), ("QA_LL", .5), ("SPECY", 1));
        string file = Path.Combine(folder, $"NOT_FOR_CONSTRUCTION_{name}.EDB"); SaveNew(m, file);
        Ok(m.DesignConcrete.SetCode("ACI 318-19"), "Concrete design code"); Ok(m.PropFrame.SetRebarColumn("QA_C46", steel, steel, 1, 1, .06, 0, 4, 4, "25", "10", .1, 3, 3, false), "Column bars, 12 of 25 mm"); Ok(m.PropFrame.SetRebarColumn("QA_COL", steel, steel, 1, 1, .06, 0, 4, 4, "25", "10", .1, 3, 3, false), "Column bars, 12 of 25 mm");
        Ok(m.PropFrame.SetRebarBeam("QA_BM", steel, steel, .06, .06, .002, .002, .002, .002), "Beam bars 2000 mm²"); Ok(m.PropFrame.SetRebarBeam("QA_DEEP", steel, steel, .06, .06, .002, .002, .002, .002), "Beam bars 2000 mm²");

        (string Item, string Model, string Result, string Note)[] Run(Action<Form>? more = null)
        {
            using var form = Shown(new UsTallForm(m)); Named<ComboBox>(form, "This model is").SelectedItem = "ULS"; Named<ComboBox>(form, "Gravity").SelectedItem = "101";
            Named<ComboBox>(form, "Structural system").SelectedItem = "Special moment frame"; Named<ComboBox>(form, "Risk category").SelectedItem = "I or II";
            foreach (var (box, text) in new[] { ("SDS", "1"), ("SD1", "0.6"), ("S1", "0.5"), ("TL (s)", "8"), ("Height hn (m)", "20"), ("ρ", "1.3"), ("Wind drift 1 /", "400") }) Named<TextBox>(form, box).Text = text; more?.Invoke(form);
            Press(form, "Check model"); Expect(Status(form).StartsWith("ULS model:") || !m.GetModelIsLocked() && Status(form).Contains("Run the analysis first"), "American window: " + Status(form));
            return GridOf(form, "grid").Rows.Cast<DataGridViewRow>().Select(q => ($"{q.Cells["Item"].Value}", $"{q.Cells["In the model"].Value}", $"{q.Cells["Result"].Value}", $"{q.Cells["Note"].Value}")).ToArray();
        }
        Expect(Run().Length == 0 && !m.GetModelIsLocked(), "without results: nothing is judged and the analysis is not run");
        Solve(m, file); string[] frames = []; Out.Cases pick = new("101", "Modal", "SPECX", "SPECY", "EQX", "EQY", "WX", "WY", $"Story{storeys}");
        Expect(!Us.Read(m, pick).TwistX.Value.Eccentric && Us.Read(m, pick).TwistY.Value.Eccentric, "a pattern without eccentricity is noticed");
        // Scale the spectrum to 1.02 V, as an engineer would, and solve again.
        double w = storeys * (L * L * .15 + (2 * 5.5 + 5.4) * .15 + 5.4 * .3) * 25 /* beams between the column faces */ + (storeys - .5) * (2 * .36 + 2 * .24) * Hc * 25, ta = .0466 * Math.Pow(hn, .9), v;
        var early = Out.Read(m, pick); Compare("effective weight (kN)", early.WeightKN.Value, w, w); var (tx, ty, _) = SeismicReviewEngine.Fundamental(early.Modes.Value); double V(double t) => Math.Max(Math.Min(sds / r, sd1 / (Math.Min(t, 1.4 * ta) * r)), .044 * sds) * w;
        v = Math.Max(V(tx!.Value) / early.ShearX.Value.Spectrum, V(ty!.Value) / early.ShearY.Value.Spectrum); Ok(m.SetModelIsLocked(false), "Unlock the scratch model"); Import(quakeTable, quakeFields, Quake("EQX", true), Quake("EQY", false)); Spectrum(9.80665 * v * 1.02); SaveNew(m, file) /* ETABS will not analyse after a table edit until the model is saved and reopened */; Solve(m, file); Ok(m.DesignConcrete.StartDesign(), "Concrete frame design");
        string before = Setup.Hash(file); Ok(m.Results.Setup.DeselectAllCasesAndCombosForOutput(), "Output"); Ok(m.Results.Setup.SetCaseSelectedForOutput("Dead"), "Output"); string[] table = ["Modal"]; Ok(m.DatabaseTables.SetLoadCasesSelectedForDisplay(ref table), "Table cases");

        var o = Out.Read(m, pick); var f = Us.Read(m, pick); var input = Check.Read(m); var d = Duct.Read(m, input, Duct.Code.American); var cuts = Tall.Read(m, pick).Value;
        var patterns = f.Patterns.Value; Expect(patterns.Length == 2 && patterns.All(q => q is { R: r, Cd: cd, Omega: omega, Ie: 1, Sds: sds, Tl: tl } && Math.Abs(q.Sd1 - sd1) < 1e-6 && Math.Abs(q.S1 - s1) < 1e-6) && patterns.Single(q => q.Name == "EQX").Direction == "X" && patterns.Single(q => q.Name == "EQY").Direction == "Y", "ASCE 7-22 patterns: " + string.Join("; ", patterns.Select(q => q.ToString())));
        foreach (var (p, t, shear) in new[] { ("EQX", tx.Value, o.ShearX.Value.Static), ("EQY", ty.Value, o.ShearY.Value.Static) })
        {
            double used = Math.Min(t, 1.4 * ta); Compare($"period in {p} (s)", patterns.Single(q => q.Name == p).PeriodUsed, used, 20); // ETABS holds Ct in feet, 0.016, and x = 0.9
            Compare($"base shear of {p} from ETABS and by hand (kN)", shear, V(t), V(t));
        }
        // Torsional ratio from the corner joints: storey drift at the two edges, largest over average, worst of the three eccentricities.
        double Edge(string c, bool x, int storey)
        {
            double[] Moves(int k, int corner) { if (k == 0) return new double[3]; int z = 0; string[] o1 = [], e = [], lc = [], st = []; double[] sn = [], u1 = [], u2 = [], u3 = [], r1 = [], r2 = [], r3 = []; Ok(m.Results.JointDispl(ends[(k, corner)], eItemTypeElm.ObjectElm, ref z, ref o1, ref e, ref lc, ref st, ref sn, ref u1, ref u2, ref u3, ref r1, ref r2, ref r3), "Joint movement"); return (x ? u1 : u2).Take(z).ToArray(); }
            Ok(m.Results.Setup.DeselectAllCasesAndCombosForOutput(), "Output"); Ok(m.Results.Setup.SetCaseSelectedForOutput(c), "Output"); Ok(m.Results.Setup.SetOptionMultiStepStatic(2), "Every step"); /* this ETABS may have been left on envelopes */ var a = Moves(storey, 0).Zip(Moves(storey - 1, 0), (p, q) => p - q).ToArray(); var b = Moves(storey, x ? 3 : 1).Zip(Moves(storey - 1, x ? 3 : 1), (p, q) => p - q).ToArray();
            Expect(a.Length == 3, $"{c}: three positions of the load"); return a.Zip(b, (p, q) => Math.Max(Math.Abs(p), Math.Abs(q)) / Math.Abs((p + q) / 2)).Max();
        }
        foreach (var (c, x, twist) in new[] { ("EQX", true, f.TwistX.Value), ("EQY", false, f.TwistY.Value) })
        {
            Expect(twist.Eccentric && twist.Ratios.Length == storeys, $"{c}: 5 % eccentricity to both sides is found, {twist.Ratios.Length} storeys"); foreach (int k in new[] { 1, 3, storeys }) { double hand = Edge(c, x, k), read = twist.Ratios.Single(q => q.Place.StartsWith($"Story{k} ")).Ratio; Expect(Math.Abs(read - hand) < .0025, $"{c} Story{k}: torsional ratio {read:0.000}, from the joints {hand:0.000}"); }
        }
        Expect(f.TwistY.Value.Ratios.Max(q => q.Ratio) > 1.2, "the building is irregular along Y");
        Ok(m.Results.Setup.DeselectAllCasesAndCombosForOutput(), "Output"); Ok(m.Results.Setup.SetCaseSelectedForOutput("Dead"), "Output"); Ok(m.DatabaseTables.SetLoadCasesSelectedForDisplay(ref table), "Table cases");

        // Joints: the table of ETABS shows 1.2 x beam / column; the strength of the roof corner by strain compatibility is worked out below.
        var joints = d.Joints.Value; int compared = 0; foreach (System.Data.DataRow q in ModelTablesTab.Read(m, "Concrete Joint Design Summary - ACI 318-19").Rows)
        {
            double T(string field) => q.Table.Columns.Contains(field) && double.TryParse($"{q[field]}", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double z) ? z : 0; var j = joints.Single(z => z.Name == $"{q["Label"]} {q["Story"]}"); double most = Math.Max(T("BCMajRatio"), T("BCMinRatio")), js = Math.Max(T("JSMajRatio"), T("JSMinRatio")); if (!(js > 0)) continue; compared++; if ($"{q["ErrMsg"]}".Contains("Beam/Column capacity")) { Expect(j.ColumnBeam < 1.2, $"{j.Name}: column / beam {j.ColumnBeam:0.000} below 1.2; the ETABS table leaves the ratio out and shows an error"); continue; }
            Expect(Math.Abs(j.ColumnBeam * most - 1.2) < .01 && Math.Abs(j.Shear - js) < .002, $"{j.Name}: column / beam {j.ColumnBeam:0.000}, joint shear {j.Shear:0.000}; ETABS table {most:0.000} and {js:0.000}");
        }
        Expect(compared == 4 * storeys, $"{compared} joints compared with the ETABS table");
        Expect(d.Beams.Value.All(b => Math.Abs(b.Width - 300) < 1 && b.Whole) && d.Columns.Value.Length == 4 * storeys && d.AxialKN.Value.Count == 4 * storeys, "beams, columns and their axial load");

        double drift = o.DriftX.Value.Max(q => q.Ratio) * cd, gravity = w + Hc / 2 * 1.2 * 25 + storeys * 72, theta = cuts.Max(c => c.GravityKN * o.DriftX.Value.Single(q => q.Storey == c.Storey).Ratio / c.ShearX); Compare("load at the foot, combination 101 (kN)", cuts.Single(c => c.Storey == "Story1").GravityKN, gravity, gravity);
        var clock = System.Diagnostics.Stopwatch.StartNew(); Dictionary<string, (string Item, string Model, string Result, string Note)>? first = null;
        foreach (var units in new[] { eUnits.kN_m_C, eUnits.N_mm_C, eUnits.kip_ft_F })
        {
            Ok(m.SetPresentUnits(units), "Units"); clock.Restart(); var rows = Run().ToDictionary(q => q.Item); clock.Stop(); first ??= rows; var differ = rows.Where(q => q.Value.Model != first[q.Key].Model || q.Value.Result != first[q.Key].Result).Select(q => $"{q.Key}: {first[q.Key].Model} / {q.Value.Model}").ToArray();
            Expect(differ.Length == 0 && m.GetPresentUnits() == units, $"same rows with the model shown in {units}, {clock.Elapsed.TotalSeconds:0.0} s {string.Join("; ", differ)}");
        }
        Ok(m.SetPresentUnits(eUnits.kN_m_C), "Units"); foreach (var q in first!.Values) Console.WriteLine($"     {q.Result,-11} {q.Item}: {q.Model} | {q.Note}");
        void Is(string want, string item, string says = "") { var q = first[item]; Expect(q.Result == want && $"{q.Model} {q.Note}".Contains(says), $"{want}: {item} = {q.Result} {q.Model} {q.Note}"); } static string Text(double z, string format) => z.ToString(format, System.Globalization.CultureInfo.InvariantCulture);
        Is(Check.Pass, "Height for the structural system", "no limit"); Is(Check.Pass, "Earthquake values in the model"); Is(Check.Pass, "Period in the earthquake patterns"); Is(Check.Pass, "Stiffness factors, ULS model"); foreach (string a in new[] { "X", "Y" }) { Is(Check.Pass, "Static base shear / V, " + a); Is(Check.Pass, "Spectrum base shear / V, " + a); Is(Check.Pass, "Soft storey, " + a); }
        Is(Check.NotChecked, "Torsional irregularity ratio, Y", "Irregular"); Is(drift <= .02 / 1.3 ? Check.Pass : Check.NotChecked, "Design storey drift, X", Text(drift, "0.0000")); if (drift > .02 / 1.3) Is(Check.NotChecked, "Design storey drift, X", "unscaled spectrum"); // the test spectrum is scaled up to reach V
        Expect(first["Stability coefficient θ, X"].Model.StartsWith(Text(theta, "0.0000")), $"stability coefficient {theta:0.0000}: {first["Stability coefficient θ, X"]}");
        Is(Check.Pass, "Beam width / width allowed by the column"); Is(Check.Pass, "Least column size", "400"); Is(Check.NotNeeded, "Dual system: share of the moment frames"); Is(Check.NotChecked, "Wall shear / greatest strength", "no wall piers");
        Expect(Run(form => Named<TextBox>(form, "SDS").Text = "0.9").Single(q => q.Item == "Earthquake values in the model").Result == Check.Fail, "an SDS other than that of the model fails"); Expect(Run(form => Named<TextBox>(form, "S1").Text = "").Single(q => q.Item == "Spectrum base shear / V, X") is { Result: Check.NotChecked, Note: "Enter S1." }, "an empty S1 leaves the base shear NOT CHECKED");
        bool dead = false; int shown = 0; string[] cases = []; Ok(m.Results.Setup.GetCaseSelectedForOutput("Dead", ref dead), "Output"); Ok(m.DatabaseTables.GetLoadCasesSelectedForDisplay(ref shown, ref cases), "Table cases");
        Expect(dead, "output choice unchanged"); Expect(shown == 1 && cases[0] == "Modal", $"table cases unchanged: {shown} {string.Join(", ", cases)}"); Expect(m.GetModelIsLocked() && Setup.Hash(file) == before, $"results and model file unchanged: locked {m.GetModelIsLocked()}, {file}");

        // The Indian reader refuses the American design.
        try { _ = Duct.Read(m, Check.Read(m)).Joints.Value; Expect(false, "IS 13920 reads joints of an ACI design"); } catch (InvalidOperationException ex) { Expect(ex.Message.Contains("not IS 456"), "IS 13920 does not take joints of an ACI design: " + ex.Message); }
    }
}
