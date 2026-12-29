using System.Globalization;

namespace CSiNET8PluginExample1;

internal static class SetupReviewMath
{
    internal static void NormalizeMassRoster(int count, ref string[] names, ref double[] factors)
    {
        // ETABS 24 may return a single empty name and zero factor for NumberLoads = 0.
        if (count == 0 && names is [null or ""] && factors is [0])
        {
            names = [];
            factors = [];
        }
        if (count is < 0 or > 10000 || names?.Length != count || factors?.Length != count ||
            names.Any(string.IsNullOrWhiteSpace) || names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != count)
            throw new InvalidDataException("NOT CHECKED: incomplete or ambiguous mass-source roster.");
    }

    // The unnamed API and the named source tables must classify the same evidence identically.
    internal static (bool Valid, bool Overlap) InspectMass(bool elements, bool added, bool loads,
        IEnumerable<(string Pattern, double Factor, double SelfWeight)>? terms)
    {
        if (terms is null || !(elements || added || loads)) return (false, false);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool positive = false, overlap = false;
        foreach (var (pattern, factor, weight) in terms)
        {
            if (!loads || string.IsNullOrWhiteSpace(pattern) || !names.Add(pattern)
                || !double.IsFinite(factor) || factor < 0 || !double.IsFinite(weight) || weight < 0)
                return (false, false);
            positive |= factor > 0;
            overlap |= elements && factor > 0 && weight > 0;
        }
        return loads && !positive ? (false, false) : (true, overlap);
    }

    // ETABS 24, Functions - Response Spectrum - User Defined, table version 1.
    internal static (double[] Periods, double[] Values) NormalizeSpectrum(int count, double[] periods, double[] values)
    {
        if (count < 2 || periods == null || values == null || periods.Length != values.Length)
            throw new InvalidDataException("Incomplete spectrum ordinates.");
        // ETABS 24 GetValues can return one-based arrays with a leading (0, 0) placeholder.
        if (periods.Length == count + 1L && periods[0] == 0 && values[0] == 0)
        {
            periods = periods[1..];
            values = values[1..];
        }
        if (periods.Length != count) throw new InvalidDataException("Unexpected spectrum array lengths.");
        for (int i = 0; i < count; i++)
            if (!double.IsFinite(periods[i]) || periods[i] < 0 || (i > 0 && periods[i] <= periods[i - 1]) ||
                !double.IsFinite(values[i]) || values[i] < 0)
                throw new InvalidDataException($"Invalid spectrum data at row {i + 1}.");
        return (periods, values);
    }

    internal static void CheckSpectrumLayout(int version, string[] fields, int rows, string[] data)
    {
        if (version != 1 || fields is not ["Name", "Period", "Value", "DampRatio", "GUID"] ||
            rows < 0 || data == null || data.Length != rows * 5L)
            throw new InvalidDataException("Unexpected ETABS spectrum table. Use the two-column text export.");
    }

    internal static string[] AppendSpectrum(string[] original, string name, SiteClass soil)=>
        AppendSpectrum(original,name,SeismicHelper.GetIS1893_2016_Spectrum(soil));

