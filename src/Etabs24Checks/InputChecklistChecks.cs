using System.Windows.Forms;
using CSiNET8PluginExample1;
using ETABSv1;
using static WindLiveChecks;
using Check = CSiNET8PluginExample1.InputChecklist;
using Setup = CSiNET8PluginExample1.ProjectSetup;

/// <summary>Input checklist: every rule offline with one fault at a time, and the window on a scratch model (--checklist-live).</summary>
internal static partial class AssignmentLiveChecks
{
    private static readonly Dictionary<string, string> Agreed = new()
    {
        ["Minimum concrete grade"] = "M30", ["Maximum concrete grade"] = "M40",
        ["Building height used for the period"] = "7", ["Seismic zone"] = "III", ["Soil type"] = "II (medium)", ["Importance factor I"] = "1.2", ["Response reduction factor R"] = "5",
        ["Period formula"] = "0.075 h^0.75", ["Period used, X"] = "0.8", ["Period used, Y"] = "0.6", ["Damping"] = "5", ["Vertical earthquake applied"] = "Yes", ["Basic wind speed"] = "39",
        ["P-Delta"] = "Based on loads", ["Temperature change"] = "25", ["Staged construction analysed"] = "Yes",
        ["Merge tolerance"] = "1", ["Floor diaphragms"] = "Semi-rigid", ["Wall auto-mesh size"] = "1", ["Steel for main bars"] = "Fe 500D", ["Steel for shear bars"] = "Fe 415",
        ["Beam cover, to centre of bar"] = "60", ["Column cover"] = "40", ["Wall cover, to face of bar"] = "30",
        ["Slab in-plane, ULS model"] = "0.25", ["Slab bending, ULS model"] = "0.3", ["Slab bending, SLS model"] = "0.5", ["Retaining wall, ULS model"] = "0.65", ["Retaining wall, SLS model"] = "0.8",
        ["Earth pressure in ULS combinations"] = "Factored with the combination", ["Fire tender factor in ULS combinations"] = "1.5", ["Beam torsion, ULS model"] = "0.1", ["Loads in P-Delta"] = "1.2 dead + 0.5 live (IS 16700 7.2 d)",
        ["Gravity deflection limit"] = "120", ["Terrace movement limit in earthquake: height divided by"] = "250", ["Terrace movement limit in wind: height divided by"] = "500",
        // Short base dimensions, so that 0.09 h / √d is just above the periods 0.8 and 0.6 s: 0.813 and 0.601 s for 7 m.
        ["Period rule"] = "0.09 h / √d, other buildings (IS 1893)", ["Base dimension along X"] = "0.6", ["Base dimension along Y"] = "1.1", ["ETABS group that holds the retaining walls"] = "QA_RET",
        ["Corrected N, weighted average of the top 30 m"] = "20", ["Liquefaction expected"] = "No", ["Foundation type"] = "Raft", ["Foundation on hard rock"] = "No", ["Foundation depth below ground, without pile length"] = "2",
        ["Largest calculated settlement under gravity"] = "40", ["Angular distortion: 1 divided by"] = "750", ["Boreholes at this building"] = "2", ["Least borehole depth below founding level, or below pile tips"] = "40", ["Width of the raft, or of the largest footing"] = "20",
        ["Soil at founding level"] = "Sand or hard clay", ["Largest pile diameter"] = "1200"
    };
    /// <summary>Items ETABS cannot confirm, whatever the model holds.</summary>
    private static readonly string[] ByHand = ["Period formula", "Base dimension along X", "Base dimension along Y", "Earth pressure load patterns, separated by commas", "Fire tender load patterns, separated by commas",
        "Liquefaction expected", "Foundation type", "Foundation on hard rock", "Boreholes at this building", "Width of the raft, or of the largest footing", "Soil at founding level", "Largest pile diameter"];
    private static bool Compared(Setup.Definition d) => "DEFJ".Contains(d.Ref[0]) || d.Description.Contains("concrete grade") || d.Ref[0] == 'H' && Agreed.ContainsKey(d.Description);

    private static Setup AgreedSetup(params Setup.Floor[] floors) => new()
    {
        Items = Setup.New().Items.Select(i =>
        {
            var d = Setup.Definitions.Single(x => x.Ref == i.Ref); string value = Agreed.GetValueOrDefault(d.Description, i.Value);
            return value == "" ? i : i with { Value = value, Status = Setup.Closed };
        }).ToArray(), Floors = floors
    };
    private static Setup Change(Setup s, string item, Func<Setup.Item, Setup.Item> edit)
    {
        string id = Setup.Definitions.Single(d => d.Description == item).Ref;
        return new() { Items = s.Items.Select(i => i.Ref == id ? edit(i) : i).ToArray(), Floors = s.Floors };
    }

