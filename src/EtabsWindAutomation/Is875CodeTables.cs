using System.Globalization;

namespace EtabsWindAutomation;

/// <summary>
/// Clean-room published tables and interpolation formulas from:
///   • IS 875 (Part 3):2015 — Design Loads (Other than Earthquake) for Buildings and Structures: Wind Loads
///   • IS 16700:2023 — Criteria for Structural Safety of Tall Concrete Buildings (Table 3 accelerations)
/// </summary>
public static class Is875CodeTables
{
    // Annex A (Amendment 2) basic wind speeds Vb (m/s) for major Indian cities
    public static readonly (string City, double VbMps)[] IndianCities =
    [
        ("Agra", 47), ("Ahmedabad", 39), ("Ajmer", 47), ("Almora", 39), ("Amritsar", 50),
        ("Asansol", 47), ("Aurangabad", 39), ("Bahraich", 50), ("Barauni", 47), ("Bareilly", 50),
        ("Bengaluru", 33), ("Bhatinda", 47), ("Bhilai", 44), ("Bhopal", 47), ("Bhubaneshwar", 50),
        ("Bhuj", 50), ("Bikaner", 47), ("Bokaro", 39), ("Chandigarh", 50), ("Chennai", 50),
        ("Coimbatore", 39), ("Cuttack", 50), ("Darbhanga", 47), ("Darjeeling", 47), ("Dehra Dun", 39),
        ("Delhi", 50), ("Durgapur", 47), ("Gangtok", 47), ("Gaya", 39), ("Gorakhpur", 47),
        ("Guwahati", 50), ("Hyderabad", 44), ("Imphal", 44), ("Jabalpur", 39), ("Jaipur", 47),
        ("Jamshedpur", 47), ("Jhansi", 47), ("Jodhpur", 47), ("Kanpur", 47), ("Kohima", 44),
        ("Kolkata", 50), ("Kozhikode", 39), ("Kurnool", 39), ("Lakshadweep", 39), ("Lucknow", 50),
        ("Ludhiana", 50), ("Madurai", 39), ("Mandi", 39), ("Mangaluru", 39), ("Moradabad", 50),
        ("Mumbai", 44), ("Mysuru", 33), ("Nagpur", 44), ("Nainital", 47), ("Nasik", 39),
        ("Nellore", 50), ("Panaji", 39), ("Patiala", 50), ("Patna", 47), ("Port Blair", 44),
        ("Puducherry", 50), ("Pune", 39), ("Raipur", 44), ("Rajkot", 39), ("Ranchi", 39),
        ("Roorkee", 50), ("Rourkela", 39), ("Shimla", 39), ("Srinagar", 39), ("Surat", 44),
        ("Thiruvananthapuram", 39), ("Tiruchirappalli", 47), ("Udaipur", 47), ("Vadodara", 39),
        ("Varanasi", 47), ("Vijayawada", 50), ("Visakhapatnam", 50)
    ];

    // Table 1: Risk coefficient k1 & extreme-value constants A, B
    private static readonly double[] Table1Vb = [33, 39, 44, 47, 50, 55];
    private static readonly int[] Table1Years = [50, 5, 25, 100];
    private static readonly double[,] Table1K1 =
    {
        { 1.00, 1.00, 1.00, 1.00, 1.00, 1.00 }, // 50 yr
        { 0.82, 0.76, 0.73, 0.71, 0.70, 0.67 }, // 5 yr
        { 0.94, 0.92, 0.91, 0.90, 0.90, 0.89 }, // 25 yr
        { 1.05, 1.06, 1.07, 1.07, 1.08, 1.08 }  // 100 yr
    };
    private static readonly double[] ConstA = [23.1, 23.3, 24.4, 24.4, 24.7, 25.2];
    private static readonly double[] ConstB = [2.6, 3.9, 5.0, 5.7, 6.3, 7.6];

