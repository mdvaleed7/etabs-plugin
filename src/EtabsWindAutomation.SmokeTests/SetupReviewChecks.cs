using CSiNET8PluginExample1;

internal static class SetupReviewChecks
{
    internal static void Run()
    {
        static void Verify(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException($"Setup review failed • {name}");
        }
        var cfg = new BuildingConfig { Zone = SeismicZone.III, R = 5, SoilType = SiteClass.Type_II_Medium, Importance = ImportanceFactor.Cat_III_Normal };
        var profile = new SetupReviewMath.ModifierProfile("Beam", "Tall SLS", .7m, 1, 1, .25m, false);
        profile.Validate();
        // Compatibility torsion J = 0.01 must be allowed (>= 0.001), while < 0.001 or 0 must be rejected
        (profile with { Torsion = .01m }).Validate();
        var json = System.Text.Json.JsonSerializer.Serialize(profile);
        Verify(System.Text.Json.JsonSerializer.Deserialize<SetupReviewMath.ModifierProfile>(json) == profile, "Modifier settings round trip");
        try { (profile with { Shear = .0005m }).Validate(); throw new Exception("Out of range shear accepted."); }
        catch (InvalidDataException) { }
        Verify(SetupReviewMath.OrthogonalAngles(320) == (320, 50) && SetupReviewMath.OrthogonalAngles(-35) == (-35, 55), "Rotated excitation pair");
        Verify(Math.Abs(SetupReviewMath.HorizontalCoefficient(cfg, 2) - .01088) < 1e-12, "Medium soil static ordinate");
        Verify(Math.Abs(SetupReviewMath.VerticalAcceleration(cfg, 2.5, .001) - 261.5106666667) < 1e-8, "Vertical acceleration in mm/s²");
        Verify(SetupReviewMath.SuggestModes(2) == 12 && SetupReviewMath.SuggestModes(40) == 120 && SetupReviewMath.SuggestModes(110) == 300, "Mode bounds");
        SetupReviewMath.CheckModes(1, 20, true, ["UX", "UY", "RZ"]);
        try { SetupReviewMath.CheckModes(1, 20, true, []); throw new Exception("Empty Ritz vectors accepted."); }
        catch (ArgumentException) { }
        Verify(SetupReviewMath.ScaleUp(-1000, 800, 100) == 1.25 && SetupReviewMath.ScaleUp(800, 1000, 100) == 1, "Base shear factors");
        Verify(SetupReviewMath.IsAligned("U1", "Global", -90, "FY") && SetupReviewMath.IsAligned("U2", "GLOBAL", 90, "FX")
            && !SetupReviewMath.IsAligned("U1", "Global", 30, "FX") && !SetupReviewMath.IsAligned("U3", "Global", 0, "FY")
            && !SetupReviewMath.IsAligned("U1", "Local", 0, "FX"), "Global scale pairing");
        try { SetupReviewMath.ScaleUp(1000, 0, 100); throw new Exception("Zero dynamic shear accepted."); }
        catch (ArgumentException) { }
        Verify(SetupReviewMath.Bending("Beam", "Tall SLS") == .7 && SetupReviewMath.Bending("Slab", "Tall ULS") == .25, "Reference stiffness sets");
        // IS 16700:2023 Table 5 & Table 6 Upper/Lower Bound presets + double-cracking detection
        var ubSlab = SetupReviewMath.ModifierPreset("Slab", "Tall Upper Bound");
        var lbWall = SetupReviewMath.ModifierPreset("Wall", "Tall Lower Bound");
        Verify(ubSlab == new SetupReviewMath.ModifierPresetValues(.5, .5, .5, 1, true) &&
               lbWall == new SetupReviewMath.ModifierPresetValues(.15, .15, .15, 1, false),
               "IS 16700:2023 Table 6 Upper/Lower Bound presets");
        double[] shellBase = [1, 1, 1, 1, 1, 1, 1, 1, .9, .95];
        var slabLb = SetupReviewMath.Modifiers(shellBase, "Slab", false, lbWall.Bending, lbWall.Axial, lbWall.Shear, 1, false, true);
        Verify(slabLb.SequenceEqual([.15, .15, .15, .15, .15, .15, 1, 1, .9, .95]), "Table 6 lower-bound slab F11..M12 = 0.15 preserving mass/weight");
        var wallUb = SetupReviewMath.Modifiers(shellBase, "Wall", false, .5, .5, .5, 1, false, false);
        Verify(wallUb.SequenceEqual([.5, .5, .5, .5, .5, .5, 1, 1, .9, .95]), "Table 6 upper-bound wall F11..M12 = 0.50 preserving mass/weight");
        double[] input = [1, 1, 1, 1, 1, 1, .55, .88];
        var frame = SetupReviewMath.Modifiers(input, "Beam", false, .35, 1, .75, .01, false, false);
        Verify(frame.SequenceEqual([1, .75, .75, .01, .35, .35, .55, .88]) && input[4] == 1, "Frame axes, J=0.01 torsion release and preservation");
        Verify(SetupReviewMath.HasDoubleReduction(frame, frame, true) &&
               !SetupReviewMath.HasDoubleReduction(input, frame, true) &&
               Math.Abs(SetupReviewMath.EffectiveProduct(frame, frame)[5] - 0.1225) < 1e-12,
               "Double-cracking detection (0.35 x 0.35 = 0.1225)");
        Verify(SetupReviewMath.Modifiers(frame, "Beam", true, 1, 1, 1, 1, false, false).SequenceEqual(input), "Reset stiffness only");
        double[] wall = [1, 1, 1, .5, .6, .7, .8, .9, 1, 1];
        Verify(SetupReviewMath.Modifiers(wall, "Wall", false, .7, 1, .4, 1, true, false)
            .SequenceEqual([.7, .7, .4, .5, .6, .7, .8, .9, 1, 1]), "Membrane wall preserves unused bending factors");

        // ACI 318-19 Table 6.6.3.1.1(a)/(b) & TBI Backstay presets
        Verify(SetupReviewMath.ModifierPreset("Beam", "ACI 318 ULS (Cracked Wall)") == new SetupReviewMath.ModifierPresetValues(.35, 1, 1, 1, false) &&
               SetupReviewMath.ModifierPreset("Column", "ACI 318 ULS (Cracked Wall)") == new SetupReviewMath.ModifierPresetValues(.7, 1, 1, 1, false) &&
               SetupReviewMath.ModifierPreset("Wall", "ACI 318 ULS (Cracked Wall)") == new SetupReviewMath.ModifierPresetValues(.35, 1, 1, 1, false) &&
               SetupReviewMath.ModifierPreset("Wall", "ACI 318 ULS (Uncracked Wall)") == new SetupReviewMath.ModifierPresetValues(.7, 1, 1, 1, false) &&
               SetupReviewMath.ModifierPreset("Slab", "ACI 318 ULS (Cracked Wall)") == new SetupReviewMath.ModifierPresetValues(.25, 1, 1, 1, false) &&
               SetupReviewMath.ModifierPreset("Beam", "ACI 318 SLS") == new SetupReviewMath.ModifierPresetValues(.5, 1, 1, 1, false) &&
               SetupReviewMath.ModifierPreset("Column", "ACI 318 SLS") == new SetupReviewMath.ModifierPresetValues(1, 1, 1, 1, false) &&
               SetupReviewMath.ModifierPreset("Slab", "ACI 318 SLS") == new SetupReviewMath.ModifierPresetValues(.35, 1, 1, 1, false) &&
               SetupReviewMath.ModifierPreset("Slab", "ACI Backstay Upper") == new SetupReviewMath.ModifierPresetValues(.5, .5, .5, 1, true) &&
               SetupReviewMath.ModifierPreset("Wall", "ACI Backstay Lower") == new SetupReviewMath.ModifierPresetValues(.15, .15, .15, 1, false),
               "ACI 318-19 & TBI Backstay modifier presets");
        new SetupReviewMath.ModifierProfile("Wall", "ACI 318 ULS (Cracked Wall)", .35m, 1, 1, 1, false).Validate();

        // Eurocode — EN 1998-1 Cl. 4.3.1(7) & EN 1992-1-1 presets
        Verify(SetupReviewMath.ModifierPreset("Beam", "Eurocode 8 ULS") == new SetupReviewMath.ModifierPresetValues(.5, 1, .5, 1, false) &&
               SetupReviewMath.ModifierPreset("Wall", "Eurocode 8 ULS") == new SetupReviewMath.ModifierPresetValues(.5, 1, .5, 1, false) &&
               SetupReviewMath.ModifierPreset("Beam", "Eurocode 2 SLS") == new SetupReviewMath.ModifierPresetValues(.7, 1, 1, 1, false) &&
               SetupReviewMath.ModifierPreset("Column", "Eurocode 2 SLS") == new SetupReviewMath.ModifierPresetValues(.9, 1, 1, 1, false) &&
               SetupReviewMath.ModifierPreset("Slab", "Eurocode 2 SLS") == new SetupReviewMath.ModifierPresetValues(.5, 1, 1, 1, false) &&
               SetupReviewMath.ModifierPreset("Slab", "Eurocode Lower Bound") == new SetupReviewMath.ModifierPresetValues(.2, .2, .2, 1, true),
               "Eurocode 2/8 stiffness modifier presets");
        new SetupReviewMath.ModifierProfile("Column", "Eurocode 8 ULS", .5m, 1, .5m, 1, false).Validate();
    }
}
