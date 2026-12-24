using EtabsWindAutomation;
var work = new CSiNET8PluginExample1.NativeWindowFit.Bounds(0, 0, 1920, 980);
var clipped = new CSiNET8PluginExample1.NativeWindowFit.Bounds(120, -35, 1802, 1003);
var fit = CSiNET8PluginExample1.NativeWindowFit.Fit(clipped, work, 120);
if(fit.left != 120 || fit.top != 15 || fit.Width != 1682 || fit.Height != 950 || fit.bottom != 965)
    throw new InvalidOperationException("125% DPI ETABS Helper fit calculation failed.");
var other = new CSiNET8PluginExample1.NativeWindowFit.Bounds(-1600, 30, -50, 870);
var fine = new CSiNET8PluginExample1.NativeWindowFit.Bounds(-1500, 110, -250, 750);
if(CSiNET8PluginExample1.NativeWindowFit.Fit(fine, other, 120) != fine)
    throw new InvalidOperationException("Valid secondary-monitor window was altered.");
Console.WriteLine("125% DPI work-area fit and negative-coordinate secondary monitor OK");

var completions = new List<int>();
CSiNET8PluginExample1.PluginCompletion? completion = null;
completion = new(code => { completions.Add(code); completion!.Complete(0); });
completion.Complete(1);
completion.Complete(0);
if (!completions.SequenceEqual(new[] { 1 }))
    throw new InvalidOperationException("Host completion must be exactly once even across reentrant failure/close.");
var throwing = new CSiNET8PluginExample1.PluginCompletion(_ => throw new InvalidOperationException());
throwing.Complete(1);
throwing.Complete(0);
if (!CSiNET8PluginExample1.SlabScreeningInputs.TryParse("Fe415 (415)", "12", "8", 25, out double fy, out int main, out int dist) ||
    fy != 415 || main != 12 || dist != 8 ||
    CSiNET8PluginExample1.SlabScreeningInputs.TryParse("Fe500 (500)", "12", "8", double.NaN, out _, out _, out _) ||
    CSiNET8PluginExample1.SlabScreeningInputs.TryParse(null, "12", "8", 25, out _, out _, out _) ||
    CSiNET8PluginExample1.SlabScreeningInputs.TryParse("Fe500 (500)", null, "8", 25, out _, out _, out _) ||
    CSiNET8PluginExample1.SlabScreeningInputs.TryParse("Fe500 (500)", "12", "unknown", 25, out _, out _, out _))
    throw new InvalidOperationException("Slab input selection gate violated.");
Console.WriteLine("Exactly-once callback and explicit slab screening inputs OK");


ETABSv1.SlabChecks.Run();
DesignChecks.Run();

var settings = new WindSettings
{
    BasicWindSpeedMps = 50.0,
    RiskCoefficientK1 = 1.0,
    TopographyFactorK3 = 1.0,
    CyclonicFactorK4 = 1.0,
    TerrainCategory = 3,
    FirstModeFrequencyHz = 0.21,
    DampingRatioBeta = 0.02,
    ModeShapeExponentK = 1.0,
    CrossWindForceSpectrumCoefficientCfs = 0.0008,
    XDirection = new DirectionSettings { DragForceCoefficientCf = 1.2 },
    YDirection = new DirectionSettings { DragForceCoefficientCf = 1.4 }
};

var stories = WorkbookStories();
var result = Is875WindCalculator.Calculate(settings, stories);
// Golden fixture pressure/area invariants; output gust and wind speeds are
// deliberately reused, so this does not independently verify dynamic wind.
foreach (var (directionResult, cf, width) in new[] { (result.X, 1.2, 120.0), (result.Y, 1.4, 19.0) })
{
    for (int i = 0; i < directionResult.Stories.Count; i++)
    {
        var row = directionResult.Stories[i];
        double areaHeight = i == 0 ? stories[i].StoryHeightM / 2 :
            (stories[i].StoryHeightM + stories[i - 1].StoryHeightM) / 2;
        double pressureKpa = 0.0006 * Math.Pow(row.DesignWindSpeedMps, 2);
        double forceKn = cf * areaHeight * width * pressureKpa * row.GustFactor;
        if (!double.IsFinite(pressureKpa) || !double.IsFinite(forceKn) ||
            !double.IsFinite(row.DesignWindPressureKnPerM2) || !double.IsFinite(row.AlongStoryForceKn) ||
            Math.Abs(row.EffectiveAreaHeightM - areaHeight) > 1e-10 ||
            Math.Abs(row.NormalWidthM - width) > 1e-10 ||
            Math.Abs(row.DesignWindPressureKnPerM2 - pressureKpa) > 1e-10 ||
            Math.Abs(row.AlongStoryForceKn - forceKn) > 1e-8)
            throw new InvalidOperationException("Golden wind pressure, width, tributary height or story-force identity mismatch.");
    }
}
Console.WriteLine("Golden wind pressure / tributary area / direction force identities OK");