    // Table 2: Static terrain/height factor k2 (3-second gust)
    private static readonly double[] Table2Heights = [10, 15, 20, 30, 50, 100, 150, 200, 250, 300, 350, 400, 450, 500];
    private static readonly double[,] Table2K2 =
    {
        { 1.05, 1.00, 0.91, 0.80 },
        { 1.09, 1.05, 0.97, 0.80 },
        { 1.12, 1.07, 1.01, 0.80 },
        { 1.15, 1.12, 1.06, 0.97 },
        { 1.20, 1.17, 1.12, 1.10 },
        { 1.26, 1.24, 1.20, 1.20 },
        { 1.30, 1.28, 1.24, 1.24 },
        { 1.32, 1.30, 1.27, 1.27 },
        { 1.34, 1.32, 1.29, 1.28 },
        { 1.35, 1.34, 1.31, 1.30 },
        { 1.35, 1.35, 1.32, 1.31 },
        { 1.35, 1.35, 1.34, 1.32 },
        { 1.35, 1.35, 1.35, 1.33 },
        { 1.35, 1.35, 1.35, 1.34 }
    };

    // Table 3: Developed height hx (m) vs fetch distance (km) for terrain change (Annex B)
    private static readonly double[] Table3FetchKm = [0.2, 0.5, 1.0, 2.0, 5.0, 10.0, 20.0, 50.0];
    private static readonly double[,] Table3Hx =
    {
        { 12, 20, 35, 60 },
        { 20, 30, 35, 95 },
        { 25, 45, 80, 130 },
        { 35, 65, 110, 190 },
        { 60, 100, 170, 300 },
        { 80, 140, 250, 450 },
        { 120, 200, 350, 500 },
        { 180, 300, 400, 500 }
    };

    // Roughness length z0 (m) — Table 33
    private static readonly double[] RoughnessZ0 = [0.002, 0.02, 0.2, 2.0];

    // Fig. 4: Force coefficient Cf for rectangular clad buildings vs (h/b, a/b)
    private static readonly double[] Fig4HB = [0.25, 0.5, 1.0, 3.0, 5.0, 10.0, 20.0, 40.0];
    private static readonly double[] Fig4AB = [0.0, 0.25, 0.5, 0.67, 1.0, 1.25, 1.5, 1.75, 2.0, 2.25, 2.5, 2.75, 3.0];
    private static readonly double[,] Fig4Cf =
    {
        { 1.20, 1.20, 1.20, 1.20, 1.20, 1.20, 1.18, 1.15, 1.11, 1.07, 1.04, 1.02, 1.00 },
        { 1.15, 1.16, 1.19, 1.20, 1.16, 1.11, 1.05, 1.00, 0.97, 0.94, 0.93, 0.92, 0.91 },
        { 1.17, 1.22, 1.27, 1.28, 1.23, 1.18, 1.12, 1.06, 1.02, 0.99, 0.96, 0.93, 0.91 },
        { 1.25, 1.29, 1.35, 1.39, 1.31, 1.26, 1.20, 1.16, 1.12, 1.08, 1.05, 1.02, 1.00 },
        { 1.33, 1.38, 1.44, 1.48, 1.40, 1.34, 1.27, 1.23, 1.19, 1.15, 1.13, 1.10, 1.08 },
        { 1.50, 1.69, 1.87, 1.94, 1.79, 1.66, 1.52, 1.43, 1.35, 1.29, 1.23, 1.19, 1.16 },
        { 1.77, 2.01, 2.32, 2.49, 2.19, 1.97, 1.77, 1.62, 1.50, 1.40, 1.33, 1.28, 1.25 },
        { 1.88, 2.17, 2.53, 2.79, 2.36, 2.13, 1.93, 1.76, 1.63, 1.51, 1.43, 1.39, 1.36 }
    };

