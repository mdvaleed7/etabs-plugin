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

    // Aerodynamic roughness length z0 (m) — IS 875 (Part 3):2015 Cl. 6.3.2.1 (a)-(d)
    private static readonly double[] RoughnessZ0 = [0.002, 0.02, 0.2, 2.0];

    // Fig. 4A (h/b >= 1) & Fig. 4B (h/b < 1): Force coefficient Cf for rectangular clad buildings
    // 4x-zoom pixel-verified directly against official BIS IS 875 (Part 3):2015 Fig. 4A & 4B scans:
    //   • 14 a/b stations incl. exact vortex peak (0.67) and concave descending shoulder (0.80)
    //   • Monotonic right-edge values at a/b = 3.0 (0.91 -> 0.95 -> 1.01 -> 1.10 -> 1.15 -> 1.22 -> 1.28)
    //   • Row 7 is the exact h/b = +infinity asymptote, interpolated linearly in reciprocal b/h = 1/(h/b) for h/b > 20.
    private static readonly double[] Fig4FiniteHB = [0.25, 0.5, 1.0, 3.0, 5.0, 10.0, 20.0];
    private static readonly double[] Fig4AB = [0.0, 0.25, 0.5, 0.67, 0.80, 1.0, 1.25, 1.5, 1.75, 2.0, 2.25, 2.5, 2.75, 3.0];
    private static readonly double[,] Fig4Cf =
    {
        { 1.20, 1.20, 1.20, 1.20, 1.20, 1.20, 1.20, 1.18, 1.14, 1.10, 1.06, 1.04, 1.01, 1.00 }, // h/b = 0.25 (Fig. 4B)
        { 1.14, 1.16, 1.18, 1.20, 1.19, 1.16, 1.10, 1.04, 1.00, 0.97, 0.95, 0.93, 0.92, 0.91 }, // h/b = 0.50 (Fig. 4B)
        { 1.14, 1.17, 1.22, 1.25, 1.25, 1.22, 1.16, 1.10, 1.05, 1.01, 0.99, 0.96, 0.95, 0.95 }, // h/b = 1.00 (Fig. 4A)
        { 1.24, 1.27, 1.33, 1.35, 1.34, 1.30, 1.23, 1.17, 1.12, 1.08, 1.05, 1.02, 1.01, 1.01 }, // h/b = 3.00 (Fig. 4A)
        { 1.32, 1.36, 1.44, 1.48, 1.47, 1.40, 1.31, 1.26, 1.21, 1.17, 1.14, 1.12, 1.11, 1.10 }, // h/b = 5.00 (Fig. 4A)
        { 1.49, 1.62, 1.82, 1.92, 1.87, 1.75, 1.60, 1.48, 1.39, 1.31, 1.27, 1.22, 1.18, 1.15 }, // h/b = 10.0 (Fig. 4A)
        { 1.75, 1.94, 2.28, 2.50, 2.33, 2.02, 1.81, 1.66, 1.54, 1.44, 1.35, 1.29, 1.25, 1.22 }, // h/b = 20.0 (Fig. 4A)
        { 1.86, 2.08, 2.45, 2.77, 2.52, 2.17, 1.95, 1.79, 1.66, 1.55, 1.46, 1.39, 1.33, 1.28 }  // h/b = inf  (Fig. 4A)
    };

    // Figs. 10 & 11: Cross-wind force spectrum coefficient Cfs vs Vr = 2.00..18.00 (0.25 step, 65 stations)
    // Visually verified at 400 DPI (3x zoom) directly against Official BIS IS 875 (Part 3):2015 Figs. 10 & 11 scans
    // (preserving the narrow 6:2:1 spike crest at Vr = 8.75-9.00, clean dashed I=0.20 branches, and exact Vr = 2.0/18.0 tips).
    // Columns: 0=3:1:1 I=0.12, 1=3:1:1 I=0.20, 2=6:1:1..9:1:1 I=0.12, 3=6:1:1..9:1:1 I=0.20,
    //          4=6:1:2 I=0.12, 5=6:1:2 I=0.20, 6=6:2:1 I=0.12, 7=6:2:1 I=0.20
    private static readonly double[,] Fig10_11Cfs =
    {
        { 0.00050, 0.00203, 0.00050, 0.00203, 0.00031, 0.00068, 0.00031, 0.00058 }, // Vr= 2.00
        { 0.00060, 0.00224, 0.00060, 0.00224, 0.00040, 0.00082, 0.00035, 0.00061 }, // Vr= 2.25
        { 0.00072, 0.00249, 0.00072, 0.00249, 0.00050, 0.00100, 0.00039, 0.00063 }, // Vr= 2.50
        { 0.00086, 0.00277, 0.00086, 0.00280, 0.00064, 0.00121, 0.00043, 0.00066 }, // Vr= 2.75
        { 0.00103, 0.00308, 0.00103, 0.00326, 0.00079, 0.00141, 0.00048, 0.00072 }, // Vr= 3.00
        { 0.00125, 0.00340, 0.00125, 0.00381, 0.00093, 0.00165, 0.00054, 0.00086 }, // Vr= 3.25
        { 0.00151, 0.00370, 0.00151, 0.00446, 0.00103, 0.00192, 0.00061, 0.00101 }, // Vr= 3.50
        { 0.00182, 0.00402, 0.00182, 0.00522, 0.00121, 0.00222, 0.00069, 0.00115 }, // Vr= 3.75
        { 0.00220, 0.00431, 0.00220, 0.00607, 0.00140, 0.00252, 0.00078, 0.00130 }, // Vr= 4.00
        { 0.00267, 0.00474, 0.00267, 0.00704, 0.00159, 0.00283, 0.00089, 0.00144 }, // Vr= 4.25
        { 0.00323, 0.00512, 0.00323, 0.00822, 0.00179, 0.00318, 0.00102, 0.00161 }, // Vr= 4.50
        { 0.00391, 0.00566, 0.00391, 0.00957, 0.00201, 0.00349, 0.00118, 0.00178 }, // Vr= 4.75
        { 0.00473, 0.00616, 0.00473, 0.01100, 0.00226, 0.00390, 0.00136, 0.00203 }, // Vr= 5.00
        { 0.00574, 0.00671, 0.00574, 0.01265, 0.00253, 0.00424, 0.00158, 0.00230 }, // Vr= 5.25
        { 0.00695, 0.00726, 0.00695, 0.01464, 0.00280, 0.00475, 0.00185, 0.00255 }, // Vr= 5.50
        { 0.00815, 0.00795, 0.00865, 0.01703, 0.00309, 0.00512, 0.00218, 0.00272 }, // Vr= 5.75
        { 0.00946, 0.00868, 0.01084, 0.02005, 0.00342, 0.00571, 0.00260, 0.00305 }, // Vr= 6.00
        { 0.01104, 0.00916, 0.01357, 0.02377, 0.00377, 0.00628, 0.00312, 0.00373 }, // Vr= 6.25
        { 0.01292, 0.00968, 0.01684, 0.02726, 0.00414, 0.00703, 0.00378, 0.00460 }, // Vr= 6.50
        { 0.01498, 0.01023, 0.02092, 0.03044, 0.00453, 0.00760, 0.00463, 0.00549 }, // Vr= 6.75
        { 0.01744, 0.01082, 0.02594, 0.03467, 0.00492, 0.00824, 0.00583, 0.00652 }, // Vr= 7.00
        { 0.01989, 0.01134, 0.03228, 0.03963, 0.00528, 0.00892, 0.00748, 0.00794 }, // Vr= 7.25
        { 0.02184, 0.01185, 0.04034, 0.04490, 0.00571, 0.00957, 0.00981, 0.00987 }, // Vr= 7.50
        { 0.02332, 0.01239, 0.04994, 0.05094, 0.00615, 0.01027, 0.01321, 0.01248 }, // Vr= 7.75
        { 0.02452, 0.01290, 0.06152, 0.05866, 0.00662, 0.01097, 0.01835, 0.01532 }, // Vr= 8.00
        { 0.02536, 0.01341, 0.07874, 0.06489, 0.00708, 0.01173, 0.02754, 0.01784 }, // Vr= 8.25
        { 0.02587, 0.01390, 0.09181, 0.06746, 0.00755, 0.01252, 0.04492, 0.02298 }, // Vr= 8.50
        { 0.02628, 0.01435, 0.09781, 0.06880, 0.00805, 0.01309, 0.06090, 0.03040 }, // Vr= 8.75
        { 0.02632, 0.01480, 0.09906, 0.06946, 0.00855, 0.01384, 0.06163, 0.03093 }, // Vr= 9.00
        { 0.02607, 0.01518, 0.09358, 0.06921, 0.00904, 0.01464, 0.04920, 0.02719 }, // Vr= 9.25
        { 0.02555, 0.01555, 0.08350, 0.06648, 0.00955, 0.01573, 0.03793, 0.02298 }, // Vr= 9.50
        { 0.02496, 0.01592, 0.07805, 0.06286, 0.01008, 0.01641, 0.02947, 0.01999 }, // Vr= 9.75
        { 0.02432, 0.01613, 0.07154, 0.05993, 0.01063, 0.01739, 0.02327, 0.01718 }, // Vr=10.00
        { 0.02371, 0.01622, 0.06624, 0.05735, 0.01116, 0.01830, 0.01895, 0.01536 }, // Vr=10.25
        { 0.02311, 0.01630, 0.05998, 0.05508, 0.01179, 0.01924, 0.01558, 0.01426 }, // Vr=10.50
        { 0.02256, 0.01641, 0.05443, 0.05306, 0.01241, 0.01999, 0.01297, 0.01283 }, // Vr=10.75
        { 0.02203, 0.01631, 0.05090, 0.05080, 0.01297, 0.02094, 0.01097, 0.01114 }, // Vr=11.00
        { 0.02148, 0.01621, 0.04921, 0.04812, 0.01341, 0.02154, 0.00945, 0.00967 }, // Vr=11.25
        { 0.02081, 0.01602, 0.04658, 0.04534, 0.01396, 0.02237, 0.00823, 0.00842 }, // Vr=11.50
        { 0.02073, 0.01583, 0.04335, 0.04276, 0.01456, 0.02337, 0.00718, 0.00734 }, // Vr=11.75
        { 0.02050, 0.01552, 0.04049, 0.04075, 0.01517, 0.02422, 0.00639, 0.00653 }, // Vr=12.00
        { 0.01971, 0.01526, 0.03787, 0.03929, 0.01570, 0.02498, 0.00577, 0.00601 }, // Vr=12.25
        { 0.01862, 0.01500, 0.03556, 0.03850, 0.01621, 0.02608, 0.00532, 0.00557 }, // Vr=12.50
        { 0.01755, 0.01444, 0.03332, 0.03692, 0.01674, 0.02677, 0.00472, 0.00508 }, // Vr=12.75
        { 0.01681, 0.01397, 0.03118, 0.03540, 0.01729, 0.02734, 0.00414, 0.00462 }, // Vr=13.00
        { 0.01591, 0.01338, 0.02919, 0.03397, 0.01782, 0.02843, 0.00363, 0.00426 }, // Vr=13.25
        { 0.01524, 0.01297, 0.02743, 0.03260, 0.01830, 0.02925, 0.00330, 0.00392 }, // Vr=13.50
        { 0.01453, 0.01258, 0.02574, 0.03127, 0.01881, 0.02980, 0.00300, 0.00361 }, // Vr=13.75
        { 0.01386, 0.01222, 0.02417, 0.03000, 0.01931, 0.03067, 0.00273, 0.00341 }, // Vr=14.00
        { 0.01325, 0.01180, 0.02271, 0.02888, 0.01982, 0.03194, 0.00250, 0.00319 }, // Vr=14.25
        { 0.01265, 0.01145, 0.02143, 0.02780, 0.02028, 0.03260, 0.00230, 0.00299 }, // Vr=14.50
        { 0.01209, 0.01110, 0.02023, 0.02683, 0.02076, 0.03337, 0.00212, 0.00276 }, // Vr=14.75
        { 0.01152, 0.01062, 0.01916, 0.02590, 0.02112, 0.03404, 0.00196, 0.00259 }, // Vr=15.00
        { 0.01096, 0.01023, 0.01815, 0.02493, 0.02148, 0.03460, 0.00182, 0.00241 }, // Vr=15.25
        { 0.01045, 0.00991, 0.01718, 0.02400, 0.02179, 0.03520, 0.00170, 0.00229 }, // Vr=15.50
        { 0.00999, 0.00952, 0.01622, 0.02329, 0.02217, 0.03565, 0.00158, 0.00218 }, // Vr=15.75
        { 0.00952, 0.00889, 0.01534, 0.02260, 0.02251, 0.03615, 0.00148, 0.00206 }, // Vr=16.00
        { 0.00896, 0.00841, 0.01455, 0.02184, 0.02285, 0.03627, 0.00139, 0.00196 }, // Vr=16.25
        { 0.00840, 0.00809, 0.01379, 0.02110, 0.02309, 0.03670, 0.00131, 0.00186 }, // Vr=16.50
        { 0.00797, 0.00769, 0.01309, 0.02021, 0.02334, 0.03720, 0.00124, 0.00177 }, // Vr=16.75
        { 0.00760, 0.00724, 0.01244, 0.01956, 0.02349, 0.03770, 0.00117, 0.00169 }, // Vr=17.00
        { 0.00720, 0.00696, 0.01181, 0.01892, 0.02387, 0.03800, 0.00110, 0.00162 }, // Vr=17.25
        { 0.00679, 0.00676, 0.01118, 0.01831, 0.02424, 0.03830, 0.00105, 0.00157 }, // Vr=17.50
        { 0.00643, 0.00636, 0.01057, 0.01778, 0.02445, 0.03865, 0.00102, 0.00154 }, // Vr=17.75
        { 0.00610, 0.00600, 0.01000, 0.01730, 0.02450, 0.03900, 0.00100, 0.00150 }  // Vr=18.00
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
    /// IS 875 (Part 3):2015 Cl. 6.4 hourly mean wind speed factor k2,i (z0 per Cl. 6.3.2.1).
    /// Applies lower height clamp (10 m for Cat 1-3; 30 m when strictCat4Clamp=true for Cat 4) so ln(z/z0) stays physical.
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

    /// <summary>
    /// IS 875 (Part 3):2015 Fig. 4A/4B bilinear interpolation for clad rectangular building Cf(h/b, a/b).
    /// For h/b &gt; 20, interpolates smoothly toward the h/b = ∞ asymptote linearly in reciprocal b/h = 1/(h/b):
    ///   w_inf = (1/20 - 1/(h/b)) / (1/20) = 1 - 20/(h/b).
    /// </summary>
    public static double ForceCoefficientFig4(double hOverB, double dOverB)
    {
        double ab = Math.Clamp(dOverB, 0.0, 3.0);
        int j = FindBracket(Fig4AB, ab);
        double wx = (ab - Fig4AB[j]) / (Fig4AB[j + 1] - Fig4AB[j]);

        int i;
        double wy;
        if (double.IsPositiveInfinity(hOverB))
        {
            i = 6; // bracket [20, inf]
            wy = 1.0;
        }
        else
        {
            double hb = Math.Max(hOverB, Fig4FiniteHB[0]);
            if (hb >= 20.0)
            {
                // Reciprocal b/h interpolation between h/b = 20 (b/h = 0.05) and h/b = inf (b/h = 0.0)
                i = 6;
                wy = Math.Clamp(1.0 - 20.0 / hb, 0.0, 1.0);
            }
            else
            {
                i = FindBracket(Fig4FiniteHB, hb);
                wy = (hb - Fig4FiniteHB[i]) / (Fig4FiniteHB[i + 1] - Fig4FiniteHB[i]);
            }
        }

        double top = (1.0 - wx) * Fig4Cf[i, j] + wx * Fig4Cf[i, j + 1];
        double bot = (1.0 - wx) * Fig4Cf[i + 1, j] + wx * Fig4Cf[i + 1, j + 1];
        return (1.0 - wy) * top + wy * bot;
    }

    /// <summary>
    /// IS 875 (Part 3):2015 Cl. 10.3 Figs. 10 &amp; 11 (65-station, 0.25-step Vr = 2.00..18.00) with
    /// AS/NZS 1170.2 Cl. 6.3 4-axis linear interpolation on log10(Cfs) across Vr, I(2h/3), h:b, and b:d.
    /// </summary>
    public static double CrossWindSpectrumCfs(double reducedVelocityVr, double i2hOver3, double hOverB, double dOverB, List<string>? trace = null)
    {
        double vr = Math.Clamp(reducedVelocityVr, 2.0, 18.0);
        int row = Math.Min((int)Math.Floor((vr - 2.0) / 0.25 + 1e-9), 63);
        double wVr = (vr - (2.0 + 0.25 * row)) / 0.25;

        double[] c = new double[8];
        for (int col = 0; col < 8; col++)
            c[col] = LogLerp(Fig10_11Cfs[row, col], Fig10_11Cfs[row + 1, col], wVr);

        double wI = Math.Clamp((i2hOver3 - 0.12) / 0.08, 0.0, 1.0);
        double sq3 = LogLerp(c[0], c[1], wI);     // 3:1:1
        double sq6 = LogLerp(c[2], c[3], wI);     // 6:1:1 to 9:1:1
        double rect12 = LogLerp(c[4], c[5], wI);  // 6:1:2 (b/d = 0.5, d/b = 2.0)
        double rect21 = LogLerp(c[6], c[7], wI);  // 6:2:1 (b/d = 2.0, d/b = 0.5)

        double wHb = Math.Clamp((hOverB - 3.0) / 3.0, 0.0, 1.0);
        double sqSection = LogLerp(sq3, sq6, wHb);

        // AS/NZS 1170.2 Cl. 6.3: linear interpolation on log10(Cfs) for intermediate b:d in [0.5, 2.0]
        double bOverD = dOverB > 1e-9 ? 1.0 / dOverB : 2.0;
        double bd = Math.Clamp(bOverD, 0.5, 2.0);
        double cfs = bd >= 1.0
            ? LogLerp(sqSection, rect21, bd - 1.0)          // square (b/d=1) -> 6:2:1 (b/d=2)
            : LogLerp(sqSection, rect12, (1.0 - bd) / 0.5); // square (b/d=1) -> 6:1:2 (b/d=0.5)

        trace?.Add(string.Create(CultureInfo.InvariantCulture,
            $"Vr={reducedVelocityVr:F2} (clamped {vr:F2}, 0.25-step BIS table), I(2h/3)={i2hOver3:F4} (wI={wI:F3})"));
        trace?.Add(string.Create(CultureInfo.InvariantCulture,
            $"Fig. 10 Square 3:1:1={sq3:G4}, 6:1:1..9:1:1={sq6:G4} -> at h/b={hOverB:F2}: {sqSection:G4}"));
        trace?.Add(string.Create(CultureInfo.InvariantCulture,
            $"Fig. 11 6:1:2 (b/d=0.5)={rect12:G4}, 6:2:1 (b/d=2.0)={rect21:G4} -> at b/d={bd:F3} (d/b={dOverB:F2}, AS/NZS 1170.2 Cl. 6.3 log10): Cfs={cfs:G5}"));
        return cfs;
    }
}
