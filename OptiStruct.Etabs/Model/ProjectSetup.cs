using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CSiNET8PluginExample1;

/// <summary>
/// Project data, design basis and modelling rules agreed before modelling starts. Saved as one file beside the model;
/// later checklists compare the model with it. Nothing here is written to ETABS.
/// </summary>
internal sealed class ProjectSetup
{
    internal const string Extension = ".setup.json", Open = "Open", Closed = "Closed", NotNeeded = "Not needed", Other = "Other (see note)";
    internal static readonly string[] Statuses = [Open, Closed, NotNeeded];
    internal static readonly string[] Grades = ["", "None", .. Enumerable.Range(4, 13).Select(i => $"M{i * 5}")];

    /// <summary>Kind: text, number (above zero), factor (above zero, at most 1) or a fixed list of choices.</summary>
    internal sealed record Definition(string Ref, string Section, string Description, string Unit, string ActionBy, string Kind, string[] Choices, string Start);
    internal sealed record Item(string Ref, string Value, string ActionBy, string Status, string Note);
    internal sealed record Floor(string Name, double HeightM, string SpecialLoading, string ColumnGrade, string WallGrade, string SlabGrade, bool Confirmed);

    public int Version { get; init; } = 1;
    public Item[] Items { get; init; } = [];
    public Floor[] Floors { get; init; } = [];

