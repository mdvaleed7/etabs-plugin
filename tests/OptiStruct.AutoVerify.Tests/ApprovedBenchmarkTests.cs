using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using CSiNET8PluginExample1;
using static CSiNET8PluginExample1.FoundationDemandEngine;

namespace OptiStruct.AutoVerify.Tests;

/// <summary>
/// G4: Human-Approved Engineering Benchmark Gate.
/// Enforces Trust Rule #3 & #4 in code:
/// - Every benchmark expected value must declare hand_calculation, standard, edition, clause, units, and tolerance.
/// - Any benchmark whose approval_status != "APPROVED" NEVER counts as PASS; it emits an explicit BLOCKED failure.
/// </summary>
[Trait("Gate", "G4")]
public sealed class ApprovedBenchmarkTests
{
    private sealed record BenchmarkSuite(
        [property: JsonPropertyName("schema_version")] string SchemaVersion,
        [property: JsonPropertyName("benchmarks")] BenchmarkCase[] Benchmarks);

    private sealed record BenchmarkCase(
        [property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("title")] string Title,
        [property: JsonPropertyName("standard")] string Standard,
        [property: JsonPropertyName("edition")] string Edition,
        [property: JsonPropertyName("clause")] string Clause,
        [property: JsonPropertyName("units")] string Units,
        [property: JsonPropertyName("hand_calculation")] string HandCalculation,
        [property: JsonPropertyName("approval_status")] string ApprovalStatus,
        [property: JsonPropertyName("approved_by")] string ApprovedBy,
        [property: JsonPropertyName("approved_date_utc")] string ApprovedDateUtc,
        [property: JsonPropertyName("metric")] string Metric,
        [property: JsonPropertyName("expected_value")] double ExpectedValue,
        [property: JsonPropertyName("tolerance")] double Tolerance,
        [property: JsonPropertyName("tolerance_type")] string ToleranceType,
        [property: JsonPropertyName("inputs")] JsonElement Inputs);

    private static string LocateBenchmarkFile()
    {
        string? envOverride = Environment.GetEnvironmentVariable("OPTISTRUCT_BENCHMARK_FILE");
        if (!string.IsNullOrWhiteSpace(envOverride) && File.Exists(envOverride))
            return envOverride;

        string dir = AppContext.BaseDirectory;
        for (int i = 0; i < 8; i++)
        {
            string candidate = Path.Combine(dir, "AutoVerify", "benchmarks", "foundation_benchmarks.json");
            if (File.Exists(candidate)) return candidate;
            var parent = Directory.GetParent(dir);
            if (parent == null) break;
            dir = parent.FullName;
        }
        throw new FileNotFoundException("Could not locate AutoVerify/benchmarks/foundation_benchmarks.json.");
    }

    private static double EvaluateMetric(BenchmarkCase bm)
    {
        var inp = bm.Inputs;
        switch (bm.Metric)
        {
            case "is456_tau_c_mpa":
                return Is456TauC(inp.GetProperty("pt_percent").GetDouble(), inp.GetProperty("fck_mpa").GetDouble());

            case "rigid_q_max_kpa":
            case "rigid_q_min_kpa":
            {
                var f = ReadFooting(inp);
                var r = ReadReaction(inp.GetProperty("sls"), LimitState.Service);
                var bp = ComputeRigidBasePressure(r, f);
                return bm.Metric == "rigid_q_max_kpa" ? bp.MaxKpa : bp.MinKpa;
            }

            case "is456_punching_util":
            case "aci318_punching_util":
            case "aci318_oneway_x_util":
            case "is456_flexure_ast_x_mm2":
            {
                var f = ReadFooting(inp);
                var sls = ReadReaction(inp.GetProperty("sls"), LimitState.Service);
                var uls = ReadReaction(inp.GetProperty("uls"), LimitState.Ultimate);
                var res = EvaluateIsolatedFooting(f, [sls, uls]);
                return bm.Metric switch
                {
                    "is456_flexure_ast_x_mm2" => res.RequiredAstXMm2,
                    "aci318_oneway_x_util" => res.Checks.Single(c => c.Name.Contains("One-Way Shear X")).Utilization,
                    _ => res.Checks.Single(c => c.Name.Contains("Punching")).Utilization
                };
            }

            default:
                throw new NotSupportedException($"Unsupported benchmark metric '{bm.Metric}'.");
        }
    }