AssertClose("X terrace along force", 1098.884, result.X.Stories[0].AlongStoryForceKn, 0.75);
AssertClose("X Story 4 along force", 779.119, result.X.Stories.Single(s => s.StoryName == "STORY  4").AlongStoryForceKn, 0.75);
AssertClose("X terrace cross force", 654.307, result.X.Stories[0].CrossWindStoryForceKn, 0.75);
AssertClose("Y terrace along force", 254.922, result.Y.Stories[0].AlongStoryForceKn, 0.75);
AssertClose("Y terrace cross force", 103.599, result.Y.Stories[0].CrossWindStoryForceKn, 0.75);

// Verify IS 875 (Part 3):2015 Cl. 10.3.2/10.3.3 cross-wind static equivalence: sum(z_i * Fc_i) ≈ Mc
double xMc = result.X.Stories[0].CrossWindBaseMomentKnM;
double xMcIntegrated = result.X.Stories.Sum(s => s.HeightAboveGroundM * s.CrossWindStoryForceKn);
double xRelErr = Math.Abs(xMcIntegrated - xMc) / xMc;
if (!double.IsFinite(xRelErr) || xRelErr > 0.02)
    throw new InvalidOperationException($"Cross-wind moment integration mismatch: Mc={xMc:F1}, sum(z*Fc)={xMcIntegrated:F1} (err={xRelErr:P2})");
Console.WriteLine($"X cross-wind base moment equivalence: sum(z*Fc)={xMcIntegrated:F1} vs Mc={xMc:F1} ({xRelErr:P2}) OK");

// Verify Terrain Cat 4 lower height clamp (z = 2.0 m <= z0 = 2.0 m must stay finite & positive via z_min = 30 m)
var cat4Low = Is875WindCalculator.Calculate(settings with { TerrainCategory = 4 },
    [new StoryGeometry { Name = "Top", StoryHeightM = 3, HeightAboveGroundM = 36, WidthXM = 15, WidthYM = 20, TerrainCategory = 4 },
     new StoryGeometry { Name = "GroundMezz", StoryHeightM = 2, HeightAboveGroundM = 2.0, WidthXM = 15, WidthYM = 20, TerrainCategory = 4 }]);
if (cat4Low.X.Stories.Any(s => !double.IsFinite(s.DesignWindSpeedMps) || s.DesignWindSpeedMps <= 0 || s.AlongStoryForceKn <= 0))
    throw new InvalidOperationException("Terrain Cat 4 low-elevation height clamp failed.");
Console.WriteLine("Terrain Cat 4 low-height clamp OK");

Console.WriteLine("Smoke test passed against representative workbook values and IS 875 Cl. 10.3 checks.");

static void AssertClose(string name, double expected, double actual, double tolerance)
{
    if (!double.IsFinite(actual) || Math.Abs(expected - actual) > tolerance)
    {
        throw new InvalidOperationException($"{name}: expected {expected:F3}, actual {actual:F3}, tolerance {tolerance:F3}");
    }

    Console.WriteLine($"{name}: {actual:F3} OK");
}

static IReadOnlyList<StoryGeometry> WorkbookStories()
{
    (string Name, double Height, double Elevation)[] rows =
    {
        ("TERRACE", 6.0, 101.4),
        ("STORY  21", 6.0, 95.4),
        ("STORY  20", 6.0, 89.4),
        ("STORY  19", 4.2, 83.4),
        ("STORY  18", 4.2, 79.2),
        ("STORY  17", 4.2, 75.0),
        ("STORY  16", 4.2, 70.8),
        ("STORY  15", 4.2, 66.6),
        ("STORY  14", 4.2, 62.4),
        ("STORY  13", 4.2, 58.2),
        ("STORY  12", 4.2, 54.0),
        ("STORY  11", 4.2, 49.8),
        ("STORY  10", 4.2, 45.6),
        ("STORY  9", 4.2, 41.4),
        ("STORY  8", 4.2, 37.2),
        ("STORY  7", 4.2, 33.0),
        ("STORY  6", 4.2, 28.8),
        ("STORY  5", 4.2, 24.6),
        ("STORY  4", 4.2, 20.4),
        ("STORY  3", 4.2, 16.2),
        ("STORY  2", 6.0, 12.0),
        ("STORY  1", 6.0, 6.0)
    };

    return rows
        .Select(row => new StoryGeometry
        {
            Name = row.Name,
            StoryHeightM = row.Height,
            HeightAboveGroundM = row.Elevation,
            WidthXM = 19.0,
            WidthYM = 120.0,
            TerrainCategory = 3
        })
        .ToArray();
}

