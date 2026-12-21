using static CSiNET8PluginExample1.DetailEngine;

internal static class DetailChecks
{
    internal static void Run()
    {
        static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        var beam = new BeamInput("B1", 300, 500, 6000,
            [new(1500, 600, 300, 900), new(2100, 310, 355, 150), new(4500, 340, 360, 800)]);
        var options = new Options { MinThrough = 16, MaxThrough = 16, LayerLimit = 2, MinExtra = 16, MaxExtra = 16 };
        var trial = Draft(beam, options);
        Check(trial.Top.Through.N == 2 && trial.Top.Extra[0].N == 1 && trial.Top.Extra[1].N == 0 &&
            Math.Abs(trial.Top.Provided(0) - 192 * Math.PI) < 1e-8 &&
            Math.Abs(trial.Bottom.Provided(1) - 128 * Math.PI) < 1e-8, "Wrong through or extra layer.");
        Check(trial.Pitch.SequenceEqual([100, 150, 100]) && Math.Abs(trial.ProvidedShear(0) - 320 * Math.PI) < 1e-8,
            "Wrong pitch or area per metre.");
        Segment[] floor = [new(0, "b", "a", 1, 0, 0, 0), new(1, "b", "c", 1, 0, 2, 0),
            new(2, "d", "c", 3, 0, 2, 0), new(3, "c", "e", 2, 0, 2, 1), new(4, "d2", "f", 3, 0, 4, 0)];
        Check(LineThrough(floor, 1).SequenceEqual([(0, true), (1, false), (2, true)]),
            "Line detection lost reversed spans or crossed a disconnected joint.");
        try
        {
            LineThrough([..floor, new(5, "c", "g", 2, 0, 5, 0)], 1);
            throw new InvalidOperationException("Ambiguous continuation was accepted.");
        }
        catch (InvalidDataException) { }
        var second = beam with { Mark = "B2", Reversed = true, Rows = beam.Rows.Select(s => s with { Top = 620d }).ToArray() };
        var common = DraftLine([beam, second], new Options { LayerLimit = 2, MaxThrough = 20, SidePitch = 150 });
        Check(common.All(t => t.Top.Through == new Bars(2, 20) && t.Side == new Bars(2, 12)) &&
            Math.Abs(common[1].SideLevels[1] - common[1].SideLevels[0] - 410d / 3) < 1e-8 &&
            common[0].Spaces(0) == 15 && common[0].LinkStep(1) == 150, "Shared bars, side pitch or link count.");
        var tight = Draft(beam with { Rows = beam.Rows.Select(s => s with { Shear = 900d }).ToArray() }, options);
        Check(tight.Pitch[1] == 100 && tight.Notice.Contains("tightened"), "Reduced link pitch should be disclosed.");
        foreach (var invalid in new[] { beam with { Width = 150 }, beam with { Rows = [beam.Rows[0], beam.Rows[2]] },
            beam with { Rows = [beam.Rows[0] with { Error = "Failed" }, beam.Rows[1], beam.Rows[2]] } })
        {
            try { Draft(invalid, options); throw new InvalidOperationException("Invalid detail accepted."); }
            catch (InvalidDataException) { }
        }

        var cage = Layout(400, 500, 3, 4, 20, 32, 8, 3000, 500, 65, 200, false);
        Check(cage.Bars == 10 && cage.Ties == 3 && cage.Levels.Length == 27 && cage.EndSpacing == 62.5 &&
            cage.MidSpacing == 200 && cage.CoreB == 336 && cage.ClearX == 130 &&
            Math.Abs(cage.MainArea - 1000 * Math.PI) < 1e-8, "Cage geometry or spacing error.");
        Check(Layout(400, 500, 3, 4, 20, 32, 8, 3000, 500, 100, 200, true).Levels.Length == 31,
            "Full height hoop layout error.");
        Check(cage.CrossTies.SequenceEqual([(1, 6), (3, 9), (4, 8)]), "Incorrect crosstie pairing.");
        var round = Layout(400, 400, 0, 0, 20, 32, 8, 3000, 500, 100, 200, false, 4);
        Check(round.Ties == 0 && Math.Abs(round.ClearX - (150 * Math.Sqrt(2) - 20)) < 1e-8 &&
            round.Points[0].Y == 50 && round.Points[1].X == 350, "Round hoop chord spacing or bar order.");
        var mixed = Layout(400, 500, 2, 2, 20, 32, 8, 3000, 500, 100, 200, false, 0, "20,16,20,16");
        Check(Math.Abs(mixed.MainArea - 328 * Math.PI) < 1e-8 && mixed.Points[1] == new BarPoint(352, 48, 16),
            "Mixed perimeter area or corner cover.");
        try
        {
            Layout(400, 500, 2, 2, 20, 32, 8, 3000, 500, 100, 200, false, 0, "20,16,20");
            throw new InvalidOperationException("Incomplete mixed diameters accepted.");
        }
        catch (InvalidDataException) { }
        var edges = EdgeStress(200, 2500, 1000, -125);
        Check(Math.Abs(edges.Max - 2.6) < 1e-9 && Math.Abs(edges.Min - 1.4) < 1e-9, "Edge stress units.");

        // Regression: Torsion steel included in flexural (0.5*Al/face) & stirrup (Av/s + 2*At/s) drafting
        var torsionBeam = new BeamInput("BT", 300, 500, 6000,
            [new(1500, 400, 300, 500, TorsionL: 600, TorsionT: 300),
             new(3000, 300, 300, 200, TorsionL: 200, TorsionT: 100),
             new(4500, 400, 300, 500, TorsionL: 600, TorsionT: 300)]);
        var torTrial = Draft(torsionBeam, new Options { IncludeTorsion = true, MinThrough = 16, MaxThrough = 20, MinExtra = 12, MaxExtra = 20, MinLink = 8, MaxLink = 12 });
        // At ends: top demand = 400 + 300 = 700 mm^2; shear demand = 500 + 2*300 = 1100 mm^2/m
        Check(torTrial.Top.Provided(0) >= 700 && torTrial.Bottom.Provided(0) >= 600 &&
              torTrial.ProvidedShear(0) >= 1100 && torTrial.Notice.Contains("Includes torsion"),
              "Torsion steel was not added to beam flexural/shear drafting.");

        // Regression: IS 13920 Cl. 6.2.3 ductile beam minimums (bot >= 50% top at support; continuous >= 25% max end top)
        var ductileBeam = new BeamInput("BD", 300, 500, 6000,
            [new(1500, 1200, 200, 400), new(3000, 100, 500, 200), new(4500, 1200, 200, 400)]);
        var ducTrial = Draft(ductileBeam, new Options { EnforceIs13920 = true, ConcreteFck = 30, SteelFy = 500, Horizontal = 25 });
        Check(ducTrial.Bottom.Provided(0) >= 600 && ducTrial.Top.Through.Provided >= 300,
            "IS 13920 Cl. 6.2.3 beam ductile steel minimums failed.");

        // Regression: IS 13920 Cl. 10.4.1 wall boundary trigger (0.20*fck) & continuation (0.15*fck) + Cl. 7.6.1(c) single-leg column confinement
        Check(EvaluateWallBoundary(6.4, 30).Required && !EvaluateWallBoundary(5.5, 30).Required &&
              EvaluateWallBoundary(5.0, 30, boundaryElementBelow: true).Required &&
              !EvaluateWallBoundary(4.0, 30, boundaryElementBelow: true).Required,
              "IS 13920 Cl. 10.4.1 wall boundary trigger & 0.15*fck continuation.");
        // Single-leg Ash/s: 400x400, cover=32, fck=30, fyt=500, T10@100 with 4 legs (h=112mm <= 300) PASS; T8@150 with 2 legs (h=336 > 300) FAIL
        var confOk = EvaluateColumnConfinement(400, 400, 32, 30, 500, 10, 4, 100, 20);
        var confLow = EvaluateColumnConfinement(400, 400, 32, 30, 500, 8, 2, 150, 20);
        Check(confOk.ConfinementOk && confOk.PitchOk && !confLow.ConfinementOk && !confLow.PitchOk, "IS 13920 column confinement check.");
        // IS 456 Cl. 26.2.1 tension development length Ld (M25: tau_bd=1.4*1.6=2.24, Fe500, T20 -> 20*435/(4*2.24) = 970.98 mm)
        Check(Math.Abs(DevelopmentLengthMm(20, 25, 500) - (20 * 0.87 * 500 / (4 * 1.6 * 1.4))) < 1e-9, "IS 456 Cl. 26.2.1 Ld formula.");
    }
}
