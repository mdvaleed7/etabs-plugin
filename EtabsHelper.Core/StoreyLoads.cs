using System.Data;
using System.Globalization;

namespace CSiNET8PluginExample1;

internal static partial class AnalysisTables
{
    internal static string Required(DataRow row, string key) =>
        row[key].ToString()!.Trim() is { Length: > 0 } value ? value :
            throw new InvalidDataException($"Empty {key} in {row.Table.TableName}.");

    internal static double Value(DataRow row, string key)
    {
        string value = Required(row, key);
        if ((double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double n) ||
            double.TryParse(value, NumberStyles.Float, CultureInfo.CurrentCulture, out n)) && double.IsFinite(n))
            return n;
        throw new InvalidDataException($"Invalid {key} in {row.Table.TableName}: {value}.");
    }
}

internal static partial class GravityInventory
{
    internal sealed record Floor(string Name, double ElevationM, double AreaM2, string Note);
    internal sealed record PatternTerm(string Pattern,string Kind,double Factor,double SelfWeightMultiplier);
    internal sealed record Case(string Name, string Kind, string Terms, params string[] Patterns)
    {
        internal PatternTerm[] ReviewedTerms {get;init;}=[];
        public override string ToString() => $"{Name} [{Kind}]   {Terms}";
    }