    /// <summary>Called by --apply-ui-offline.</summary>
    internal static void ChecklistOffline(Action<bool, string> must)
    {
        static Check.Fact<T> Fact<T>(T value) => new(value);
        double[] frame = [1, 1, 1, .1, .7, .7, 1, 1], beam = [1, 1, 1, .1, .35, .35, 1, 1], wall = [.7, .7, 1, 1, 1, 1, 1, 1, 1, 1], slab = [.25, .25, .25, .3, .3, .3, 1, 1, 1, 1];
        Check.Member[] members = [new("C1", Check.Role.Column, "S1", "COL", true, 40, frame), new("B1", Check.Role.Beam, "S1", "BM", true, 30, beam),
            new("W1", Check.Role.Wall, "S1", "WL", true, 40, wall), new("F1", Check.Role.Slab, "S1", "SL", true, 30, slab), new("ST", Check.Role.Beam, "S1", "ISMB", false, double.NaN, null),
            new("R1", Check.Role.Wall, "S1", "WL", true, 40, [.65, .65, 1, 1, 1, 1, 1, 1, 1, 1]), new("B2", Check.Role.Beam, "S1", "BM", true, 30, beam)];
        Check.Seismic eqx = new("EQX", "0.16", "II", "1.2", "5", "User Defined", "0.8", true, false, "S2", "Base"), eqy = eqx with { Name = "EQY", Period = "0.6", X = false, Y = true };
        Check.DeltaLoad dead = new("Dead", 1.2, false, true, "dead"), live = new("Live", .5, false, false, "live");
        static Check.Combination Sum(string name, bool lateral, double d, double l, double ep, double ftl, string unread = "") => new(name, new() { ["Dead"] = d, ["Live"] = l, ["EP"] = ep, ["FTL"] = ftl }, lateral, unread);
        Check.Combination[] combos = [Sum("C1", false, 1.5, 1.5, 1.5, 1.5), Sum("C2", true, 1.2, 1.2, 1.2, 1.2), Sum("C3", true, .9, 0, 1.5, 0), Sum("S1", false, 1, 1, 1, 1)];
        Check.Bars column = new("COL", Check.Role.Column, true, 500, 415, [40]), beamBars = new("BM", Check.Role.Beam, true, 500, 415, [60, 60]);
        var good = new Check.Facts(Fact((0d, new Check.Storey[] { new("S2", 3, 7), new("S1", 4, 4) })), Fact(members), Fact<Check.Seismic[]>([eqx, eqy]), Fact<string[]>([]),
            Fact<Check.Spectrum[]>([new("RS", "III", "II", 5, "1.2", "5")]), Fact<(string, double)[]>([("SPEC", 5)]), Fact<string[]>(["SPEC"]), Fact<(string, double)[]>([("WX", 39)]),
            Fact(("Iterative Based on Loads", new[] { dead, live })), Fact<string[]>(["SEQ"]), Fact(1d), Fact<(string, bool)[]>([("D1", true)]),
            Fact<(double, (string, string)[])>((1, [("W1", "Auto Rectangular")])), Fact<Check.Bars[]>([column, beamBars]),
            Fact<(string, double)[]>([("TEMP", 25), ("TEMP-", -25)]), Fact<(string, double?)[]>([("P1 S1", 30)]), Fact(combos), Fact(new Dictionary<string, string[]> { ["QA_RET"] = ["R1"] }), new("There is no record of wind loads written by this plugin.", false), Fact<string[]>(["Dead", "Live", "EP", "FTL"]));
        Setup.Floor s1 = new("S1", 4, "", "M40", "M40", "M30", true), s2 = new("s2", 3, "", "None", "None", "None", true);
        var setup = AgreedSetup(s2, s1);
        Check.Row Of(Setup s, Check.Facts f, string item, bool uls = true) => Check.Compare(s, f, uls).Single(r => r.Item == item);

        var all = Check.Compare(setup, good, true);
        foreach (var d in Setup.Definitions.Where(Compared))
        {
            var row = all.Single(r => r.Ref == d.Ref);
            string want = ByHand.Contains(d.Description) || d.Description.EndsWith("SLS model") ? Check.NotChecked : Check.Pass;
            must(row.Result == want, $"checklist, matching model: {d.Description} = {row.Result} {row.Note}");
        }
        must(all.Where(r => r.Ref == "Floor").Select(r => r.Result).SequenceEqual([Check.Pass, Check.Pass]), "checklist: matching floors pass");

        // One fault each. The named item must fail.
        void Fails(string item, Check.Facts f, string why) { var row = Of(setup, f, item); must(row.Result == Check.Fail, $"checklist fault, {why}: {row.Result} {row.Note}"); }
        Check.Facts M(int i, Func<Check.Member, Check.Member> edit) => good with { Members = Fact(members.Select((m, k) => k == i ? edit(m) : m).ToArray()) };
        double[] With(double[] v, int i, double x) { var c = (double[])v.Clone(); c[i] = x; return c; }
        Check.Facts Q(Check.Seismic p) => good with { Seismic = Fact<Check.Seismic[]>([eqx, p]) };
        Fails("Minimum concrete grade", M(1, m => m with { GradeMPa = 25 }), "M25 beam");
        Fails("Maximum concrete grade", M(0, m => m with { GradeMPa = 45 }), "M45 column");
        Fails("Building height used for the period", Q(eqy with { Top = "S1" }), "pattern stops at a lower storey");
        Fails("Seismic zone", Q(eqy with { Z = "0.24" }), "zone IV in one pattern");
        Fails("Seismic zone", good with { Spectra = Fact<Check.Spectrum[]>([new("RS", "IV", "II", 5)]) }, "zone IV in the spectrum");
        Fails("Soil type", Q(eqy with { Soil = "III" }), "soft soil in one pattern");
        Fails("Importance factor I", Q(eqy with { I = "1" }), "I = 1");
        Fails("Response reduction factor R", Q(eqy with { R = "3" }), "R = 3");
        Fails("Period used, X", good with { Seismic = Fact<Check.Seismic[]>([eqx with { Period = "0.9" }, eqy]) }, "X period");
        Fails("Period used, Y", Q(eqy with { Period = "0.8" }), "Y period");
        Fails("Damping", good with { CaseDamping = Fact<(string, double)[]>([("SPEC", 2)]) }, "2 % in the case");
        Fails("Damping", good with { Spectra = Fact<Check.Spectrum[]>([new("RS", "III", "II", 2)]) }, "2 % in the function");
        Fails("Basic wind speed", good with { Wind = Fact<(string, double)[]>([("WX", 39), ("WY", 44)]) }, "44 m/s in Y");
        Fails("P-Delta", good with { PDelta = Fact(("None", Array.Empty<Check.DeltaLoad>())) }, "P-Delta off");
        Fails("Loads in P-Delta", good with { PDelta = Fact(("Iterative Based on Loads", new[] { live })) }, "no self-weight");
        Fails("Loads in P-Delta", good with { PDelta = Fact(("Iterative Based on Loads", new[] { dead, new("EQX", 1, true, false) })) }, "earthquake load in P-Delta");
        Fails("Staged construction analysed", good with { Staged = Fact<string[]>([]) }, "no staged case");
        Fails("Merge tolerance", good with { MergeMm = Fact(10d) }, "10 mm");
        Fails("Floor diaphragms", good with { Diaphragms = Fact<(string, bool)[]>([("D1", true), ("D2", false)]) }, "one rigid diaphragm");
        Fails("Floor diaphragms", good with { Diaphragms = Fact<(string, bool)[]>([]) }, "floors without a diaphragm");
        Fails("Wall auto-mesh size", good with { Mesh = Fact<(double, (string, string)[])>((1.25, [("W1", "Auto Rectangular")])) }, "1.25 m");
        Fails("Steel for main bars", good with { Bars = Fact<Check.Bars[]>([column with { MainMPa = 415 }, beamBars]) }, "Fe 415 column bars");
        Fails("Steel for shear bars", good with { Bars = Fact<Check.Bars[]>([column, beamBars with { ShearMPa = 500 }]) }, "Fe 500 stirrups");
        Fails("Beam cover, to centre of bar", good with { Bars = Fact<Check.Bars[]>([column, beamBars with { CoverMm = [60, 50] }]) }, "bottom cover");
        Fails("Column cover", good with { Bars = Fact<Check.Bars[]>([column with { CoverMm = [50] }, beamBars]) }, "column cover");
        foreach (var (item, i, k) in new[] { ("Column bending", 0, 4), ("Column bending", 0, 5), ("Wall in-plane", 2, 0), ("Wall in-plane", 2, 1), ("Beam bending", 1, 5), ("Slab in-plane", 3, 2), ("Slab bending", 3, 5) })
            Fails($"{item}, ULS model", M(i, m => m with { Factors = With(m.Factors!, k, 1) }), $"{item} factor {k} left at 1");

        Fails("Importance factor I", good with { Spectra = Fact<Check.Spectrum[]>([new("RS", "III", "II", 5, "1", "5")]) }, "I = 1 in the spectrum");
        Fails("Response reduction factor R", good with { Spectra = Fact<Check.Spectrum[]>([new("RS", "III", "II", 5, "1.2", "4")]) }, "R = 4 in the spectrum");
        Fails("Temperature change", good with { Temperature = Fact<(string, double)[]>([("TEMP", 25), ("TEMP-", -20)]) }, "20 °C in one pattern");
        Fails("Wall cover, to face of bar", good with { Piers = Fact<(string, double?)[]>([("P1 S1", 30), ("P1 S2", 25)]) }, "25 mm in one pier");
        Fails("Retaining wall, ULS model", M(5, m => m with { Factors = With(m.Factors!, 1, 1) }), "retaining wall factor");
        Fails("Wall in-plane, ULS model", good with { Groups = Fact(new Dictionary<string, string[]> { ["QA_RET"] = [] }) }, "a retaining wall that is not in the group");
        Check.Facts C(int i, Check.Combination c) => good with { Combinations = Fact(combos.Select((x, k) => k == i ? c : x).ToArray()) };
        const string earth = "Earth pressure in ULS combinations", fire = "Fire tender factor in ULS combinations";
        Fails(earth, C(1, Sum("C2", true, 1.2, 1.2, 1, 1.2)), "earth pressure 1.0 with dead 1.2");
        Fails(earth, C(0, Sum("C1", false, 1.5, 1.5, 0, 1.5)), "earth pressure left out");
        Fails(earth, good with { Combinations = Fact(combos.Select(c => c with { Factors = new() { ["Dead"] = c.Factors["Dead"] } }).ToArray()) }, "earth pressure in no combination");
        Fails(fire, C(0, Sum("C1", false, 1.5, 1.5, 1.5, .9)), "fire tender 0.9");
        Fails(fire, C(1, Sum("C2", true, 1.2, 1.2, 1.2, 1.05)), "fire tender 1.05 with wind");
        Fails(fire, C(2, Sum("C3", true, .9, 0, 1.5, 1.2)), "fire tender kept with 0.9 dead");
        Fails("Loads in P-Delta", good with { PDelta = Fact(("Iterative Based on Loads", new[] { dead, live, new("SIDL", 0, false, false, "dead") })) }, "a dead load left out");
        Fails("Loads in P-Delta", good with { PDelta = Fact(("Iterative Based on Loads", new[] { dead with { Factor = 1.5 }, live })) }, "dead 1.5");
        Fails("Loads in P-Delta", good with { PDelta = Fact(("Iterative Based on Loads", new[] { dead, live with { Factor = 1.2 } })) }, "live 1.2");
        Check.Facts Beams(double first, double second) => good with { Members = Fact(members.Select((m, k) => k is 1 or 6 ? m with { Factors = With(m.Factors!, 3, k == 1 ? first : second) } : m).ToArray()) };
        Fails("Beam torsion, ULS model", Beams(1, 1), "torsion of every beam left at 1");
        Fails("Beam torsion, ULS model", Beams(.1, .5), "torsion of one beam at 0.5");

        // Agreed values against each other: the geotechnical report and the period rule. Limits typed from the codes.
        Setup Say(string item, string value) => Change(setup, item, i => i with { Value = value });
        void Row(string want, Setup s, string item, string why) { var row = Of(s, good, item); must(row.Result == want && (want != Check.NotChecked || row.Note != ""), $"checklist, {why}: {item} = {row.Result} {row.Model} {row.Note}"); }
        const string n30 = "Corrected N, weighted average of the top 30 m", deep = "Foundation depth below ground, without pile length", settle = "Largest calculated settlement under gravity", angle = "Angular distortion: 1 divided by", rule = "Period rule";
        Row(Check.Fail, Say(n30, "9"), n30, "N 9 is soft soil but type II is agreed");
        Row(Check.Pass, Change(Say(n30, "9"), "Soil type", i => i with { Value = "III (soft)" }), n30, "N 9 with type III");
        Row(Check.NotChecked, Change(setup, "Soil type", i => i with { Value = "I (hard)" }), n30, "type I with N 20 needs the strata");
        // IS 1904:2021 Table 1 iii a, IS 12070 3.3 and IS 16700 9.8.1: value, foundation, soil, result.
        const string kind = "Foundation type", onRock = "Foundation on hard rock", soilAt = "Soil at founding level", holes = "Boreholes at this building", bore = "Least borehole depth below founding level, or below pile tips", footings = "Isolated or strip footings";
        foreach (var (mm, type, ground, want) in new[] { ("75", "Raft", "sand", Check.Pass), ("76", "Raft", "sand", Check.NotChecked), ("126", "Raft", "sand", Check.Fail), ("125", "Raft", "clay", Check.Pass), ("126", "Raft", "clay", Check.Fail), ("125", "Piled raft", "clay", Check.Pass),
            ("60", footings, "sand", Check.Pass), ("61", footings, "sand", Check.NotChecked), ("75", footings, "clay", Check.Pass), ("76", footings, "clay", Check.NotChecked), ("12", "Raft", "rock", Check.Pass), ("13", "Raft", "rock", Check.NotChecked), ("51", "Raft", "rock", Check.Fail), ("40", "Piles", "sand", Check.NotChecked) })
            Row(want, Change(Change(Change(Say(settle, mm), kind, i => i with { Value = type }), soilAt, i => i with { Value = ground == "clay" ? "Plastic clay" : "Sand or hard clay" }), onRock, i => i with { Value = ground == "rock" ? "Yes" : "No" }), settle, $"{mm} mm, {type}, {ground}");
        Row(Check.NotChecked, Change(Say(settle, "76"), soilAt, i => i with { Status = Setup.Open }), settle, "76 mm raft, soil not agreed");
        Row(Check.Pass, Change(Say(angle, "500"), kind, i => i with { Value = footings }), angle, "1 / 500 between footings"); Row(Check.NotChecked, Change(Say(angle, "499"), kind, i => i with { Value = footings }), angle, "1 / 499 between footings");
        Row(Check.Pass, Change(Say(deep, "0.5"), kind, i => i with { Value = footings }), deep, "footing 0.5 m deep"); Row(Check.Fail, Change(Say(deep, "0.49"), kind, i => i with { Value = footings }), deep, "footing 0.49 m deep");
        // IS 1892:2021 Table 2 and 5.6.3.2.
        foreach (var (high, n, want) in new[] { ("50", "1", Check.Fail), ("50", "2", Check.NotChecked), ("51", "2", Check.Fail), ("51", "3", Check.Pass) }) Row(want, Change(Say(holes, n), "Building height used for the period", i => i with { Value = high }), holes, $"{n} boreholes, {high} m high");
        foreach (var (m, type, wide, rock, want) in new[] { ("40", "Raft", "20", "No", Check.Pass), ("39", "Raft", "20", "No", Check.NotChecked), ("19", "Raft", "20", "No", Check.Fail), ("5.9", "Raft", "4", "No", Check.Fail), ("6", "Raft", "4", "No", Check.NotChecked),
            ("9", footings, "3", "No", Check.Pass), ("6", footings, "3", "No", Check.NotChecked), ("5.9", footings, "3", "No", Check.Fail), ("6", "Piles", "20", "No", Check.Pass), ("5.9", "Piles", "20", "No", Check.Fail), ("6", "Piled raft", "20", "No", Check.NotChecked), ("5", "Raft", "20", "Yes", Check.Pass), ("4.9", "Raft", "20", "Yes", Check.Fail) })
            Row(want, Change(Change(Change(Say(bore, m), kind, i => i with { Value = type }), "Width of the raft, or of the largest footing", i => i with { Value = wide }), onRock, i => i with { Value = rock }), bore, $"{m} m, {type} {wide} m wide, rock {rock}");
        Row(Check.Pass, Say(angle, "500"), angle, "1 / 500"); Row(Check.Fail, Say(angle, "499"), angle, "1 / 499");
        Setup tall = Change(setup, "Building height used for the period", i => i with { Value = "150" });
        Row(Check.Pass, Change(tall, deep, i => i with { Value = "10" }), deep, "150 / 15 = 10 m raft"); Row(Check.Fail, Change(tall, deep, i => i with { Value = "9.9" }), deep, "9.9 m raft");
        Row(Check.Pass, Change(Change(tall, deep, i => i with { Value = "7.5" }), "Foundation type", i => i with { Value = "Piled raft" }), deep, "150 / 20 = 7.5 m piled raft");
        Row(Check.Fail, Say("Liquefaction expected", "Yes"), "Liquefaction expected", "liquefaction");
        Row(Check.Fail, Say("Base dimension along X", "0.7"), rule, "0.09 x 7 / √0.7 = 0.753 s is shorter than 0.8 s");
        Row(Check.Fail, Say(rule, "0.075 h^0.75, concrete frame (IS 1893)"), rule, "0.323 s");
        Row(Check.Fail, Say(rule, "0.0672 h^0.75, other concrete building of 50 m and more (IS 16700)"), rule, "a 7 m building");
        Row(Check.Pass, Change(tall, rule, i => i with { Value = "0.0672 h^0.75, other concrete building of 50 m and more (IS 16700)" }), rule, "2.88 s for 150 m");

        // Nothing unread or undecided may pass.
        void Open(string item, Setup s, Check.Facts f, string why, bool uls = true) { var row = Of(s, f, item, uls); must(row.Result == Check.NotChecked && row.Note != "", $"checklist not checked, {why}: {row.Result} {row.Note}"); }
        Open("Seismic zone", Change(setup, "Seismic zone", i => i with { Status = Setup.Open }), good, "open item although the model agrees");
        Open("Seismic zone", Change(setup, "Seismic zone", i => i with { Status = Setup.Open }), Q(eqy with { Z = "0.24" }), "open item that differs");
        Open("Seismic zone", Change(setup, "Seismic zone", i => i with { Status = Setup.Open, Value = "" }), good, "empty item");
        Open("P-Delta", Change(setup, "P-Delta", i => i with { Status = Setup.NotNeeded, Note = "Low rise" }), good, "not needed");
        Open("Loads in P-Delta", Change(setup, "Loads in P-Delta", i => i with { Value = Setup.Other, Note = "Site rule" }), good, "'Other' decision");
        Open(earth, setup, C(1, Sum("C2", true, 1.2, 1.2, 1.2, 1.2, "SEQ is not a linear static or spectrum case")), "a combination that cannot be expanded");
        Open(earth, setup, good with { LoadPatterns = Fact<string[]>(["Dead", "Live", "FTL"]) }, "no earth pressure pattern");
        Open(earth, setup, good with { Combinations = Fact<Check.Combination[]>([combos[3]]) }, "no factored combination");
        Open("Retaining wall, ULS model", setup, good with { Groups = Fact(new Dictionary<string, string[]>()) }, "no such group");
        Open("Wall cover, to face of bar", setup, good with { Piers = Fact<(string, double?)[]>([("P1 S1", null)]) }, "no cover in the overwrites");
        Open("Temperature change", setup, good with { Temperature = Fact<(string, double)[]>([]) }, "no temperature load");
        Open("Beam torsion, ULS model", setup, Beams(.1, 1), "one beam with full torsion");
        Open("Importance factor I", setup, good with { Spectra = Fact<Check.Spectrum[]>([new("RS", "", "", double.NaN)]) }, "a user's own spectrum");
        var typed = good with { Wind = Fact<(string, double)[]>([]) };
        Open("Basic wind speed", setup, typed, "typed wind loads without a record");
        Open("Basic wind speed", setup, typed with { WindRecord = Fact(("loads changed", 39d, (bool?)null)) }, "wind loads changed after they were written");
        must(Of(setup, typed with { WindRecord = Fact(("wind window", 39d, (bool?)true)) }, "Basic wind speed").Result == Check.Pass, "checklist: wind written by the wind window at the agreed speed passes");
        Fails("Basic wind speed", typed with { WindRecord = Fact(("wind window", 44d, (bool?)true)) }, "wind written at 44 m/s");
        string dir = Directory.CreateTempSubdirectory("wind-").FullName;
        try
        {
            string model = Path.Combine(dir, "a.EDB"); new WindRecord(39, [new("WX", "S1", 100, 0), new("WY", "S1", 0, 50)]).Save(model);
            Dictionary<string, string>[] Loads(string fx) => [new() { ["Name"] = "WX", ["Story"] = "S1", ["Fx"] = fx, ["Fy"] = "0" }, new() { ["Name"] = "WX", ["Story"] = "S1", ["Fx"] = "40000", ["Fy"] = "0" }, new() { ["Name"] = "WY", ["Story"] = "S1", ["Fx"] = "0", ["Fy"] = "50000" }];
            must(WindRecord.Compare(model, Loads("60000"), .001) is { Speed: 39, Ok: true }, "wind record: loads on two floors of a storey, shown in newtons, match");
            must(WindRecord.Compare(model, Loads("61000"), .001) is { Ok: null } c && c.Text.Contains("WX") && !c.Text.Contains("WY"), "wind record: a changed load is named");
        }
        finally { Directory.Delete(dir, true); }
        Open("Merge tolerance", setup, good with { MergeMm = new("ETABS refused", false) }, "failed read");
        Open("Seismic zone", setup, good with { OtherSeismic = Fact<string[]>(["EQZ"]) }, "a pattern of another kind");
        Open("Seismic zone", setup, good with { Seismic = Fact<Check.Seismic[]>([]), Spectra = Fact<Check.Spectrum[]>([]) }, "no seismic pattern");
        Open("Period used, X", setup, good with { Seismic = Fact<Check.Seismic[]>([eqx with { PeriodType = "Program Calculated" }, eqy]) }, "period left to the program");
        Open("Damping", setup, good with { CaseDamping = Fact<(string, double)[]>([("SPEC", double.NaN)]) }, "damping not constant");
        Open("Vertical earthquake applied", setup, good with { VerticalCases = Fact<string[]>([]) }, "no vertical spectrum");
        Open("Basic wind speed", setup, good with { Wind = Fact<(string, double)[]>([]) }, "user wind loads");
        Open("Wall auto-mesh size", setup, good with { Mesh = Fact<(double, (string, string)[])>((1, [("W1", "Default")])) }, "wall without rectangular meshing");
        Open("Column cover", setup, good with { Bars = Fact<Check.Bars[]>([column with { Read = false, CoverMm = [] }]) }, "bars not readable");
        Open("Column bending, ULS model", setup, M(0, m => m with { Factors = null }), "factors not readable");
        Open("Minimum concrete grade", setup, M(0, m => m with { Concrete = null, GradeMPa = double.NaN }), "material not readable");
        Open("Column bending, ULS model", setup, good, "ULS factors on the SLS model", uls: false);
        Open("Wall in-plane, ULS model", Change(setup, "ETABS group that holds the retaining walls", i => i with { Status = Setup.Open }), M(2, m => m with { Factors = [.65, .65, 1, 1, 1, 1, 1, 1, 1, 1] }), "wall with the retaining wall factor");

        string Floor(Setup s, Check.Facts f, string name) => Check.Compare(s, f, true).Single(r => r.Ref == "Floor" && r.Item == name).Result;
        must(Floor(AgreedSetup(s2, s1 with { HeightM = 4.2 }), good, "S1") == Check.Fail, "checklist: storey height differs");
        must(Floor(AgreedSetup(s2, s1 with { WallGrade = "M50" }), good, "S1") == Check.Fail, "checklist: wall grade differs");
        must(Floor(AgreedSetup(s2, s1 with { ColumnGrade = "None" }), good, "S1") == Check.Fail, "checklist: column where none is agreed");
        must(Floor(AgreedSetup(s2, s1 with { Confirmed = false }), good, "S1") == Check.NotChecked, "checklist: unconfirmed floor is not checked");
        must(Floor(AgreedSetup(s1), good, "S2") == Check.Fail, "checklist: extra storey in the model");
        must(Floor(AgreedSetup(s2, s1, s1 with { Name = "S9" }), good, "S9") == Check.Fail, "checklist: storey missing from the model");
        must(Check.Compare(AgreedSetup(), good, true).Single(r => r.Ref == "Floors").Result == Check.NotChecked, "checklist: no floors entered");

        using var form = new InputChecklistForm(null!);
        _ = form.Handle; foreach (var c in Tree(form)) _ = c.Handle;
        Press(form, "Check model");
        must(Status(form).Contains("ULS or SLS") && !Named<Button>(form, "Export…").Enabled, "checklist window: asks which model this is");
        Named<ComboBox>(form, "This model is").SelectedItem = "ULS"; Press(form, "Check model");
        must(Status(form).Contains("project setup"), "checklist window: needs a setup file");
    }