    internal const string DeltaIs16700 = "1.2 dead + 0.5 live (IS 16700 7.2 d)";
    /// <summary>Approximate period in seconds from height h and base dimension d in metres: IS 1893 (Part 1):2016 7.6.2 a and c, IS 16700:2023 6.3.4.</summary>
    internal static readonly (string Name, Func<double, double, double> Seconds)[] PeriodRules =
    [
        ("0.075 h^0.75, concrete frame (IS 1893)", (h, _) => .075 * Math.Pow(h, .75)), ("0.080 h^0.75, composite frame (IS 1893)", (h, _) => .08 * Math.Pow(h, .75)),
        ("0.085 h^0.75, steel frame (IS 1893)", (h, _) => .085 * Math.Pow(h, .75)), ("0.09 h / √d, other buildings (IS 1893)", (h, d) => .09 * h / Math.Sqrt(d)),
        ("0.0644 h^0.9, concrete frame of 50 m and more (IS 16700)", (h, _) => .0644 * Math.Pow(h, .9)), ("0.0672 h^0.75, other concrete building of 50 m and more (IS 16700)", (h, _) => .0672 * Math.Pow(h, .75))
    ];
    internal static readonly string[] TallSystems = ["Moment frame", "Structural wall, well distributed", "Structural wall + moment frame", "Structural wall + perimeter frame", "Structural wall + framed tube"];
    /// <summary>Requirements of IS 16700:2023 that a model cannot show. "Yes" always means that the requirement is met. Skip: from height in m and zone, why it is not needed, or null.</summary>
    internal sealed record Question(string Clause, string Text, Func<double, string, string?>? Skip = null);
    private static string? Above150(double h, string zone) => h > 150 ? null : "Asked only above 150 m.";
    private static string? HighZones(double h, string zone) => zone is "IV" or "V" ? null : "Asked only in zones IV and V.";
    internal static readonly Question[] Questions =
    [
        new("1.2", "Site is more than 10 km from a seismogenic fault"),
        new("1.3", "No more than 20 000 people in the building"),
        new("5.3 b", "Lateral strength of every storey at least 90 % of the storey above"),
        new("5.6.1", "Floors cast in place, or precast with 75 mm reinforced topping (50 mm in zone II)"),
        new("5.6.2.1", "No opening along a floor edge, or the edge members are checked for it"),
        new("5.6.2.2", "Openings no more than 30 % of the area of any floor"),
        new("5.6.2.3", "Floors at least 5 m wide at every section, less openings, where there is no edge beam"),
        new("5.6.3", "Floor frequency at least 3 Hz, or shown to be acceptable"),
        new("5.7.2.3", "Bars of 20 mm and more in lateral columns and walls joined by couplers (IS 16172), not laps"),
        new("5.8.2", "Key elements identified, and the members next to them designed for the other load path"),
        new("6.2.2.4", "Damping used for wind no more than 2 %"),
        new("6.3.2", "Site-specific spectrum considered, and used where it is higher", (_, zone) => zone == "V" ? null : "Asked only in zone V."),
        new("7.4", "Long-term vertical and sideways movements analysed", (h, _) => h > 100 ? null : "Asked above 150 m, and above 100 m where the mass is not symmetric."),
        new("7.4.5", "Total shrinkage strain no more than 0.04 %"),
        new("8.1.2", "Staircases built into the frame are modelled, enclosed by walls or on a sliding joint"),
        new("8.1.3.2.1", "Podium: backstay checked with the upper and lower stiffness of Table 6"),
        new("8.1.3.3.1 a", "Podium: direct and backstay load paths both analysed, with the stiffness of foundation, soil, floors and basement walls (a, c and d)"),
        new("8.1.3.3.1 b", "Podium: backstay floors modelled as flexible, with their large openings"),
        new("8.1.3.3.1 e", "Podium: collectors provided from the tower walls into the backstay floors"),
        new("8.1.3.3.1 h", "Podium: backstay floors at least 150 mm thick, with 0.25 % steel each way in two layers"),
        new("8.1.3.3.2", "Podium: walls detailed for hinges at the backstay floor, and edge columns confined above and below it"),
        new("8.1.3.3.3", "Towers on one podium: designed for the worse of separate and joined models"),
        new("8.3", "At least two plane frames of three bays or more in each direction that relies on frames"),
        new("8.4.3", "Lateral frames and walls not stopped on weaker members in the lower storeys", HighZones),
        new("8.5.2", "Wall openings modelled unless smaller than 800 mm and a third of the wall, with bars of 12 mm or more on all four sides"),
        new("8.5.4", "No gravity beam, column or wall supported on a coupling beam"),
        new("8.5.11", "Main steel of coupling beams, top and bottom each, no more than Table 7 (0.6, 1.2 or 1.5 %)"),
        new("8.5.13 a", "Walls continuous to the base", HighZones),
        new("8.5.13 b", "Vertical steel in walls at least 0.4 %", HighZones),
        new("8.5.13 c", "Horizontal steel in walls at least 0.25 %", HighZones),
        new("8.5.13 d", "Wall steel in two layers each way", HighZones),
        new("8.5.13 e", "Walls anchored in the basement or foundation, not on slabs or beams", HighZones),
        new("8.6.1", "Flat slab building: walls carry all lateral load"),
        new("8.7.1", "Tube in tube: plan regular and centred, length no more than twice the width"),
        new("9.2", "Safety against overturning and sliding at least 1.5, with wind and with 2.5 times the design earthquake"),
        new("9.3", "Soil investigation covers liquefaction, soil springs and subgrade modulus"),
        new("9.5", "Podium and basement roof slabs carry the tower shear to the foundation"),
        new("9.6", "No expansion joint in the basement, or one detailed to be watertight"),
        new("9.7.1", "Raft designed with soil springs by zone"),
        new("9.7.1", "Raft: soil-structure interaction study with actual column loads", Above150),
        new("9.7.2", "Piled raft: soil-structure interaction study with dead, live, wind and earthquake loads"),
        new("11.1", "Accelerometers planned", (h, zone) => zone == "V" || h > 150 && zone is "III" or "IV" ? null : "Asked in zone V, and above 150 m in zones III and IV."),
        new("11.3.1", "Settlement markers planned at raft level"),
        new("11.3.2", "At least five pressure pads planned below the raft, or strain gauges on piles")
    ];
    internal static readonly Definition[] Definitions = Define().ToArray();