    internal static (double[] Periods,double[] SaOverG) ReviewedCurve(string rows)
    {
        var points=rows.Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries).Select(line=>{
            var p=line.Split('\t',StringSplitOptions.TrimEntries);
            if(p.Length!=2||!double.TryParse(p[0],NumberStyles.Float,CultureInfo.InvariantCulture,out double period)||
                !double.TryParse(p[1],NumberStyles.Float,CultureInfo.InvariantCulture,out double value))
                throw new InvalidDataException("Paste period (seconds) and dimensionless ordinate separated by a tab.");
            return (period,value);
        }).ToArray();
        if(points.Length>10000||!points.Any(x=>x.value>0))throw new InvalidDataException("Provide up to 10,000 points with at least one positive ordinate.");
        return NormalizeSpectrum(points.Length,points.Select(x=>x.period).ToArray(),points.Select(x=>x.value).ToArray());
    }

    internal static string[] AppendSpectrum(string[] original,string name,(double[] Periods,double[] SaOverG) curve)
    {
        if (original.Length % 5 != 0 || string.IsNullOrWhiteSpace(name) || name.Trim() != name || name.Any(char.IsControl))
            throw new ArgumentException("Invalid spectrum name or incomplete spectrum table.");
        for (int i = 0; i < original.Length; i += 5)
            if (string.IsNullOrWhiteSpace(original[i]) || name.Equals(original[i].Trim(), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Missing or conflicting user spectrum name. Choose an unused name.");

        NormalizeSpectrum(curve.Periods.Length,curve.Periods,curve.SaOverG);
        var result = new string[checked(original.Length + curve.Periods.Length * 5)];
        original.CopyTo(result, 0);
        for (int i = 0, j = original.Length; i < curve.Periods.Length; i++)
        {
            result[j++] = name;
            result[j++] = curve.Periods[i].ToString("R", CultureInfo.InvariantCulture);
            result[j++] = curve.SaOverG[i].ToString("R", CultureInfo.InvariantCulture);
            result[j++] = i == 0 ? "0.05" : "";
            result[j++] = ""; // ETABS assigns the function GUID.
        }
        return result;
    }

    internal static void CheckOriginalSpectra(string[] before, string[] after, string addedName, int addedCount)
    {
        if (addedCount < 0 || before.Length % 5 != 0 || after.Length != before.Length + 5L * addedCount)
            throw new InvalidDataException("Unexpected spectrum row count.");
        var prior = new List<string>(before.Length);
        int added = 0;
        for (int i = 0; i < after.Length; i += 5)
        {
            if (string.Equals(after[i], addedName, StringComparison.OrdinalIgnoreCase))
            {
                if (added++ == 0 && (!double.TryParse(after[i + 3], NumberStyles.Float,
                    CultureInfo.InvariantCulture, out double damping) || damping != .05 || string.IsNullOrWhiteSpace(after[i + 4])))
                    throw new InvalidDataException("ETABS did not confirm 5% damping and a function identifier.");
            }
            else for (int j = i; j < i + 5; j++) prior.Add(after[j]);
        }
        if (added != addedCount || !prior.SequenceEqual(before))
            throw new InvalidDataException("Existing user spectrum rows changed or the new function is incomplete.");
    }

    internal static readonly string[] ModifierBases =
    [
        // Indian — IS 16700:2023 Table 5 & Table 6 + IS 1893:2016
        "Tall ULS", "Tall SLS", IsStiffnessReview.CustomBasis, "Tall Upper Bound", "Tall Lower Bound", "Frame ULS",
        // US — ACI 318-19 Table 6.6.3.1.1(a)/(b) + TBI / LATBSDC Backstay Sensitivity
        "ACI 318 ULS (Cracked Wall)", "ACI 318 ULS (Uncracked Wall)", "ACI 318 SLS", "ACI Backstay Upper", "ACI Backstay Lower",
        // Eurocode — EN 1998-1 Cl. 4.3.1(7) & EN 1992-1-1
        "Eurocode 8 ULS", "Eurocode 2 SLS", "Eurocode Upper Bound", "Eurocode Lower Bound",
        // Common uncracked reset
        "Reset"
    ];

    internal sealed record ModifierPresetValues(double Bending, double Axial, double Shear, double Torsion, bool ReduceSlabInPlane);

    internal sealed record ModifierProfile(string Category, string Basis, decimal BendingFactor,
        decimal Axial, decimal Shear, decimal Torsion, bool ReduceSlabInPlane)
    {
        internal void Validate()
        {
            if (Category is not ("Beam" or "Column" or "Wall" or "Slab") ||
                !ModifierBases.Contains(Basis) || IsStiffnessReview.IsCustom(Basis) ||
                new[] { BendingFactor, Axial, Shear, Torsion }.Any(v => v is < .001m or > 10m || decimal.Round(v, 3) != v))
                throw new InvalidDataException("Invalid profile. Use a supported category, basis, and factors from 0.001 to 10.000.");
        }
    }

    internal static (double First, double Second) OrthogonalAngles(double first)
    {
        if (!double.IsFinite(first) || Math.Abs(first) > 360)
            throw new ArgumentException("Use an angle between −360° and 360°.");
        return (first, (first + 450) % 360);
    }

    internal static int SuggestModes(int storeys) => storeys > 0
        ? (int)Math.Clamp(3L * storeys, 12, 300)
        : throw new ArgumentException("No storeys found.");

    internal static void CheckModes(int minimum, int maximum, bool ritz, string[] vectors)
    {
        if (minimum < 1 || maximum < minimum) throw new ArgumentException("Use 1 ≤ minimum ≤ maximum modes.");
        if (ritz && vectors.Length == 0) throw new ArgumentException("Choose at least one Ritz starting vector.");
        if (vectors.Distinct().Count() != vectors.Length || vectors.Any(v => v is not ("UX" or "UY" or "UZ" or "RX" or "RY" or "RZ")))
            throw new ArgumentException("Invalid or repeated acceleration vector.");
    }

    internal static double ScaleUp(double staticShear, double dynamicShear, double targetPercent)
    {
        if (!double.IsFinite(staticShear) || !double.IsFinite(dynamicShear) || !double.IsFinite(targetPercent)
            || Math.Abs(dynamicShear) <= 1e-9 || staticShear == 0 || targetPercent <= 0)
            throw new ArgumentException("Provide nonzero shears in kN and a positive target.");
        double factor = Math.Max(1, Math.Abs(staticShear / dynamicShear) * targetPercent / 100);
        if (!double.IsFinite(factor)) throw new ArgumentException("Invalid shear ratio.");
        return factor;
    }

    internal static bool IsAligned(string direction, string system, double angleDegrees, string component)
    {
        if (!string.Equals(system, "Global", StringComparison.OrdinalIgnoreCase) || !double.IsFinite(angleDegrees))
            return false;
        if (direction == "U3") return component == "FZ";
        if (direction is not ("U1" or "U2") || component is not ("FX" or "FY")) return false;
        double difference = angleDegrees + (direction == "U2" ? 90 : 0) - (component == "FY" ? 90 : 0);
        return Math.Abs(Math.IEEERemainder(difference, 180)) < 1e-7;
    }

    internal static double VerticalAcceleration(BuildingConfig cfg, double ordinate, double metresPerUnit)
    {
        if (!double.IsFinite(ordinate) || ordinate <= 0) throw new ArgumentException("Use a positive vertical Sa/g.");
        return SeismicHelper.GetRS_ScaleFactor(cfg, metresPerUnit) * (2.0 / 3) * ordinate;
    }

    internal static double HorizontalCoefficient(BuildingConfig cfg, double period)
    {
        if (!double.IsFinite(cfg.R) || cfg.R <= 0) throw new ArgumentException("Use a positive response reduction factor.");
        return cfg.ZoneFactor * cfg.ImportanceFactorValue / (2 * cfg.R) * SeismicHelper.GetSpectralAcceleration(cfg.SoilType, period);
    }

    // Strictly isolated stiffness modifier presets per governing code:
    //   • Indian: IS 16700:2023 Table 5 (Tall ULS / Tall SLS) & Table 6 (Tall Upper Bound 0.50 / Lower Bound 0.15) + IS 1893:2016
    //   • US: ACI 318-19 Table 6.6.3.1.1(a) (ULS: Beam 0.35, Col 0.70, Wall Cracked 0.35 / Uncracked 0.70, Slab 0.25)
    //         & Cl. 6.6.3.1.1(b) (SLS = 1.43x ULS <= 1.0: Beam 0.50, Col/Uncracked Wall 1.00, Slab 0.35) + TBI Backstay Bounds (0.50 / 0.15)
    //   • Eurocode: EN 1998-1 Cl. 4.3.1(7) (ULS = 0.50 flexural & shear) + EN 1992-1-1 SLS + sensitivity bounds (0.50 / 0.20)
    internal static ModifierPresetValues ModifierPreset(string category, string basis) => (category, basis) switch
    {
        ("Beam" or "Column" or "Wall" or "Slab", "Reset") => new(1, 1, 1, 1, false),

        // Indian — IS 16700:2023 Table 5 & Table 6 + IS 1893:2016
        ("Beam", "Tall SLS") => new(.7, 1, 1, 1, false),
        ("Column" or "Wall", "Tall SLS") => new(.9, 1, 1, 1, false),
        ("Slab", "Tall SLS") => new(.35, 1, 1, 1, false),
        ("Beam", "Tall ULS" or "Frame ULS") => new(.35, 1, 1, 1, false),
        ("Column", "Tall ULS" or "Frame ULS") => new(.7, 1, 1, 1, false),
        ("Wall", "Tall ULS") => new(.7, 1, 1, 1, false),
        ("Slab", "Tall ULS") => new(.25, 1, 1, 1, false),
        ("Wall" or "Slab", "Frame ULS") => new(1, 1, 1, 1, false),
        ("Beam" or "Column" or "Wall", "Tall Upper Bound") => new(.5, .5, .5, 1, false),
        ("Slab", "Tall Upper Bound") => new(.5, .5, .5, 1, true),
        ("Beam" or "Column" or "Wall", "Tall Lower Bound") => new(.15, .15, .15, 1, false),
        ("Slab", "Tall Lower Bound") => new(.15, .15, .15, 1, true),

        // US — ACI 318-19 Table 6.6.3.1.1(a)/(b) & TBI Backstay Sensitivity
        ("Beam", "ACI 318 ULS (Cracked Wall)" or "ACI 318 ULS (Uncracked Wall)") => new(.35, 1, 1, 1, false),
        ("Column", "ACI 318 ULS (Cracked Wall)" or "ACI 318 ULS (Uncracked Wall)") => new(.7, 1, 1, 1, false),
        ("Wall", "ACI 318 ULS (Cracked Wall)") => new(.35, 1, 1, 1, false),
        ("Wall", "ACI 318 ULS (Uncracked Wall)") => new(.7, 1, 1, 1, false),
        ("Slab", "ACI 318 ULS (Cracked Wall)" or "ACI 318 ULS (Uncracked Wall)") => new(.25, 1, 1, 1, false),
        ("Beam", "ACI 318 SLS") => new(.5, 1, 1, 1, false),
        ("Column" or "Wall", "ACI 318 SLS") => new(1, 1, 1, 1, false),
        ("Slab", "ACI 318 SLS") => new(.35, 1, 1, 1, false),
        ("Beam" or "Column" or "Wall", "ACI Backstay Upper") => new(.5, .5, .5, 1, false),
        ("Slab", "ACI Backstay Upper") => new(.5, .5, .5, 1, true),
        ("Beam" or "Column" or "Wall", "ACI Backstay Lower") => new(.15, .15, .15, 1, false),
        ("Slab", "ACI Backstay Lower") => new(.15, .15, .15, 1, true),

        // Eurocode — EN 1998-1 Cl. 4.3.1(7) & EN 1992-1-1
        ("Beam" or "Column" or "Wall", "Eurocode 8 ULS") => new(.5, 1, .5, 1, false),
        ("Slab", "Eurocode 8 ULS") => new(.5, 1, .5, 1, false),
        ("Beam", "Eurocode 2 SLS") => new(.7, 1, 1, 1, false),
        ("Column" or "Wall", "Eurocode 2 SLS") => new(.9, 1, 1, 1, false),
        ("Slab", "Eurocode 2 SLS") => new(.5, 1, 1, 1, false),
        ("Beam" or "Column" or "Wall", "Eurocode Upper Bound") => new(.5, .5, .5, 1, false),
        ("Slab", "Eurocode Upper Bound") => new(.5, .5, .5, 1, true),
        ("Beam" or "Column" or "Wall", "Eurocode Lower Bound") => new(.2, .2, .2, 1, false),
        ("Slab", "Eurocode Lower Bound") => new(.2, .2, .2, 1, true),

        _ => throw new ArgumentException($"Unknown modifier category '{category}' or basis '{basis}'.")
    };

    internal static double Bending(string category, string basis) => ModifierPreset(category, basis).Bending;

    internal static double[] Modifiers(double[] before, string category, bool reset, double bending,
        double axial, double shear, double torsion, bool membrane, bool reduceSlabInPlane)
    {
        bool frame = category is "Beam" or "Column";
        if ((!frame && category is not ("Wall" or "Slab")) || before.Length != (frame ? 8 : 10) ||
            before.Any(x => !double.IsFinite(x) || x < 0))
            throw new ArgumentException("Check the object category and current modifier array.");
        if (new[] { bending, axial, shear, torsion }.Any(x => !double.IsFinite(x) || x < .001 || x > 10))
            throw new ArgumentException("Use finite stiffness factors between 0.001 and 10.000.");
        // Preserve mass and weight, including on stiffness reset.
        double[] result = (double[])before.Clone();
        if (reset) Array.Fill(result, 1d, 0, result.Length - 2);
        else if (frame)
        {
            result[0] = axial;
            result[1] = result[2] = shear;
            result[3] = torsion;
            result[4] = result[5] = bending;
        }
        else
        {
            double inPlane = category == "Wall" || reduceSlabInPlane ? bending : axial;
            result[0] = result[1] = inPlane;
            result[2] = category == "Wall" ? shear : inPlane;
            if (!membrane)
            {
                result[3] = result[4] = result[5] = bending;
                result[6] = result[7] = 1;
            }
        }
        return result;
    }

    internal static double[] EffectiveProduct(double[] sectionFactors, double[] objectFactors)
    {
        if (sectionFactors == null || objectFactors == null || sectionFactors.Length != objectFactors.Length)
            throw new ArgumentException("Section and object modifier arrays must have matching lengths.");
        double[] prod = new double[sectionFactors.Length];
        for (int i = 0; i < prod.Length; i++) prod[i] = sectionFactors[i] * objectFactors[i];
        return prod;
    }

    // Detects ETABS double-cracking where BOTH section property and object assignment reduce the same stiffness DOF (< 1.0).
    internal static bool HasDoubleReduction(double[] sectionFactors, double[] objectFactors, bool isFrame)
    {
        int stiffCount = isFrame ? 6 : 8;
        if (sectionFactors == null || objectFactors == null || sectionFactors.Length < stiffCount || objectFactors.Length < stiffCount)
            return false;
        for (int i = 0; i < stiffCount; i++)
            if (sectionFactors[i] < 0.999999 && objectFactors[i] < 0.999999)
                return true;
        return false;
    }
}