    internal static int RunChecklist(string folder, int? pid = null)
    {
        using var answers = new DialogAnswers();
        return Session(folder, pid, [("input checklist", Checklist)]);
    }

    private static void Checklist(cSapModel m, string folder, string name)
    {
        Ok(m.InitializeNewModel(eUnits.kN_m_C), "InitializeNewModel");
        Ok(m.File.NewGridOnly(2, 3, 4, 2, 2, L, L), "Two storeys");
        foreach (var (mat, fc) in new[] { ("QA_M40", 40e3), ("QA_M30", 30e3) })
        {
            Ok(m.PropMaterial.SetMaterial(mat, eMatType.Concrete), "Concrete");
            Ok(m.PropMaterial.SetOConcrete_1(mat, fc, false, 0, 2, 4, .002, .0035, -.1, 0, 0), "Concrete strength");
        }
        foreach (var (mat, fy) in new[] { ("QA_500", 5e5), ("QA_415", 4.15e5) })
        {
            Ok(m.PropMaterial.SetMaterial(mat, eMatType.Rebar), "Bars");
            Ok(m.PropMaterial.SetORebar_1(mat, fy, fy * 1.1, fy, fy * 1.1, 2, 1, .01, .09, -.1, false), "Bar strength");
        }
        Ok(m.PropFrame.SetRectangle("QA_COL", "QA_M40", .6, .6), "Column"); Ok(m.PropFrame.SetRectangle("QA_BM", "QA_M30", .5, .3), "Beam");
        Ok(m.PropFrame.SetRebarColumn("QA_COL", "QA_500", "QA_415", 1, 1, .04, 0, 3, 3, "20", "10", .15, 3, 3, true), "Column bars");
        Ok(m.PropFrame.SetRebarBeam("QA_BM", "QA_500", "QA_415", .06, .06, 0, 0, 0, 0), "Beam bars");
        Ok(m.PropArea.SetWall("QA_WL", eWallPropType.Specified, eShellType.ShellThin, "QA_M40", .2), "Wall");
        Ok(m.PropArea.SetSlab("QA_SL", eSlabType.Slab, eShellType.ShellThin, "QA_M30", .15), "Slab");
        string column = "", beam = "", wall = "", slab = "";
        WallCodeIs456(m, folder);
        Ok(m.FrameObj.AddByCoord(0, 0, 0, 0, 0, 4, ref column, "QA_COL"), "Column object");
        Ok(m.FrameObj.AddByCoord(0, 0, 4, L, 0, 4, ref beam, "QA_BM"), "Beam object");
        double[] wx = [0, L, L, 0], wy = [L, L, L, L], wz = [0, 0, 4, 4], sy = [0, 0, L, L], sz = [4, 4, 4, 4];
        Ok(m.AreaObj.AddByCoord(4, ref wx, ref wy, ref wz, ref wall, "QA_WL"), "Wall object");
        Ok(m.AreaObj.AddByCoord(4, ref wx, ref sy, ref sz, ref slab, "QA_SL"), "Slab object");
        // Column factor split between section and object: 0.7 = 0.875 x 0.8.
        double[] cs = [1, 1, 1, 1, .875, .875, 1, 1], co = [1, 1, 1, 1, .8, .8, 1, 1], bo = [1, 1, 1, .1, .35, .35, 1, 1], wo = [.7, .7, 1, 1, 1, 1, 1, 1, 1, 1], so = [.25, .25, .25, .3, .3, .3, 1, 1, 1, 1];
        Ok(m.PropFrame.SetModifiers("QA_COL", ref cs), "Column section factors"); Ok(m.FrameObj.SetModifiers(column, ref co), "Column factors");
        Ok(m.FrameObj.SetModifiers(beam, ref bo), "Beam factors"); Ok(m.AreaObj.SetModifiers(wall, ref wo), "Wall factors"); Ok(m.AreaObj.SetModifiers(slab, ref so), "Slab factors");
        Ok(m.Diaphragm.SetDiaphragm("QA_D", true), "Semi-rigid diaphragm"); Ok(m.AreaObj.SetDiaphragm(slab, "QA_D"), "Slab diaphragm");
        // A second wall, marked as a retaining wall by its group.
        string retaining = ""; double[] rx = [L, L, L, L], ry = [0, L, L, 0], ro = [.65, .65, 1, 1, 1, 1, 1, 1, 1, 1];
        Ok(m.AreaObj.AddByCoord(4, ref rx, ref ry, ref wz, ref retaining, "QA_WL"), "Retaining wall object"); Ok(m.AreaObj.SetModifiers(retaining, ref ro), "Retaining wall factors");
        Ok(m.GroupDef.SetGroup("QA_RET"), "Group"); Ok(m.AreaObj.SetGroupAssign(retaining, "QA_RET"), "Group member");
        foreach (var (p, type) in new[] { ("QA_EX", eLoadPatternType.Quake), ("QA_EY", eLoadPatternType.Quake), ("QA_WX", eLoadPatternType.Wind) }) Ok(m.LoadPatterns.Add(p, type, 0, true), "Pattern " + p);
        foreach (var (p, type) in new[] { ("EP", eLoadPatternType.Other), ("FTL", eLoadPatternType.Live), ("QA_T", eLoadPatternType.Other) }) Ok(m.LoadPatterns.Add(p, type, 0, true), "Pattern " + p);
        void Sum(string combo, params (string Part, double Factor)[] parts)
        {
            Ok(m.RespCombo.Add(combo, 0), "Combination " + combo);
            foreach (var (part, k) in parts) { var kind = part.StartsWith("QA_BASE") ? eCNameType.LoadCombo : eCNameType.LoadCase; Ok(m.RespCombo.SetCaseList(combo, ref kind, part, k), "Combination part " + part); }
        }
        Sum("QA_BASE", ("Dead", 1), ("Live", 1), ("EP", 1), ("FTL", 1)); Sum("QA_U1", ("QA_BASE", 1.5)); // a sum inside a sum
        Sum("QA_U2", ("QA_BASE", 1.2), ("QA_EX", 1.2)); Sum("QA_U3", ("Dead", .9), ("EP", 1.5), ("QA_WX", 1.5));

        // Tables take text by field name; values are typed here.
        void Table(string key, params Dictionary<string, string>[] rows)
        {
            int version = 0, n = 0; string[] all = [], labels = [], notes = [], units = []; bool[] can = [];
            Ok(m.DatabaseTables.GetAllFieldsInTable(key, ref version, ref n, ref all, ref labels, ref notes, ref units, ref can), "Fields of " + key);
            string[] fields = all.Where(f => rows.Any(r => r.ContainsKey(f))).ToArray();
            Expect(rows.SelectMany(r => r.Keys).All(fields.Contains), "ETABS knows the fields of " + key);
            EccentricityWriteForm.Import(m, key, new(version, fields, [], [], []), rows.Select(r => fields.Select(f => r.GetValueOrDefault(f, "")).ToArray()).ToArray());
        }
        Dictionary<string, string> Earthquake(string pattern, bool x, string z = "0.16") => new()
        {
            ["Name"] = pattern, ["IsAuto"] = "No", ["XDir"] = x ? "Yes" : "No", ["XDirPlusE"] = "No", ["XDirMinusE"] = "No", ["YDir"] = x ? "No" : "Yes", ["YDirPlusE"] = "No", ["YDirMinusE"] = "No",
            ["EccRatio"] = "0.05", ["TopStory"] = "Story2", ["BotStory"] = "Base", ["PeriodType"] = "User Defined", ["UserT"] = x ? "0.8" : "0.6", ["Z"] = z, ["SiteType"] = "II", ["I"] = "1.2", ["R"] = "5"
        };
        static Dictionary<string, string> Spectrum(string damping) => new() { ["Name"] = "QA_RS", ["Zone"] = "III", ["I"] = "1.2", ["SoilType"] = "II", ["R"] = "5", ["DampRatio"] = damping };
        Table(Auto, Earthquake("QA_EX", true), Earthquake("QA_EY", false));
        Table("Functions - Response Spectrum - IS1893 2016", Spectrum("0.05"));
        foreach (var (c, dir) in new[] { ("QA_SX", "U1"), ("QA_SZ", "U3") })
        {
            string[] d = [dir], fn = ["QA_RS"], axes = ["Global"]; double[] sf = [9.81], ang = [0];
            Ok(m.LoadCases.ResponseSpectrum.SetCase(c), "Spectrum case"); Ok(m.LoadCases.ResponseSpectrum.SetLoads(c, 1, ref d, ref fn, ref sf, ref axes, ref ang), "Spectrum load");
        }
        Table("Load Pattern Definitions - Auto Wind - Indian IS 875 2015", new Dictionary<string, string> { ["Name"] = "QA_WX", ["IsAuto"] = "No", ["Exposure"] = "Diaphragms", ["TopStory"] = "Story2", ["BotStory"] = "Base",
            ["Parapet"] = "No", ["CPWindward"] = "0.8", ["CPLeeward"] = "0.5", ["WindSpeed"] = "39", ["Terrain"] = "2", ["Importance"] = "1.00", ["RiskCoeff"] = "1", ["Topography"] = "1", ["Set"] = "1", ["WidthType"] = "Auto", ["Angle"] = "0" });
        Table("P-Delta Option Definition", new() { ["AutoMethod"] = "Iterative Based on Loads", ["RelConTol"] = "0.0001", ["LoadPattern"] = "Dead", ["ScaleFactor"] = "1.2" }, new() { ["LoadPattern"] = "Live", ["ScaleFactor"] = "0.5" }, new() { ["LoadPattern"] = "FTL", ["ScaleFactor"] = "0.5" });
        Table("Area Load Assignments - Temperature", new Dictionary<string, string> { ["UniqueName"] = slab, ["LoadPattern"] = "QA_T", ["TempType"] = "Temperature", ["TempChange"] = "25", ["TempGrad3"] = "0", ["IncludeJts"] = "No" });
        Table("Pier Label Definitions", new Dictionary<string, string> { ["Name"] = "QA_P", ["Color"] = "Blue" });
        Table("Area Assignments - Pier Labels", new Dictionary<string, string> { ["UniqueName"] = wall, ["PierName"] = "QA_P" });
        void Cover(string metres) => Table("Shear Wall Pier Design Overwrites - IS 456-2000", new Dictionary<string, string> { ["Story"] = "Story1", ["Pier"] = "QA_P", ["DoDesign"] = "Yes", ["SDGrade"] = "Program Determined", ["LLRF"] = "1", ["PierSecType"] = "Uniform Reinforcing Section",
            ["EndBar"] = "16", ["EdgeBar"] = "12", ["EdgeBarSpc"] = "0.2", ["ClearCover"] = metres, ["DesignCheck"] = "Program Determined" });
        Cover("0.03");
        Table("Analysis Options - Automatic Rectangular Mesh Options for Walls", new Dictionary<string, string> { ["MaxMeshSize"] = "1" });
        Table("Area Assignments - Wall Auto Mesh Options", [.. new[] { wall, retaining }.Select(w => new Dictionary<string, string> { ["UniqueName"] = w, ["MeshOption"] = "Auto Rectangular", ["Restraints"] = "Yes" })]);
        Ok(m.LoadCases.StaticNonlinearStaged.SetCase("QA_SEQ"), "Staged case");
        Ok(m.SetMergeTol(.001), "Merge tolerance");

        string file = Path.Combine(folder, "NOT_FOR_CONSTRUCTION_checklist.EDB"); SaveNew(m, file);
        AgreedSetup(new("Story2", 3, "", "None", "None", "None", true), new("Story1", 4, "", "M40", "M40", "M30", true)).Save(Setup.PathFor(file));
        string before = Setup.Hash(file);

        Dictionary<string, (string Model, string Result, string Note)> Run(string kind = "ULS")
        {
            using var form = Shown(new InputChecklistForm(m));
            Named<ComboBox>(form, "This model is").SelectedItem = kind; Press(form, "Check model");
            Expect(Status(form).StartsWith(kind + " model:"), Status(form));
            return GridOf(form, "grid").Rows.Cast<DataGridViewRow>().ToDictionary(r => $"{r.Cells["Item"].Value}", r => ($"{r.Cells["In the model"].Value}", $"{r.Cells["Result"].Value}", $"{r.Cells["Note"].Value}"));
        }
        foreach (var units in new[] { eUnits.kN_m_C, eUnits.N_mm_C, eUnits.kip_ft_F })
        {
            Ok(m.SetPresentUnits(units), "Units");
            var rows = Run();
            var wrong = Setup.Definitions.Where(Compared).Select(d => d.Description).Concat(["Story1", "Story2"])
                .Where(i => rows[i].Result != (ByHand.Contains(i) || i.EndsWith("SLS model") ? Check.NotChecked : Check.Pass)).ToArray();
            foreach (string i in wrong) Console.WriteLine($"   {i}: {rows[i]}");
            Expect(wrong.Length == 0, $"matching model shown in {units}: every readable item passes, the rest are NOT CHECKED");
            Expect(m.GetPresentUnits() == units, "units unchanged");
        }
        Ok(m.SetPresentUnits(eUnits.kN_m_C), "Units");
        Expect(Run("SLS")["Column bending, SLS model"].Result == Check.Fail, "ULS factors fail when the model is said to be the SLS one");
        int picked = 0; int[] kinds = []; string[] picks = [];
        Ok(m.FrameObj.SetSelected(beam, true), "Select the beam"); _ = Run();
        Ok(m.SelectObj.GetSelected(ref picked, ref kinds, ref picks), "Selection");
        Expect(picked == 1 && picks[0] == beam && !m.GetModelIsLocked() && Setup.Hash(file) == before, "selection, lock and model file unchanged");

        // Faults made in ETABS itself.
        co = [1, 1, 1, 1, .8, 1, 1, 1];
        Ok(m.FrameObj.SetModifiers(column, ref co), "Fault: column I33"); Ok(m.AreaObj.SetMaterialOverwrite(slab, "QA_M40"), "Fault: slab concrete");
        Ok(m.PropFrame.SetRebarBeam("QA_BM", "QA_415", "QA_415", .06, .05, 0, 0, 0, 0), "Fault: beam bars"); bool semi = true;
        _ = m.Diaphragm.SetDiaphragm("QA_D", false); // changes an existing diaphragm but returns 1, so read it back
        Ok(m.Diaphragm.GetDiaphragm("QA_D", ref semi), "Read diaphragm"); Expect(!semi, "Fault: rigid diaphragm");
       
        Ok(m.SetMergeTol(.01), "Fault: merge tolerance");
        Table(Auto, Earthquake("QA_EX", true), Earthquake("QA_EY", false, "0.24"));
        Table("Functions - Response Spectrum - IS1893 2016", Spectrum("0.02"));
        Table("P-Delta Option Definition", new Dictionary<string, string> { ["AutoMethod"] = "Non-iterative Based on Mass" });
        Ok(m.Story.SetHeight("Story2", 3.5), "Fault: storey height"); Cover("0.025");
        Table("Area Load Assignments - Temperature", new Dictionary<string, string> { ["UniqueName"] = slab, ["LoadPattern"] = "QA_T", ["TempType"] = "Temperature", ["TempChange"] = "20", ["TempGrad3"] = "0", ["IncludeJts"] = "No" });
        ro[1] = 1; Ok(m.AreaObj.SetModifiers(retaining, ref ro), "Fault: retaining wall factor");
        var part = eCNameType.LoadCase; Ok(m.RespCombo.SetCaseList("QA_U3", ref part, "EP", 1), "Fault: earth pressure factor"); Ok(m.RespCombo.SetCaseList("QA_U3", ref part, "FTL", 1.05), "Fault: fire tender factor");
        var faults = Run();
        foreach (string i in new[] { "Column bending, ULS model", "Story1", "Steel for main bars", "Beam cover, to centre of bar", "Floor diaphragms", "Merge tolerance", "Damping", "Seismic zone", "P-Delta", "Story2", "Building height used for the period", "Temperature change", "Wall cover, to face of bar", "Retaining wall, ULS model", "Earth pressure in ULS combinations", "Fire tender factor in ULS combinations" })
            Expect(faults[i].Result == Check.Fail, $"fault found, {i}: {faults[i].Model}. {faults[i].Note}");
        foreach (string i in new[] { "Beam bending, ULS model", "Column cover", "Soil type", "Basic wind speed", "Wall auto-mesh size" })
            Expect(faults[i].Result == Check.Pass, "untouched item still passes: " + i);
    }

    /// <summary>ETABS 24 ignores a wall design code imported by table without an error; its text file carries it.</summary>
    private static void WallCodeIs456(cSapModel m, string folder)
    {
        string text = Path.Combine(folder, "NOT_FOR_CONSTRUCTION_code.e2k"), saved = Path.Combine(folder, "NOT_FOR_CONSTRUCTION_start.EDB"); SaveNew(m, saved);
        var lines = File.ReadAllLines(Path.ChangeExtension(saved, ".$et")).ToList(); int at = lines.FindIndex(l => l.TrimStart().StartsWith("WALLPREFERENCE")); Expect(at > 0, "wall design code found in the text file");
        lines.RemoveAll(l => l.TrimStart().StartsWith("WALLPREFERENCE"));
        lines.Insert(at, "  WALLPREFERENCE  CODE \"IS 456:2000\"  THDESIGN \"ENVELOPES-ALL\"  "); File.WriteAllLines(text, lines);
        Ok(m.File.OpenFile(text), "Open text file"); Ok(m.SetPresentUnits(eUnits.kN_m_C), "Units");
    }
}