    // Figs. 10 & 11: Cross-wind force spectrum coefficient Cfs vs Vr = 2.0..18.0 (step 0.5)
    // Columns: 0=3:1:1 I=0.12, 1=3:1:1 I=0.20, 2=6:1:1..9:1:1 I=0.12, 3=6:1:1..9:1:1 I=0.20,
    //          4=6:1:2 I=0.12, 5=6:1:2 I=0.20, 6=6:2:1 I=0.12, 7=6:2:1 I=0.20
    private static readonly double[,] Fig10_11Cfs =
    {
        { 0.00050, 0.00203, 0.00050, 0.00203, 0.00031, 0.00068, 0.00031, 0.00058 }, // Vr=2.0
        { 0.00070, 0.00250, 0.00070, 0.00250, 0.00050, 0.00100, 0.00038, 0.00068 }, // 2.5
        { 0.00101, 0.00300, 0.00101, 0.00316, 0.00076, 0.00149, 0.00048, 0.00084 }, // 3.0
        { 0.00148, 0.00368, 0.00148, 0.00429, 0.00100, 0.00202, 0.00061, 0.00106 }, // 3.5
        { 0.00218, 0.00435, 0.00218, 0.00603, 0.00129, 0.00254, 0.00078, 0.00143 }, // 4.0
        { 0.00315, 0.00515, 0.00315, 0.00817, 0.00162, 0.00315, 0.00102, 0.00187 }, // 4.5
        { 0.00455, 0.00610, 0.00455, 0.01087, 0.00210, 0.00400, 0.00140, 0.00236 }, // 5.0
        { 0.00680, 0.00700, 0.00680, 0.01534, 0.00263, 0.00480, 0.00193, 0.00286 }, // 5.5
        { 0.01050, 0.00880, 0.01050, 0.02030, 0.00310, 0.00570, 0.00270, 0.00354 }, // 6.0
        { 0.01290, 0.00940, 0.01720, 0.02800, 0.00387, 0.00688, 0.00420, 0.00460 }, // 6.5
        { 0.01750, 0.01090, 0.02620, 0.03650, 0.00480, 0.00831, 0.00600, 0.00600 }, // 7.0
        { 0.02210, 0.01190, 0.04010, 0.04730, 0.00561, 0.00970, 0.01010, 0.00850 }, // 7.5
        { 0.02490, 0.01300, 0.06100, 0.05800, 0.00655, 0.01130, 0.02040, 0.01610 }, // 8.0
        { 0.02610, 0.01400, 0.09130, 0.06780, 0.00758, 0.01286, 0.04780, 0.02640 }, // 8.5
        { 0.02650, 0.01510, 0.09920, 0.06960, 0.00857, 0.01458, 0.05950, 0.03090 }, // 9.0
        { 0.02590, 0.01580, 0.08950, 0.06600, 0.00970, 0.01620, 0.03540, 0.02300 }, // 9.5
        { 0.02470, 0.01660, 0.07100, 0.06000, 0.01083, 0.01810, 0.02210, 0.01660 }, // 10.0
        { 0.02370, 0.01660, 0.06260, 0.05480, 0.01201, 0.01985, 0.01490, 0.01290 }, // 10.5
        { 0.02240, 0.01660, 0.05140, 0.05140, 0.01320, 0.02172, 0.00950, 0.01055 }, // 11.0
        { 0.02120, 0.01630, 0.04540, 0.04540, 0.01430, 0.02350, 0.00780, 0.00800 }, // 11.5
        { 0.01990, 0.01580, 0.04010, 0.04010, 0.01567, 0.02528, 0.00600, 0.00620 }, // 12.0
        { 0.01830, 0.01520, 0.03560, 0.03850, 0.01679, 0.02680, 0.00470, 0.00500 }, // 12.5
        { 0.01670, 0.01450, 0.03140, 0.03540, 0.01798, 0.02862, 0.00380, 0.00420 }, // 13.0
        { 0.01530, 0.01380, 0.02760, 0.03260, 0.01911, 0.03003, 0.00310, 0.00380 }, // 13.5
        { 0.01400, 0.01260, 0.02450, 0.03000, 0.02014, 0.03151, 0.00265, 0.00326 }, // 14.0
        { 0.01270, 0.01160, 0.02200, 0.02780, 0.02084, 0.03284, 0.00230, 0.00290 }, // 14.5
        { 0.01150, 0.01070, 0.01960, 0.02590, 0.02187, 0.03420, 0.00195, 0.00254 }, // 15.0
        { 0.01020, 0.01000, 0.01750, 0.02400, 0.02264, 0.03531, 0.00170, 0.00230 }, // 15.5
        { 0.00920, 0.00920, 0.01550, 0.02260, 0.02327, 0.03617, 0.00146, 0.00210 }, // 16.0
        { 0.00840, 0.00840, 0.01410, 0.02110, 0.02376, 0.03670, 0.00130, 0.00188 }, // 16.5
        { 0.00760, 0.00760, 0.01250, 0.01970, 0.02409, 0.03770, 0.00115, 0.00170 }, // 17.0
        { 0.00680, 0.00680, 0.01120, 0.01850, 0.02442, 0.03830, 0.00103, 0.00156 }, // 17.5
        { 0.00610, 0.00600, 0.01000, 0.01730, 0.02450, 0.03900, 0.00100, 0.00150 }  // 18.0
    };

