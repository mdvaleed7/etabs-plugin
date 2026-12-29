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

        // Starting values are a common office basis. They stay Open until someone confirms them.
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
        yield return Factor("Slab in-plane, ULS model", "0.25");
        yield return Factor("Slab in-plane, SLS model", "0.35");
        yield return Factor("Slab bending, ULS model");
        yield return Factor("Slab bending, SLS model");
        yield return Factor("Retaining wall, ULS model", "0.7");
        yield return Factor("Retaining wall, SLS model");

        Section("F", "Load decisions");
        yield return Pick("Earth pressure in ULS combinations", "Structural", ["1.0", "Factored with the combination", Other]);
        yield return Pick("Fire tender factor in ULS combinations", "Structural", ["0.9 and 1.05", "1.5", Other]);
        yield return Factor("Beam torsion, ULS model");
        yield return Pick("Loads in P-Delta", "Structural", ["Gravity with self-weight", Other]);

        // Added after version 1 was published. Older files get these as open items when they are read.
        Section("G", "Output limits");
        yield return Number("Gravity deflection limit", "mm");
        yield return Number("Terrace movement limit in earthquake: height divided by", "");
        yield return Number("Terrace movement limit in wind: height divided by", "");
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
        var older = Definitions.Where(d => d.Ref[0] != 'G').Select(d => d.Ref);
        if (setup.Items != null && setup.Items.Select(i => i?.Ref).SequenceEqual(older)) setup = new() { Version = setup.Version, Items = [.. setup.Items, .. New().Items.Where(i => i.Ref[0] == 'G')], Floors = setup.Floors };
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
