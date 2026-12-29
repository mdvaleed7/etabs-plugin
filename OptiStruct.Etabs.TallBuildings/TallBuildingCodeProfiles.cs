namespace CSiNET8PluginExample1;

public enum TallCodeJurisdiction
{
    Indian_IS16700,
    US_ACI318_ASCE7,
    Eurocode_EC2_EC8
}

public enum IndianTallEditionBasis { CurrentDocumentsPending, Legacy2016Reference }

public enum TallStructuralSystem
{
    RcStructuralWallOrDual,
    RcMomentFrame
}

/// <summary>
/// Strictly isolated governing design code profile for tall concrete building automation.
/// Never mixes Indian (IS 16700:2023 / IS 1893:2016 / IS 13920:2016 / IS 456:2000),
/// US (ACI 318-19 / ASCE 7-22 / TBI), and Eurocode (EN 1992-1-1 / EN 1998-1) provisions.
/// </summary>
public sealed record TallCodeProfile(
    TallCodeJurisdiction Jurisdiction,
    string ProfileId,
    string DisplayName,
    string GoverningStandards,
    string AmendmentsNote,
    // Drift & Displacement limits
    double SeismicDriftLimit,
    double SeismicDriftAmplification,
    double WindStoryDriftLimit,
    double WindRoofDriftLimit,
    string SeismicDriftClause,
    string WindDriftClause,
    // Torsion & Soft-Storey
    bool TorsionUsesMaxOverMin,
    double TorsionIrregularityLimit,
    double TorsionExtremeLimit,
    string TorsionClause,
    double SoftStoreyRatioLimit,
    string SoftStoreyClause,
    // P-Delta Stability
    double PDeltaNoAmpLimit,
    double PDeltaMaxLimit,
    double PDeltaDriftFactor,
    string PDeltaClause,
    // Modal & Period & Base Shear
    double MinTotalModalMassRatio,
    double? MinFirstThreeModesRatio,
    double? MaxFundamentalPeriodSec,
    double? MinPeriodSeparationRatio,
    double? MaxTorsionToTransPeriodRatio,
    double DynamicToStaticBaseShearTarget,
    string ModalClause,
    string BaseShearClause,
    // Geometry & Overturning & Wall Density
    double MaxPlanAspectRatio,
    double MaxSlendernessHOverB,
    double MinOverturningFos,
    double? MinWallDensityPercent,
    string GeometryClause,
    // RC Capacity & Ductile Detailing Parameters
    double StrongColumnWeakBeamMinRatio,
    string ScwbClause,
    double MaxColumnAxialRatio,
    double MaxWallAxialRatio,
    double PhiFlexure,
    double PhiShear,
    double PhiCompressionTied,
    double GammaConcrete,
    double GammaRebar,
    double MinColumnRho,
    double MaxColumnRho,
    double MinWallWebRho,
    // Default Modifier Basis Names
    string UlsModifierBasis,
    string SlsModifierBasis,
    string UpperBoundModifierBasis,
    string LowerBoundModifierBasis)
{
    public IndianTallEditionBasis IndianEditionBasis { get; init; } = IndianTallEditionBasis.CurrentDocumentsPending;

    public static TallCodeProfile IndianStandards(
        string seismicZone = "III",
        TallStructuralSystem system = TallStructuralSystem.RcStructuralWallOrDual,
        IndianTallEditionBasis edition = IndianTallEditionBasis.CurrentDocumentsPending)
    {
        seismicZone = seismicZone?.Trim().ToUpperInvariant() ?? "";
        if (seismicZone is not ("II" or "III" or "IV" or "V")) throw new ArgumentException("This reference profile covers legacy zones II–V only; a current edition hazard basis requires separately reviewed inputs.");
        bool legacy = edition == IndianTallEditionBasis.Legacy2016Reference;
        double maxSlenderness = (system,seismicZone.Trim().ToUpperInvariant()) switch
        {
            // Table 2 distinguishes multiple wall/frame/tube systems. Generic wall/dual is not a qualified classification.
            (TallStructuralSystem.RcMomentFrame,"II") => 5.0,
            (TallStructuralSystem.RcMomentFrame,"III") => 4.0,
            _ => double.NaN
        };
        double? minWallPct = seismicZone.Trim().ToUpperInvariant() == "II" ? null : 2.0;

        return new(
            Jurisdiction: TallCodeJurisdiction.Indian_IS16700,
            ProfileId: $"IN_IS16700_2023_Z{seismicZone}_{edition}",
            DisplayName: $"Indian numerical reference ({edition}, zone {seismicZone})",
            GoverningStandards: legacy ? "Legacy project reference: IS 16700:2023 base text | IS 1893 (Part 1):2016 | IS 13920:2016 | IS 456:2000 | IS 875 (Part 3):2015" : "Current documents pending: IS 16700:2023 + Amendment 1 (2025); IS 1893 Parts 1 & 5:2025; approved project editions required",
            AmendmentsNote: "Base-edition numerical reference only; IS 16700 Amendment 1 (2025) and full project applicability pending; use separate issued-2025 modal/drift evidence review for verified Clauses 7.1.3.5, 7.2.2 and 8.3.3.2. Never present legacy arithmetic as current compliance.",
            SeismicDriftLimit: 0.004,
            SeismicDriftAmplification: 1.0,
            WindStoryDriftLimit: 1.0 / 500.0,
            WindRoofDriftLimit: 1.0 / 500.0,
            SeismicDriftClause: "IS 1893 (Part 1):2016 Cl. 7.11.1.1 & IS 16700:2023 Cl. 5.4.1 (<= 0.004h at PSF=1.0)",
            WindDriftClause: "IS 16700:2023 Cl. 5.4.1 multi-storey 20-year wind story/roof h/500; reviewed SLS stiffness required",
            TorsionUsesMaxOverMin: true,
            TorsionIrregularityLimit: 1.50,
            TorsionExtremeLimit: 1.50,
            TorsionClause: "IS 1893 (Part 1):2016 Table 5 (Delta_max/Delta_min <= 1.50 AND T_theta <= Tx, Ty)",
            SoftStoreyRatioLimit: 0.70,
            SoftStoreyClause: "IS 16700:2023 Cl. 5.3 adjacent stiffness screen only; strength and other irregularity criteria separately required",
            PDeltaNoAmpLimit: 0.10,
            PDeltaMaxLimit: 0.20,
            PDeltaDriftFactor: 1.0,
            PDeltaClause: "IS 16700:2023 Cl. 7.3.10, theta = P*design drift/(V*h*R) <= 0.2; reviewed concurrent inputs required",
            MinTotalModalMassRatio: 0.90,
            MinFirstThreeModesRatio: 0.65,
            MaxFundamentalPeriodSec: 8.0,
            MinPeriodSeparationRatio: seismicZone is "IV" or "V" ? 0.10 : null,
            MaxTorsionToTransPeriodRatio: 0.90,
            DynamicToStaticBaseShearTarget: 1.00,
            ModalClause: "Legacy IS 1893 (Part 1):2016 Table 6(vii) (first 3 >=65% in each principal direction; period separation IV/V only); total mass Cl. 7.7.5.2; IS 16700:2023 base text Cl. 5.5.1/5.5.2",
            BaseShearClause: "IS 1893:2016 reference scaling screen; IS 16700:2023 Table 4 minimum VB/W; adopted editions review",
            MaxPlanAspectRatio: 5.0,
            MaxSlendernessHOverB: maxSlenderness,
            MinOverturningFos: 1.50,
            MinWallDensityPercent: minWallPct,
            GeometryClause: "IS 16700:2023 Cl. 5.1.2/Table 2 and 5.2.2; overturning ratio is preliminary review, not statutory FOS",
            StrongColumnWeakBeamMinRatio: 1.40,
            ScwbClause: "IS 13920:2016 Cl. 7.2.1 (Sum Mc >= 1.4 * Sum Mb)",
            MaxColumnAxialRatio: 0.40,
            MaxWallAxialRatio: 0.30,
            PhiFlexure: 1.0,
            PhiShear: 1.0,
            PhiCompressionTied: 1.0,
            GammaConcrete: 1.50,
            GammaRebar: 1.15,
            MinColumnRho: 0.008,
            MaxColumnRho: 0.040,
            MinWallWebRho: 0.0025,
            UlsModifierBasis: "Tall ULS",
            SlsModifierBasis: "Tall SLS",
            UpperBoundModifierBasis: "Tall Upper Bound",
            LowerBoundModifierBasis: "Tall Lower Bound") { IndianEditionBasis = edition };
    }

    public static TallCodeProfile UsAciAsceStandards(
        double cd = 5.5,
        double importanceIe = 1.0,
        double driftLimit = 0.020)
    {
        double cdOverIe = cd / Math.Max(0.5, importanceIe);
        return new(
            Jurisdiction: TallCodeJurisdiction.US_ACI318_ASCE7,
            ProfileId: $"US_ACI318_19_ASCE7_22_Cd{cd:0.#}",
            DisplayName: $"US Standards (ACI 318-19 / ASCE 7-22, Cd={cd:0.#}, Ie={importanceIe:0.##})",
            GoverningStandards: "ACI 318-19 | ASCE/SEI 7-22 | TBI / LATBSDC Tall Building Guidelines",
            AmendmentsNote: "ACI 318-19 Table 6.6.3.1.1(a)/(b) stiffness modifiers & Ch. 18 SMF/SWS; ASCE 7-22 Ch. 12.",
            SeismicDriftLimit: driftLimit,
            SeismicDriftAmplification: cdOverIe,
            WindStoryDriftLimit: 1.0 / 400.0,
            WindRoofDriftLimit: 1.0 / 400.0,
            SeismicDriftClause: $"ASCE 7-22 Table 12.12-1 (Delta_a = Cd*delta_xe/Ie <= {driftLimit:0.###}h)",
            WindDriftClause: "ASCE 7-22 Appendix CC (Service wind drift <= H/400 to H/500)",
            TorsionUsesMaxOverMin: false,
            TorsionIrregularityLimit: 1.20,
            TorsionExtremeLimit: 1.40,
            TorsionClause: "ASCE 7-22 Table 12.3-1 Type 1 (Delta_max/Delta_avg > 1.20; more rules above 1.40)",
            SoftStoreyRatioLimit: 0.70,
            SoftStoreyClause: "ASCE 7-22 Table 12.3-2 (Type 1a: Ki < 0.70*K_{i+1} or < 0.80*3-storey avg)",
            PDeltaNoAmpLimit: 0.10,
            PDeltaMaxLimit: Math.Max(0.10, Math.Min(0.50 / Math.Max(1.0, cd), 0.25)), // 12.8.7: need not be taken less than 0.1
            PDeltaDriftFactor: 1.0, // ASCE 7-22 Eq. 12.8-16: Delta*Ie/Cd = (Cd*delta_xe/Ie)*Ie/Cd = delta_xe
            PDeltaClause: "ASCE 7-22 Cl. 12.8.7 (theta <= 0.10 no amp; theta_max = 0.5/(beta*Cd), at most 0.25 and not less than 0.10)",
            MinTotalModalMassRatio: 0.90,
            MinFirstThreeModesRatio: null,
            MaxFundamentalPeriodSec: null,
            MinPeriodSeparationRatio: null,
            MaxTorsionToTransPeriodRatio: null,
            DynamicToStaticBaseShearTarget: 1.00,
            ModalClause: "ASCE 7-22 Cl. 12.9.1.1 (>= 90% participating mass in each orthogonal direction)",
            BaseShearClause: "ASCE 7-22 Cl. 12.9.1.4 (Scale dynamic Vt up to 100% of static ELF base shear V)",
            MaxPlanAspectRatio: 5.0,
            MaxSlendernessHOverB: 10.0,
            MinOverturningFos: 1.50,
            MinWallDensityPercent: null,
            GeometryClause: "TBI / ASCE 7-22 Global Stability & Overturning (FOS >= 1.50; slenderness screening)",
            StrongColumnWeakBeamMinRatio: 1.20,
            ScwbClause: "ACI 318-19 Cl. 18.7.3.2 (Sum Mnc >= 1.2 * Sum Mnb)",
            MaxColumnAxialRatio: 0.35, // Practical tall-building ductile axial screening (ACI 318-19 Cl. 18.7.5.4 high axial > 0.3*Ag*f'c)
            MaxWallAxialRatio: 0.35,
            PhiFlexure: 0.90,
            PhiShear: 0.75,
            PhiCompressionTied: 0.65,
            GammaConcrete: 1.0,
            GammaRebar: 1.0,
            MinColumnRho: 0.010,
            MaxColumnRho: 0.060,
            MinWallWebRho: 0.0025,
            UlsModifierBasis: "ACI 318 ULS (Cracked Wall)",
            SlsModifierBasis: "ACI 318 SLS",
            UpperBoundModifierBasis: "ACI Backstay Upper",
            LowerBoundModifierBasis: "ACI Backstay Lower");
    }

    public static TallCodeProfile EurocodeStandards(
        double behaviourFactorQ = 3.9,
        double driftReductionNu = 0.50,
        double damageDriftLimit = 0.005)
    {
        return new(
            Jurisdiction: TallCodeJurisdiction.Eurocode_EC2_EC8,
            ProfileId: $"EU_EN1992_EN1998_DCM_q{behaviourFactorQ:0.#}",
            DisplayName: $"Eurocode Standards (EN 1992-1-1 / EN 1998-1 DCM, q={behaviourFactorQ:0.#}, nu={driftReductionNu:0.##})",
            GoverningStandards: "EN 1992-1-1:2004 (Eurocode 2) | EN 1998-1:2004 (Eurocode 8 DCM) | EN 1991-1-4 (Wind)",
            AmendmentsNote: "EN 1998-1 Cl. 4.3.1(7) 0.50 cracked stiffness, Cl. 4.4.2.2 P-Delta, Cl. 4.4.3.2 drift, Cl. 5.4 DCM.",
            SeismicDriftLimit: damageDriftLimit,
            SeismicDriftAmplification: behaviourFactorQ * driftReductionNu,
            WindStoryDriftLimit: 1.0 / 400.0,
            WindRoofDriftLimit: 1.0 / 500.0,
            SeismicDriftClause: $"EN 1998-1 Cl. 4.4.3.2 (dr * nu <= {damageDriftLimit:0.###}h; dr = qd * dre)",
            WindDriftClause: "EN 1990 / EN 1991-1-4 National Annex SLS wind drift (Story <= h/400; Roof <= H/500)",
            TorsionUsesMaxOverMin: false,
            TorsionIrregularityLimit: 1.20,
            TorsionExtremeLimit: 1.40,
            TorsionClause: "Screening value 1.20, not a limit of EN 1998-1. Cl. 4.2.3.2(6) asks for eo <= 0.30 r and r >= ls instead",
            SoftStoreyRatioLimit: 0.70,
            SoftStoreyClause: "Screening value 70%, not a limit of EN 1998-1. Cl. 4.2.3.3 asks for no abrupt change and gives no number",
            PDeltaNoAmpLimit: 0.10,
            PDeltaMaxLimit: 0.20, // <=0.10 ignore, 0.10-0.20 amplify 1/(1-theta), >0.20 nonlinear required, >0.30 prohibited
            PDeltaDriftFactor: behaviourFactorQ, // EN 1998-1 Cl. 4.4.2.2 Eq. 4.28: dr = qd * dre (without SLS nu reduction)
            PDeltaClause: "EN 1998-1 Cl. 4.4.2.2(2) (theta = P*q*dre/(V*h); <= 0.10 ignore; <= 0.20 amplify 1/(1-theta); > 0.30 prohibited)",
            MinTotalModalMassRatio: 0.90,
            MinFirstThreeModesRatio: null,
            MaxFundamentalPeriodSec: null,
            MinPeriodSeparationRatio: null,
            MaxTorsionToTransPeriodRatio: null,
            DynamicToStaticBaseShearTarget: double.NaN,
            ModalClause: "EN 1998-1 Cl. 4.3.3.3.1(3) (>= 90% effective modal mass in each direction)",
            BaseShearClause: "Unverified 85% dynamic/static rule withheld; adopted EN 1998 and National Annex required",
            MaxPlanAspectRatio: 4.0, // EN 1998-1 Cl. 4.2.3.2(5): Lmax/Lmin <= 4 for plan regularity
            MaxSlendernessHOverB: 9.0,
            MinOverturningFos: 1.50,
            MinWallDensityPercent: null,
            GeometryClause: "EN 1998-1 Cl. 4.2.3.2(5) (Plan slenderness L/B <= 4.0 for regularity) & EN 1990 EQU stability",
            StrongColumnWeakBeamMinRatio: 1.30,
            ScwbClause: "EN 1998-1 Cl. 4.4.2.3(4) (Sum MRc >= 1.3 * Sum MRb)",
            MaxColumnAxialRatio: 0.65, // vd = NEd / (Ac * fcd) <= 0.65 DCM (EN 1998-1 Cl. 5.4.3.2.1(3))
            MaxWallAxialRatio: 0.40,   // vd <= 0.40 DCM (EN 1998-1 Cl. 5.4.3.4.1(2))
            PhiFlexure: 1.0,
            PhiShear: 1.0,
            PhiCompressionTied: 1.0,
            GammaConcrete: 1.50,
            GammaRebar: 1.15,
            MinColumnRho: 0.010,
            MaxColumnRho: 0.040,
            MinWallWebRho: 0.0020,
            UlsModifierBasis: "Eurocode 8 ULS",
            SlsModifierBasis: "Eurocode 2 SLS",
            UpperBoundModifierBasis: "Eurocode Upper Bound",
            LowerBoundModifierBasis: "Eurocode Lower Bound");
    }

    public static void EnsureSingleJurisdiction(params TallCodeProfile[] profiles)
    {
        if (profiles.Length == 0) throw new ArgumentException("At least one design code profile is required.");
        var j0 = profiles[0].Jurisdiction;
        foreach (var p in profiles)
        {
            if (p.Jurisdiction != j0)
                throw new InvalidOperationException(
                    $"Jurisdiction isolation violation: cannot mix '{j0}' with '{p.Jurisdiction}'. Run each jurisdiction separately.");
        }
    }
}