    public static readonly (string Label, double Value)[] CyclonicK4Presets =
    [
        ("Non-cyclonic region (1.00)", 1.00),
        ("Post-cyclone critical: hospitals, shelters, comm. towers (1.30)", 1.30),
        ("Industrial structures in 60 km coastal belt (1.15)", 1.15),
        ("All other structures in 60 km coastal belt (1.00)", 1.00)
    ];

    public static readonly (string Label, double Value)[] InterferencePresets =
    [
        ("Isolated — no interfering tall building (1.00)", 1.00),
        ("Zone Z1 — High interference (1.35)", 1.35),
        ("Zone Z2 — Moderate interference (1.25)", 1.25),
        ("Zone Z3 — Low interference (1.15)", 1.15),
        ("Zone Z4 — Insignificant interference (1.07)", 1.07)
    ];

    public static readonly (string Label, double Value)[] ModeExponentPresets =
    [
        ("Central core + moment-resisting facade (k = 1.0)", 1.0),
        ("Uniform cantilever (k = 1.5)", 1.5),
        ("Slender moment-resisting frame (k = 0.5)", 0.5),
        ("Lattice tower / large top mass (k = 2.3)", 2.3)
    ];

    public static readonly (string Label, double Value)[] FrictionPresets =
    [
        ("Smooth / painted surface (Cf' = 0.01)", 0.01),
        ("Corrugated / ribbed normal to wind (Cf' = 0.02)", 0.02),
        ("Ribs across wind direction (Cf' = 0.04)", 0.04),
        ("Not applied (Cf' = 0.00)", 0.00)
    ];

    private static int FindBracket(double[] grid, double value)
    {
        int maxIdx = grid.Length - 2;
        for (int i = maxIdx; i >= 0; i--)
            if (value >= grid[i]) return i;
        return 0;
    }

    private static double LogLerp(double a, double b, double w) =>
        Math.Pow(10.0, Math.Log10(a) + w * (Math.Log10(b) - Math.Log10(a)));

    public static double RiskCoefficientK1(int returnPeriodYears, double vbMps, out string source)
    {
        double v = Math.Clamp(vbMps, 33.0, 55.0);
        int idxVb = FindBracket(Table1Vb, v);
        double w = (v - Table1Vb[idxVb]) / (Table1Vb[idxVb + 1] - Table1Vb[idxVb]);

        int row = Array.IndexOf(Table1Years, returnPeriodYears);
        if (row >= 0)
        {
            source = $"IS 875 Table 1 ({returnPeriodYears} yr)";
            return Table1K1[row, idxVb] + w * (Table1K1[row, idxVb + 1] - Table1K1[row, idxVb]);
        }

        double a = ConstA[idxVb] + w * (ConstA[idxVb + 1] - ConstA[idxVb]);
        double b = ConstB[idxVb] + w * (ConstB[idxVb + 1] - ConstB[idxVb]);
        source = string.Create(CultureInfo.InvariantCulture,
            $"IS 875 Cl. 6.3.1 Eq. (N={returnPeriodYears} yr, PN=0.63, A={a:F2}, B={b:F2})");
        return (a - b * Math.Log(-1.0 / Math.Max(1, returnPeriodYears) * Math.Log(1.0 - 0.63))) / (a + 4.0 * b);
    }