    internal static HashSet<string> DefaultCases(IEnumerable<Case> cases)
    {
        var selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in cases.OrderBy(c => c.Patterns.Length))
        {
            if (c.Kind is not ("Dead" or "Live" or "Mixed")||c.Patterns.Length==0||
                c.Patterns.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=c.Patterns.Length||used.Overlaps(c.Patterns)||
                (c.ReviewedTerms.Length>0&&c.ReviewedTerms.Any(t=>t.Factor!=1||t.SelfWeightMultiplier<0||!double.IsFinite(t.SelfWeightMultiplier)))) continue;
            double currentSelfWeight=cases.Where(x=>selected.Contains(x.Name)).SelectMany(x=>x.ReviewedTerms).Sum(t=>t.SelfWeightMultiplier);
            if(currentSelfWeight+c.ReviewedTerms.Sum(t=>t.SelfWeightMultiplier)>1+1e-9)continue;
            selected.Add(c.Name);
            used.UnionWith(c.Patterns);
        }
        return selected;
    }

    internal static string CompareBase(double loadKN, double reactionKN)
    {
        if (!double.IsFinite(loadKN) || !double.IsFinite(reactionKN))
            throw new InvalidDataException("Invalid base comparison.");
        double difference = loadKN - reactionKN;
        string review = Math.Abs(difference) > Math.Max(1, .005 * Math.Abs(reactionKN)) ? "Review discrepancy. " : "";
        return $"{review}sum signed weight {loadKN:G8} kN, upward FZ {reactionKN:G8} kN, difference {difference:G6} kN.";
    }

    internal static void ValidateReviewedSelection(Case[] cases)
    {
        if(cases.Length==0||cases.Select(c=>c.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=cases.Length||cases.Any(c=>c.Kind is not ("Dead" or "Live" or "Mixed")||c.ReviewedTerms.Length==0||
            c.ReviewedTerms.Length!=c.Patterns.Length||
            !c.ReviewedTerms.Select(t=>t.Pattern).SequenceEqual(c.Patterns,StringComparer.OrdinalIgnoreCase)||
            c.ReviewedTerms.Any(t=>string.IsNullOrWhiteSpace(t.Pattern)||t.Kind is not ("Dead" or "SuperDead" or "Live" or "ReduceLive" or "Rooflive" or "PatternLive")||
                t.Factor!=1||!double.IsFinite(t.SelfWeightMultiplier)||t.SelfWeightMultiplier<0)))
            throw new InvalidDataException("Only reviewed unit-factor positive linear gravity pattern cases may be aggregated; factored/signed cases require a separate study.");
        foreach(var c in cases){
            bool dead=c.ReviewedTerms.Any(t=>t.Kind is "Dead" or "SuperDead");
            bool live=c.ReviewedTerms.Any(t=>t.Kind is "Live" or "ReduceLive" or "Rooflive" or "PatternLive");
            if(c.Kind!=(dead&&live?"Mixed":dead?"Dead":live?"Live":"Other"))throw new InvalidDataException("Gravity kind conflicts with actual pattern classification: "+c.Name);
        }
        if(cases.SelectMany(c=>c.Patterns).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=cases.Sum(c=>c.Patterns.Length))
            throw new InvalidDataException("Duplicate/overlapping selected gravity patterns. No equivalent load calculated.");
        if(cases.SelectMany(c=>c.ReviewedTerms).Sum(t=>t.SelfWeightMultiplier)>1+1e-9)
            throw new InvalidDataException("Selected patterns count native self-weight more than once.");
    }

    internal static void RequireSignedBaseBalance(Floor[] floors,Case[] cases,IReadOnlyDictionary<(string Case,string Story),double> bottomKN,
        IReadOnlyDictionary<string,double> baseUpKN)
    {
        if(floors.Length==0||baseUpKN.Count!=cases.Length||bottomKN.Count!=floors.Length*cases.Length)throw new InvalidDataException("Incomplete signed base reaction roster.");
        var lowest=floors.MinBy(f=>f.ElevationM)!;
        foreach(var c in cases){
            if(!bottomKN.TryGetValue((c.Name,lowest.Name),out var p)||!baseUpKN.TryGetValue(c.Name,out var fz)||
                !double.IsFinite(p)||!double.IsFinite(fz))throw new InvalidDataException("Missing signed lowest cut/base reaction for "+c.Name+".");
            var down=-p;
            if(Math.Abs(down-fz)>Math.Max(1,.005*Math.Max(Math.Abs(down),Math.Abs(fz)))||Math.Sign(down)!=Math.Sign(fz)&&Math.Max(Math.Abs(down),Math.Abs(fz))>1e-6)
                throw new InvalidDataException("Signed per-case base imbalance for "+c.Name+": "+CompareBase(down,fz));
        }
    }

    internal static Dictionary<string, double> ReadAreas(DataTable table)
    {
        string unit = (table.Columns["FloorArea"]?.ExtendedProperties["unit"] as string ?? "")
            .Trim().ToLowerInvariant().Replace("²", "2").Replace("^", "");
        double scale = unit switch
        {
            "m2" => 1, "cm2" => .0001, "mm2" => .000001,
            "ft2" => .3048 * .3048, "in2" => .0254 * .0254,
            _ => throw new InvalidDataException($"Unconfirmed FloorArea unit '{unit}'.")
        };
        var result = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (DataRow row in table.Rows)
        {
            if (!AnalysisTables.Required(row, "ObjectType").Contains("Floor", StringComparison.OrdinalIgnoreCase)
                || string.IsNullOrWhiteSpace(row["FloorArea"].ToString())) continue;
            string story = AnalysisTables.Required(row, "Story");
            double area = AnalysisTables.Value(row, "FloorArea") * scale;
            if (area < 0) throw new InvalidDataException($"Negative floor area at {story}.");
            result[story] = Math.Max(area, result.GetValueOrDefault(story));
        }
        return result;
    }

    internal static DataTable Calculate(Floor[] floors, Case[] cases,
        IReadOnlyDictionary<(string Case, string Story), double> bottomKN, double gamma, bool showEmpty)
    {
        if (cases.Length == 0 || floors.Length == 0 || gamma is < 1 or > 100 || !double.IsFinite(gamma))
            throw new ArgumentException("Choose gravity cases, storeys and a concrete weight of 1–100 kN/m³.");
        if (cases.Any(c => c.Kind is not ("Dead" or "Live" or "Mixed")) ||
            cases.DistinctBy(c => c.Name, StringComparer.OrdinalIgnoreCase).Count() != cases.Length)
            throw new ArgumentException("Use distinct linear gravity cases only.");
        if(cases.Any(c=>string.IsNullOrWhiteSpace(c.Name)||c.Patterns.Length==0||c.Patterns.Any(string.IsNullOrWhiteSpace))||
            cases.SelectMany(c=>c.Patterns).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=cases.Sum(c=>c.Patterns.Length))
            throw new InvalidDataException("Duplicate, missing or overlapping gravity patterns.");
        if (floors.Any(f=>string.IsNullOrWhiteSpace(f.Name))||floors.DistinctBy(f => f.Name, StringComparer.OrdinalIgnoreCase).Count() != floors.Length ||
            floors.DistinctBy(f => f.ElevationM).Count() != floors.Length)
            throw new InvalidDataException("Duplicate storey name or elevation.");

        if(bottomKN.Keys.Any(k=>!cases.Any(c=>c.Name==k.Case)||!floors.Any(f=>f.Name==k.Story)))
            throw new InvalidDataException("Unexpected storey/case bottom-cut row; cannot reconcile exact selected roster.");
        var data = new DataTable($"Gravity review • γ = {gamma:G} kN/m³ • bottom cuts • " +
            string.Join(" | ", cases.Select(c => c.ToString())));
        data.Columns.Add("Storey");
        data.Columns.Add("Level (m)", typeof(double));
        data.Columns.Add("Area (m²)", typeof(double));
        foreach (var c in cases) data.Columns.Add($"W {c.Name} (kN)", typeof(double));
        foreach (string name in new[] { "Total", "Dead", "Live" })
        {
            data.Columns.Add($"{name} (kN)", typeof(double));
            data.Columns.Add($"{name} (kN/m²)", typeof(double));
            data.Columns.Add($"{name} (mm)", typeof(double));
        }
        data.Columns.Add("Area source");
        data.Columns.Add("Status");
        data.Columns.Add("Basis");
        var previous = new double[cases.Length];
        var totals = new double[cases.Length];
        var included = new double[cases.Length];
        double areaSum = 0;
        int excluded = 0;

        void Add(string label, double? level, double area, double[] loads, string note)
        {
            var row = data.NewRow();
            row[0] = label;
            if (level.HasValue) row[1] = level.Value;
            row[2] = area;
            int col = 3;
            for (int i = 0; i < loads.Length; i++) row[col++] = loads[i];
            foreach (string group in new[] { "Total", "Dead", "Live" })
            {
                if (group != "Total" && !cases.Any(c => c.Kind == group)) { col += 3; continue; }
                double w = loads.Where((_, i) => group == "Total" || cases[i].Kind == group).Sum();
                row[col] = w;
                if (area > 1e-9)
                {
                    row[col + 1] = w / area;
                    row[col + 2] = 1000 * (w / area) / gamma;
                }
                col += 3;
            }
            row[col++] = note;
            row[col++] = area<=1e-9?"NO_AREA_OR_TOTAL_ONLY":loads.Any(w=>w < -1e-8)?"REVIEW_NEGATIVE_INCREMENT_SIGNED_NOT_PHYSICAL_THICKNESS":"EQUIVALENT_LOAD_ARITHMETIC_ONLY";
            row[col] = "Signed compression=-P, reaction=+FZ; load/area/gamma. Not slab thickness or code design.";
            if (row.ItemArray.OfType<double>().Any(v => !double.IsFinite(v)))
                throw new InvalidDataException($"Invalid quantity at {label}.");
            data.Rows.Add(row);
        }

        foreach (var floor in floors.OrderByDescending(f => f.ElevationM))
        {
            if (!double.IsFinite(floor.ElevationM) || !double.IsFinite(floor.AreaM2) || floor.AreaM2 < 0)
                throw new InvalidDataException($"Check elevation and area for {floor.Name}.");
            bool usable = floor.AreaM2 > 1e-9;
            if (usable) areaSum += floor.AreaM2;
            else excluded++;
            var loads = new double[cases.Length];
            for (int i = 0; i < cases.Length; i++)
            {
                if (!bottomKN.TryGetValue((cases[i].Name, floor.Name), out double p) || !double.IsFinite(p))
                    throw new InvalidDataException($"Missing bottom P at {floor.Name} for {cases[i].Name}. Check analysis and ETABS display filters.");
                double compression=-p;
                loads[i] = compression - previous[i];
                previous[i] = compression;
                totals[i] += loads[i];
                if (usable) included[i] += loads[i];
            }
            if (showEmpty || usable) Add(floor.Name, floor.ElevationM, floor.AreaM2, loads, floor.Note);
        }

        Add("Area-weighted", null, areaSum, included, $"Excluded {excluded} zero-area level(s)");
        if (excluded > 0)
        {
            Add("All levels", null, 0, totals, "Includes zero-area levels");
            data.Rows[data.Rows.Count - 1]["Area (m²)"] = DBNull.Value;
        }
        data.ExtendedProperties["loadKN"] = totals.Sum();
        return data;
    }
}