    private static IEnumerable<Definition> Define()
    {
        string section = "", letter = ""; int n = 0;
        void Section(string l, string title) { letter = l; section = title; n = 0; }
        Definition Text(string text, string by, string unit = "", string start = "") => new($"{letter}{++n}", section, text, unit, by, "text", [], start);
        Definition Number(string text, string unit, string by = "Structural", string start = "") => new($"{letter}{++n}", section, text, unit, by, "number", [], start);
        Definition Factor(string text, string start = "") => new($"{letter}{++n}", section, text, "x gross", "Structural", "factor", [], start);
        Definition Pick(string text, string by, string[] choices, string start = "") => new($"{letter}{++n}", section, text, "", by, "choice", choices, start);
        string[] yesNo = ["Yes", "No"], grades = Grades[2..];

        Section("P", "Project");
        yield return Text("Project name", "Structural");
        yield return Text("Project number", "Structural");
        yield return Text("Block, tower or phase", "Structural");
        yield return Text("Location", "Architect");
        yield return Text("Model revision", "Structural");
        yield return Text("Prepared by", "Structural");
        yield return Text("Reviewed by", "Structural");

        Section("A", "Site and soil");
        yield return Text("Latest survey or contour plan", "Architect");
        yield return Text("Existing ground level against building datum (0,0)", "Architect");
        yield return Text("Site coordinates", "Architect");
        yield return Text("Geotechnical report, borehole layout and execution levels", "Owner");
        yield return Text("Wells, pits and existing structures at or near the site", "Owner");
        yield return Text("Excavation and shoring strategy", "Structural");
        yield return Text("Dewatering system", "Structural");
        yield return Text("Expansion joints or shrinkage strips", "Structural");
        yield return Text("Boundary wall: filled up or firm ground", "Structural");

        Section("B", "Building brief");
        yield return Text("Floor area ratio", "Architect");
        yield return Text("Phasing of excavation and construction", "Owner");
        yield return Text("Future floors to allow for in foundations and columns", "Owner");
        yield return Text("Building perspective views", "Architect");
        yield return Text("Framing system, superstructure", "Structural");
        yield return Text("Framing system, substructure", "Structural");
        yield return Text("Masonry unit", "Architect");
        yield return Text("Formwork type", "Owner");
        yield return Text("Fire tender: vehicle load", "Architect", "t");
        yield return Text("Landscape loading", "Architect");
        yield return Text("Fire rating", "Architect");
        yield return Text("Peripheral beam depth, to suit lintel", "Architect", "mm");

        Section("C", "Levels and grades");
        yield return Text("Lift pit depths", "Architect", "mm");
        yield return Text("Sump depths and plan area", "Architect");
        yield return Text("Margin, top of footing to basement finished level", "Architect", "mm");
        yield return Text("Sunk in kitchens", "Architect", "mm");
        yield return Text("Sunk in balconies", "Architect", "mm");
        yield return Text("Retaining wall thickness reduction: sloped or stepped", "Architect");
        yield return Text("Detailed drawings for treatment plant area", "Architect");
        yield return Text("Sunk in toilets", "Architect", "mm");
        yield return Text("Sunk in corridors", "Architect", "mm");
        yield return Text("Reinforcement steel grade agreed with owner", "Owner");
        yield return Pick("Minimum concrete grade", "Owner", grades);
        yield return Pick("Maximum concrete grade", "Owner", grades);

        Section("D", "Design basis");
        yield return Number("Building height used for the period", "m");
        yield return Pick("Seismic zone", "Structural", ["II", "III", "IV", "V"]);
        yield return Pick("Soil type", "Structural", ["I (hard)", "II (medium)", "III (soft)"]);
        yield return Pick("Importance factor I", "Structural", ["1.0", "1.2", "1.5"]);
        yield return Number("Response reduction factor R", "");
        yield return Text("Period formula", "Structural");
        yield return Number("Period used, X", "s");
        yield return Number("Period used, Y", "s");
        yield return Number("Damping", "%");
        yield return Pick("Vertical earthquake applied", "Structural", yesNo);
        yield return Number("Basic wind speed", "m/s");
        yield return Pick("P-Delta", "Structural", ["Based on loads", "Based on mass", "None"]);
        yield return Number("Temperature change", "°C");
        yield return Pick("Staged construction analysed", "Structural", yesNo);

        // Starting values come from the codes where a code gives one, else from common office practice. They stay Open until someone confirms them.
        // Factors of gross: IS 16700:2023 Table 5 (serviceability and strength design).
        Section("E", "Modelling rules");
        yield return Number("Merge tolerance", "mm", start: "1");
        yield return Pick("Floor diaphragms", "Structural", ["Semi-rigid", "Rigid"], "Semi-rigid");
        yield return Number("Wall auto-mesh size", "m", start: "1");
        yield return Pick("Steel for main bars", "Structural", ["Fe 500", "Fe 500D", "Fe 550", "Fe 550D"]);
        yield return Pick("Steel for shear bars", "Structural", ["Fe 415", "Fe 500", "Fe 500D", "Fe 550", "Fe 550D"], "Fe 415");
        yield return Number("Beam cover, to centre of bar", "mm", start: "60");
        yield return Number("Column cover", "mm", start: "40");
        yield return Number("Wall cover, to face of bar", "mm", start: "30");
        yield return Factor("Column bending, ULS model", "0.7");
        yield return Factor("Column bending, SLS model", "0.9");
        yield return Factor("Wall in-plane, ULS model", "0.7");
        yield return Factor("Wall in-plane, SLS model", "0.9");
        yield return Factor("Beam bending, ULS model", "0.35");
        yield return Factor("Beam bending, SLS model", "0.7");
        yield return Factor("Slab in-plane, ULS model", "1");
        yield return Factor("Slab in-plane, SLS model", "1");
        yield return Factor("Slab bending, ULS model", "0.25");
        yield return Factor("Slab bending, SLS model", "0.35");
        yield return Factor("Retaining wall, ULS model", "0.7");
        yield return Factor("Retaining wall, SLS model", "0.9");

        Section("F", "Load decisions");
        // Earth pressure is a characteristic load (IS 456 19.6 c) and Table 18 gives no load a collapse factor of 1.0 in these combinations.
        yield return Pick("Earth pressure in ULS combinations", "Structural", ["1.0", "Factored with the combination", Other], "Factored with the combination");
        // An imposed load: 1.5 (IS 456 Table 18). IS 875-2 3.2.1.1 allows no reduction for garages.
        yield return Pick("Fire tender factor in ULS combinations", "Structural", ["0.9 and 1.05", "1.5", Other], "1.5");
        // IS 456 41.1: torsion may be left out where it is not needed for equilibrium, if its stiffness is neglected in the analysis.
        yield return Factor("Beam torsion, ULS model", "0.01");
        yield return Pick("Loads in P-Delta", "Structural", ["Gravity with self-weight", DeltaIs16700, Other], DeltaIs16700);

        // Added after version 1 was published. Older files get these as open items when they are read.
        Section("G", "Output limits");
        yield return Number("Gravity deflection limit", "mm", start: "20");   // IS 456 23.2 b, whatever the span
        yield return Number("Terrace movement limit in earthquake: height divided by", "", start: "250");   // storey limit of IS 1893 7.11.1.1 at every storey
        yield return Number("Terrace movement limit in wind: height divided by", "", start: "500");   // IS 456 20.5, IS 16700 5.4.1
        yield return Number("Lowest expected gravity load on the floors", "kN/m²");
        yield return Number("Highest expected gravity load on the floors", "kN/m²");

        Section("H", "Geotechnical report");
        yield return Text("Boreholes: number, spacing and layout (IS 1892)", "Owner");
        yield return Text("Strata met", "Owner");
        yield return Number("Water table, highest expected depth below ground", "m", "Owner");
        yield return Number("Corrected N, weighted average of the top 30 m", "", "Owner");
        yield return Pick("Liquefaction expected", "Owner", yesNo);
        yield return Pick("Foundation type", "Structural", ["Raft", "Piled raft", "Piles", "Isolated or strip footings"]);
        yield return Pick("Foundation on hard rock", "Structural", yesNo);
        yield return Number("Foundation depth below ground, without pile length", "m");
        yield return Number("Net allowable bearing pressure", "kN/m²", "Owner");
        yield return Pick("Bearing pressure governed by", "Owner", ["Shear", "Settlement"]);
        yield return Number("Largest calculated settlement under gravity", "mm");
        yield return Number("Angular distortion: 1 divided by", "");
        yield return Text("Modulus of subgrade reaction, by zone", "Owner");
        yield return Number("Angle of friction for retaining walls", "°", "Owner");
        yield return Text("Pile capacity and initial load tests", "Owner");
        yield return Text("Sulphate, chloride and pH of soil and ground water", "Owner");
        // At the end, so the numbers of the items above stay as they are in saved files.
        yield return Pick("Soil at founding level", "Owner", ["Sand or hard clay", "Plastic clay"]);
        yield return Number("Boreholes at this building", "", "Owner");
        yield return Number("Least borehole depth below founding level, or below pile tips", "m", "Owner");
        yield return Number("Width of the raft, or of the largest footing", "m");
        yield return Number("Largest pile diameter", "mm");

        Section("J", "Names and rules for the checks");
        yield return Pick("Period rule", "Structural", [.. PeriodRules.Select(r => r.Name), Other]);
        yield return Number("Base dimension along X", "m");
        yield return Number("Base dimension along Y", "m");
        yield return Text("Earth pressure load patterns, separated by commas", "Structural", start: "EP");
        yield return Text("Fire tender load patterns, separated by commas", "Structural", start: "FTL");
        yield return Text("ETABS group that holds the retaining walls", "Structural");

        Section("K", "IS 16700 and IS 13920");
        yield return Pick("Structural system (IS 16700 Tables 1 and 2)", "Structural", TallSystems);
        yield return Number("Tower plan above the podium, longer side", "m", "Architect");
        yield return Number("Tower plan above the podium, shorter side", "m", "Architect");
        yield return Pick("Plan, elevation and surroundings simple enough to do without a wind tunnel", "Structural", yesNo);
        yield return Pick("Wind tunnel study done", "Structural", yesNo);
        yield return Pick("Tunnel study: design base shear at least 70 % of IS 875 (Part 3)", "Structural", yesNo);
        yield return Pick("Tunnel study: twisting velocity below 0.003 rad/s in the 10-year wind", "Structural", yesNo);
        yield return Pick("Building use for the acceleration limit", "Architect", ["Residential", "Mercantile"]);
        yield return Number("Largest combined acceleration in the 10-year wind", "m/s²");
        yield return Pick("Concrete above M70 tested for a crushing strain of 0.002", "Structural", yesNo);
        yield return Number("Largest main bar in beams that meet columns", "mm");
        yield return Pick("Coupled shear walls in the building", "Structural", yesNo);
        foreach (var q in Questions) yield return Pick(q.Text, "Structural", yesNo);
    }