    public static double StaticK2(double zM, int terrainCategory)
    {
        int tc = Math.Clamp(terrainCategory, 1, 4);
        double z = Math.Clamp(zM, 10.0, 500.0);
        int i = FindBracket(Table2Heights, z);
        double w = (z - Table2Heights[i]) / (Table2Heights[i + 1] - Table2Heights[i]);
        return Table2K2[i, tc - 1] + w * (Table2K2[i + 1, tc - 1] - Table2K2[i, tc - 1]);
    }

    /// <summary>
    /// IS 875 (Part 3):2015 Cl. 6.4 hourly mean wind speed factor k2,i.
    /// Uses Table 33 lower height clamp (10 m for Cat 1-3, 30 m for Cat 4) so z/z0 never goes non-physical.
    /// </summary>
    public static double HourlyMeanK2i(double zM, int terrainCategory, bool strictCat4Clamp = true)
    {
        int tc = Math.Clamp(terrainCategory, 1, 4);
        double z0 = RoughnessZ0[tc - 1];
        double zMin = (strictCat4Clamp && tc == 4) ? 30.0 : 10.0;
        double zEff = Math.Max(zM, zMin);
        return 0.1423 * Math.Log(zEff / z0) * Math.Pow(z0, 0.0706);
    }

    /// <summary>IS 875 (Part 3):2015 Cl. 6.5 turbulence intensity Iz.</summary>
    public static double TurbulenceIntensityIz(double zM, int terrainCategory, bool strictCat4Clamp = true)
    {
        int tc = Math.Clamp(terrainCategory, 1, 4);
        double zMin = (strictCat4Clamp && tc == 4) ? 30.0 : 10.0;
        double zEff = Math.Max(zM, zMin);
        double i1 = 0.3507 - 0.0535 * Math.Log10(zEff / 0.002);
        double i4 = 0.4660 - 0.1358 * Math.Log10(zEff / 2.0);
        return tc switch
        {
            1 => i1,
            2 => i1 + (i4 - i1) / 7.0,
            3 => i1 + 3.0 * (i4 - i1) / 7.0,
            _ => i4
        };
    }

    /// <summary>IS 875 (Part 3):2015 Table 3 developed height hx (m) for Annex B terrain change.</summary>
    public static double DevelopedHeightHx(double fetchKm, int nearTerrainCategory)
    {
        int tc = Math.Clamp(nearTerrainCategory, 1, 4);
        double x = Math.Clamp(fetchKm, 0.2, 50.0);
        int i = FindBracket(Table3FetchKm, x);
        double w = (x - Table3FetchKm[i]) / (Table3FetchKm[i + 1] - Table3FetchKm[i]);
        return Table3Hx[i, tc - 1] + w * (Table3Hx[i + 1, tc - 1] - Table3Hx[i, tc - 1]);
    }

    /// <summary>IS 875 (Part 3):2015 Table 4 area averaging factor Ka.</summary>
    public static double AreaAveragingKa(double tributaryAreaM2)
    {
        if (tributaryAreaM2 <= 10.0) return 1.00;
        if (tributaryAreaM2 <= 25.0) return 1.00 - 0.10 * (tributaryAreaM2 - 10.0) / 15.0;
        if (tributaryAreaM2 <= 100.0) return 0.90 - 0.10 * (tributaryAreaM2 - 25.0) / 75.0;
        return 0.80;
    }

    /// <summary>IS 875 (Part 3):2015 Annex C topography factor k3.</summary>
    public static double TopographyK3(double featureHeightM, double upwindSlopeLengthM, double locationFactorS0, out string trace)
    {
        if (featureHeightM <= 0 || upwindSlopeLengthM <= 0)
        {
            trace = "Flat terrain -> k3 = 1.00";
            return 1.0;
        }
        double thetaDeg = Math.Atan(featureHeightM / upwindSlopeLengthM) * 180.0 / Math.PI;
        if (thetaDeg <= 3.0)
        {
            trace = string.Create(CultureInfo.InvariantCulture, $"Slope {thetaDeg:F2} deg <= 3 deg -> k3 = 1.00");
            return 1.0;
        }
        double c = thetaDeg <= 17.0 ? 1.2 * featureHeightM / upwindSlopeLengthM : 0.36;
        double le = thetaDeg <= 17.0 ? upwindSlopeLengthM : featureHeightM / 0.3;
        double k3 = Math.Min(1.0 + c * Math.Clamp(locationFactorS0, 0.0, 1.0), 1.36);
        trace = string.Create(CultureInfo.InvariantCulture, $"theta={thetaDeg:F2} deg, Le={le:F1} m, C={c:F3}, k3={k3:F3}");
        return k3;
    }