    private static FootingScreeningInput ReadFooting(JsonElement inp)
    {
        string codeStr = inp.GetProperty("code").GetString() ?? "";
        var code = codeStr.Equals("ACI318_19", StringComparison.OrdinalIgnoreCase)
            ? FoundationCode.ACI318_19
            : FoundationCode.IS456_2000_IS1904;
        return new FootingScreeningInput(
            "BM", code,
            inp.GetProperty("length_x_m").GetDouble(),
            inp.GetProperty("width_y_m").GetDouble(),
            inp.GetProperty("thickness_m").GetDouble(),
            inp.GetProperty("depth_of_foundation_m").GetDouble(),
            inp.GetProperty("column_x_m").GetDouble(),
            inp.GetProperty("column_y_m").GetDouble(),
            inp.GetProperty("clear_cover_m").GetDouble(),
            inp.GetProperty("fck_or_fc_mpa").GetDouble(),
            inp.GetProperty("fy_mpa").GetDouble(),
            inp.GetProperty("gross_sbc_kpa").GetDouble(),
            true,
            inp.GetProperty("concrete_density_kn_m3").GetDouble(),
            inp.GetProperty("soil_density_kn_m3").GetDouble(),
            inp.GetProperty("friction_mu").GetDouble(),
            25000.0);
    }

    private static SignedReaction ReadReaction(JsonElement rx, LimitState ls) => new(
        "BM", ls.ToString(), ls,
        rx.GetProperty("fx_kn").GetDouble(),
        rx.GetProperty("fy_kn").GetDouble(),
        rx.GetProperty("fz_kn").GetDouble(),
        rx.GetProperty("mx_knm").GetDouble(),
        rx.GetProperty("my_knm").GetDouble(),
        0.0, "Single Value", 0, "BM", true, true);

    [Fact]
    public void AllEngineeringBenchmarks_MustBeHumanApprovedAndWithinTolerance()
    {
        string path = LocateBenchmarkFile();
        var suite = JsonSerializer.Deserialize<BenchmarkSuite>(File.ReadAllText(path))
            ?? throw new InvalidDataException("Benchmark file deserialized to null.");
        Assert.NotEmpty(suite.Benchmarks);

        var unapproved = new List<string>();
        var failures = new List<string>();

        foreach (var bm in suite.Benchmarks)
        {
            // Mandatory metadata completeness check
            Assert.False(string.IsNullOrWhiteSpace(bm.Standard), $"{bm.Id}: missing standard");
            Assert.False(string.IsNullOrWhiteSpace(bm.Edition), $"{bm.Id}: missing edition");
            Assert.False(string.IsNullOrWhiteSpace(bm.Clause), $"{bm.Id}: missing clause");
            Assert.False(string.IsNullOrWhiteSpace(bm.Units), $"{bm.Id}: missing units");
            Assert.False(string.IsNullOrWhiteSpace(bm.HandCalculation), $"{bm.Id}: missing hand_calculation");
            Assert.True(bm.Tolerance > 0 && double.IsFinite(bm.Tolerance), $"{bm.Id}: invalid tolerance");

            double actual = EvaluateMetric(bm);
            double diff = Math.Abs(actual - bm.ExpectedValue);
            double allowed = bm.ToleranceType.Equals("rel", StringComparison.OrdinalIgnoreCase)
                ? Math.Abs(bm.ExpectedValue) * bm.Tolerance
                : bm.Tolerance;

            // Always verify numerical agreement even for DRAFT, but NEVER allow DRAFT to pass G4!
            if (!double.IsFinite(actual) || diff > allowed)
            {
                failures.Add(string.Format(CultureInfo.InvariantCulture,
                    "{0} ({1}): actual={2:G9}, expected={3:G9}, diff={4:G4} > allowed={5:G4} [{6}]",
                    bm.Id, bm.Title, actual, bm.ExpectedValue, diff, allowed, bm.Units));
            }

            if (!string.Equals(bm.ApprovalStatus, "APPROVED", StringComparison.Ordinal) ||
                string.IsNullOrWhiteSpace(bm.ApprovedBy) ||
                string.IsNullOrWhiteSpace(bm.ApprovedDateUtc))
            {
                unapproved.Add($"{bm.Id} ({bm.ApprovalStatus})");
            }
        }

        // Numerical mismatch is ALWAYS a hard FAIL (even on draft check)
        Assert.True(failures.Count == 0, "G4_NUMERICAL_FAIL:\n" + string.Join("\n", failures));

        // Unapproved expected values NEVER count as PASS -> explicit BLOCKED sentinel for verify.ps1
        Assert.True(unapproved.Count == 0,
            "G4_BLOCKED_UNAPPROVED: Human approval required in AutoVerify/benchmarks/foundation_benchmarks.json before G4 can PASS. Unapproved: " +
            string.Join(", ", unapproved));
    }
}