    internal static ProjectSetup New() => new() { Items = Definitions.Select(d => new Item(d.Ref, d.Start, d.ActionBy, Open, "")).ToArray() };

    /// <summary>Why the item cannot have this status, or null.</summary>
    internal static string? Problem(Item item)
    {
        var d = Definitions.Single(x => x.Ref == item.Ref);
        if (d.Kind == "choice" && item.Value != "" && !d.Choices.Contains(item.Value)) return $"{item.Ref}: '{item.Value}' is not one of the choices.";
        if (!Statuses.Contains(item.Status)) return $"{item.Ref}: unknown status '{item.Status}'.";
        if (item.Status == NotNeeded) return item.Note.Trim() == "" ? $"{item.Ref}: say in the note why it is not needed." : null;
        if (item.Status == Open) return null;
        if (item.Value.Trim() == "") return $"{item.Ref}: enter a value before closing.";
        if (item.Value == Other && item.Note.Trim() == "") return $"{item.Ref}: explain the choice in the note before closing.";
        if (d.Kind is "number" or "factor" && !(Parse(item.Value) is double v && v > 0 && (d.Kind == "number" || v <= 1)))
            return $"{item.Ref}: enter a number above 0{(d.Kind == "factor" ? " and not above 1" : "")}, with a decimal point.";
        return null;
    }