    /// <summary>IS 875 (Part 3):2015 Fig. 4 bilinear interpolation for clad rectangular building Cf(h/b, a/b).</summary>
    public static double ForceCoefficientFig4(double hOverB, double dOverB)
    {
        double hb = Math.Clamp(hOverB, 0.25, 40.0);
        double ab = Math.Clamp(dOverB, 0.0, 3.0);
        int i = FindBracket(Fig4HB, hb);
        int j = FindBracket(Fig4AB, ab);
        double wy = (hb - Fig4HB[i]) / (Fig4HB[i + 1] - Fig4HB[i]);
        double wx = (ab - Fig4AB[j]) / (Fig4AB[j + 1] - Fig4AB[j]);
        double top = (1.0 - wx) * Fig4Cf[i, j] + wx * Fig4Cf[i, j + 1];
        double bot = (1.0 - wx) * Fig4Cf[i + 1, j] + wx * Fig4Cf[i + 1, j + 1];
        return (1.0 - wy) * top + wy * bot;
    }

    /// <summary>
    /// IS 875 (Part 3):2015 Cl. 10.3 Figs. 10 &amp; 11 log-log interpolation for cross-wind force spectrum Cfs.
    /// </summary>
    public static double CrossWindSpectrumCfs(double reducedVelocityVr, double i2hOver3, double hOverB, double dOverB, List<string>? trace = null)
    {
        double vr = Math.Clamp(reducedVelocityVr, 2.0, 18.0);
        int row = Math.Min((int)Math.Floor((vr - 2.0) / 0.5 + 1e-9), 31);
        double wVr = (vr - (2.0 + 0.5 * row)) / 0.5;

        double[] c = new double[8];
        for (int col = 0; col < 8; col++)
            c[col] = LogLerp(Fig10_11Cfs[row, col], Fig10_11Cfs[row + 1, col], wVr);

        double wI = Math.Clamp((i2hOver3 - 0.12) / 0.08, 0.0, 1.0);
        double sq3 = LogLerp(c[0], c[1], wI);     // 3:1:1
        double sq6 = LogLerp(c[2], c[3], wI);     // 6:1:1 to 9:1:1
        double rect12 = LogLerp(c[4], c[5], wI);  // 6:1:2 (d/b = 2)
        double rect21 = LogLerp(c[6], c[7], wI);  // 6:2:1 (d/b = 0.5)

        double wHb = Math.Clamp((hOverB - 3.0) / 3.0, 0.0, 1.0);
        double sqSection = LogLerp(sq3, sq6, wHb);

        double db = Math.Clamp(dOverB, 0.5, 2.0);
        double cfs = db >= 1.0
            ? LogLerp(sqSection, rect12, db - 1.0)
            : LogLerp(sqSection, rect21, (1.0 - db) / 0.5);

        trace?.Add(string.Create(CultureInfo.InvariantCulture,
            $"Vr={reducedVelocityVr:F2} (clamped {vr:F2}), I(2h/3)={i2hOver3:F4} (wI={wI:F3})"));
        trace?.Add(string.Create(CultureInfo.InvariantCulture,
            $"Fig. 10 Square 3:1:1={sq3:G4}, 6:1:1..9:1:1={sq6:G4} -> at h/b={hOverB:F2}: {sqSection:G4}"));
        trace?.Add(string.Create(CultureInfo.InvariantCulture,
            $"Fig. 11 6:1:2={rect12:G4}, 6:2:1={rect21:G4} -> at d/b={db:F2}: Cfs={cfs:G5}"));
        return cfs;
    }
}