    internal static string? Problem(Floor f) =>
        f.Name.Trim() == "" ? "Every floor needs a name." :
        !(double.IsFinite(f.HeightM) && f.HeightM > 0) ? $"{f.Name}: enter a storey height above 0." :
        new[] { f.ColumnGrade, f.WallGrade, f.SlabGrade }.Any(g => !Grades.Contains(g)) ? $"{f.Name}: unknown concrete grade." :
        f.Confirmed && new[] { f.ColumnGrade, f.WallGrade, f.SlabGrade }.Contains("") ? $"{f.Name}: enter all three grades before confirming." : null;

    internal static double? Parse(string text) =>
        double.TryParse(text, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out double v) && double.IsFinite(v) ? v : null;

    internal void Validate()
    {
        void Need(bool ok, string why) { if (!ok) throw new InvalidDataException(why); }
        Need(Version == 1, $"This setup file is version {Version}. This plugin reads version 1.");
        Need(Items != null && Floors != null && Items.All(i => i != null && i.Ref != null && i.Value != null && i.ActionBy != null && i.Status != null && i.Note != null) &&
            Floors.All(f => f != null && f.Name != null && f.SpecialLoading != null && f.ColumnGrade != null && f.WallGrade != null && f.SlabGrade != null), "The setup file has missing fields.");
        Need(Items!.Select(i => i.Ref).SequenceEqual(Definitions.Select(d => d.Ref)), "The setup file does not hold the expected list of items.");
        foreach (string? why in Items!.Select(Problem).Concat(Floors!.Select(Problem))) Need(why == null, why!);
        Need(Floors!.Select(f => f.Name.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() == Floors!.Length, "Two floors have the same name.");
    }

    /// <summary>Floors as ETABS has them, top first, keeping what was entered. A changed height needs confirming again.</summary>
    internal static (Floor[] Floors, Floor[] Dropped) Merge(IEnumerable<Floor> entered, IEnumerable<(string Name, double HeightM)> model)
    {
        var old = entered.ToDictionary(f => f.Name.Trim(), StringComparer.OrdinalIgnoreCase);
        var floors = model.Select(m => !old.Remove(m.Name.Trim(), out var f) ? new Floor(m.Name, m.HeightM, "", "", "", "", false) :
            f with { Name = m.Name, HeightM = m.HeightM, Confirmed = f.Confirmed && Math.Abs(f.HeightM - m.HeightM) < .0005 }).ToArray();
        return (floors, old.Values.ToArray());
    }

    // ---------- file ----------
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };

    internal static string PathFor(string modelFile) => Path.ChangeExtension(modelFile, null) + Extension;

    /// <summary>The model's own setup file, else the only one in its folder, so ULS and SLS models can share one.</summary>
    internal static string? Find(string modelFile)
    {
        if (!Path.IsPathFullyQualified(modelFile)) return null;
        if (File.Exists(PathFor(modelFile))) return PathFor(modelFile);
        string? folder = Path.GetDirectoryName(modelFile);
        var files = Directory.Exists(folder) ? Directory.GetFiles(folder, "*" + Extension) : [];
        return files.Length == 1 ? files[0] : null;
    }

    internal static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    internal static (ProjectSetup Setup, string Hash) Load(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        ProjectSetup setup;
        try { setup = JsonSerializer.Deserialize<ProjectSetup>(bytes, Json) ?? throw new InvalidDataException("The setup file is empty."); }
        catch (JsonException ex) { throw new InvalidDataException("This is not a readable setup file. " + ex.Message, ex); }
        // Sections G to K came later. A file without them gets those items as open; anything else missing is an error.
        if (setup.Items != null && setup.Items.All(i => i?.Ref != null) && setup.Items.Select(i => i.Ref).SequenceEqual(Definitions.Select(d => d.Ref).Where(r => r[0] < 'G' || r[0] == 'P' || setup.Items.Any(i => i.Ref == r))))
            setup = new() { Version = setup.Version, Items = New().Items.Select(n => setup.Items.FirstOrDefault(i => i.Ref == n.Ref) ?? n).ToArray(), Floors = setup.Floors };
        setup.Validate();
        return (setup, Convert.ToHexString(SHA256.HashData(bytes)));
    }

    /// <summary>Writes a temporary file first, so a failed save leaves the old file whole. Returns the hash of the saved file.</summary>
    internal string Save(string path)
    {
        Validate();
        string temp = path + ".tmp";
        File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(this, Json));
        File.Move(temp, path, true);
        return Load(path).Hash;
    }
}
