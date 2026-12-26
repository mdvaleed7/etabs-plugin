using System.Data;
using static CSiNET8PluginExample1.SeismicReviewEngine;

internal static class SeismicReviewChecks
{
    internal static void Run()
    {
        static void Check(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException("Seismic review • " + name);
        }
        static bool Near(double a, double b) => Math.Abs(a - b) < 1e-9;
        var mass = Sheet("Mass", "Case", "Mode", "Period", "UX", "UY", "RZ", "SumUX", "SumUY");
        mass.Rows.Add("M", 2, 1, .1, .75, .15, .9, .85);
        mass.Rows.Add("M", 1, 2, .8, .1, .1, .8, .1);
        mass.Rows.Add("M", 3, .8, .05, .05, .6, .95, .9);
        var modes = Modes(mass, "M");
        var modal = Modal(modes, "III", 60, 5);
        Check(Fundamental(modes) == (2d, 1d, .8d) && Near((double)modal.Details.Rows[0]["Rotation share (%)"], 10),
            "sorted fundamentals and rotational share");
        Check(modal.Summary.AsEnumerable().Any(r => r[0].ToString()!.StartsWith("Period separation") && Near((double)r[1], 50)),
            "separation denominator");
        mass.Rows.RemoveAt(0);
        try { Modes(mass, "M"); Check(false, "nonconsecutive modes accepted"); }
        catch (InvalidDataException) { }
        Wall[] walls = [new("A", 5, 0, .2)];
        Check(Near((double)WallPeriods(walls, 10).Rows[0]["Effective X (m²)"], .45) &&
            Near(walls[0].Effective(4, true), 1.01), "effective wall length to height and cap");
        var period = Periods(16, 9, 16, 0, 4, walls, modes);
        Check(Near((double)period.Rows[0]["Comparison period (s)"], .6) &&
            Near((double)period.Rows[1]["Comparison period (s)"], .36), "frame and general periods");
        Check(Periods(60, 9, 16, 0, 4, walls, []).Rows[0].IsNull("Comparison period (s)"), "missing tall modal result");
        var density = Density(walls, 100, 4, 2, "III").Summary;
        static bool GeometryNear(double a,double b)=>Math.Abs(a-b)<1e-6;
        Check(GeometryNear((double)density.Rows[0]["Density (%)"], 1) && GeometryNear((double)density.Rows[1]["Density (%)"], 0),
            "projected wall areas");
        var square=new (double X,double Y)[]{(0,0),(2,0),(2,2),(0,2)};
        var shifted=new (double X,double Y)[]{(1,0),(3,0),(3,2),(1,2)};
        var hole=new (double X,double Y)[]{(1,0),(2,0),(2,1),(1,1)};
        Check(GeometryNear(CSiNET8PluginExample1.WallDensityGeometry.FloorArea([(square,false),(shifted,false),(hole,true)]),5),
            "overlapping floors unioned before opening subtraction");
        var crossed=new Wall[]{new("X",4,0,.2,-2,0),new("Y",0,2,.2,0,0)};
        var owned=CSiNET8PluginExample1.WallDensityGeometry.OwnedAreas(crossed);
        Check(GeometryNear(owned[0],.79)&&GeometryNear(owned[1],.39),"centered wall overlap shared once");
        try{CSiNET8PluginExample1.WallDensityGeometry.OwnedAreas([crossed[0],crossed[1],crossed[0] with{Name="Duplicate"}]);
            Check(false,"triple overlap accepted");}catch(InvalidDataException){}
        var shear=CSiNET8PluginExample1.SignedShearPartition.Sum("EQ","0",15,[new("C1",false,"EQ","0",40),
            new("C2",false,"EQ","0",-10),new("P1",true,"EQ","0",-15)]);
        Check(shear==(30d,-15d,15d,0d)&&CSiNET8PluginExample1.SignedShearPartition.BottomFrame(10,5,.6,.8,1)==-10,
            "signed concurrent shear and bottom face projection");
        try{CSiNET8PluginExample1.SignedShearPartition.Sum("EQ","0",15,[new("C1",false,"EQ","1",15)]);
            Check(false,"different shear step accepted");}catch(InvalidDataException){}
        try{CSiNET8PluginExample1.SignedShearPartition.Sum("EQ","0",15,[new("C1",false,"EQ","0",10),new("c1",false,"EQ","0",5)]);
            Check(false,"duplicate shear member accepted");}catch(InvalidDataException){}
        string[] massFields=["Name","IsDefault","IncLateral","IncVertical","LumpMass","SourceSelf","SourceAdded","SourceLoads","MoveMass","RatioX","RatioY","LoadPattern","Multiplier"];
        string[][] massRows=[["M1","Yes","Yes","No","Yes","Yes","No","Yes","No","1","1","DEAD","1"],
            ["M2","No","Yes","No","Yes","No","No","Yes","No","1","1","LIVE","0.25"]];
        var massReview=CSiNET8PluginExample1.NamedMassReview.Review(massFields,massRows,new Dictionary<string,double>{{"DEAD",1},{"LIVE",0}});
        Check(massReview.Rows[0]["Review"].ToString()!.Contains("overlaps")&&massReview.Rows[1]["Review"].ToString()=="Observed only",
            "named mass self-weight overlap and separate factors");
        try{CSiNET8PluginExample1.NamedMassReview.Review(massFields,[massRows[0],massRows[0]],new Dictionary<string,double>{{"DEAD",1}});
            Check(false,"duplicate mass term accepted");}catch(InvalidDataException){}
        Check(Eccentricity(-1, 10) == (-2, -.5, 2) && Eccentricity(0, 10) == (.5, -.5, .5), "signed eccentricity");
        Check(Eccentricity(2, 20) == (4, 1, 4) && Eccentricity(-2, 20) == (-4, -1, 4), "transverse eccentricity candidates");
        try { Eccentricity(double.MaxValue, 20); throw new Exception("Overflowing eccentricity accepted."); }
        catch (InvalidDataException) { }
        Check(Extents([(-6, 1), (-2, 1), (-2, 8)]) == (4d, 7d) && Extents([]) == (0d, 0d),
            "assigned point spans, missing geometry");
        Check(GlobalMode([0, 1, 0, -1, 0, 0, 0, 0, 1], 3, -2, 0) == (2d, 3d), "rotated joint mode shape");
        Check(Near(ModePreviewFactor(0, 12), 1) && Near(ModePreviewFactor(.75, 12), 0) &&
            Near(ModePreviewFactor(1.5, 24), -2) && Near(ModePreviewFactor(3, 6), .5) &&
            Near(ModePreviewFactor(7.5, 0), 0), "modal animation phase, amplitude, and repeat");
        try { ModePreviewFactor(1, double.NaN); Check(false, "invalid preview amplitude accepted"); }
        catch (ArgumentException) { }
        try { GlobalMode(new double[9], 1, 0, 0); Check(false, "invalid axes accepted"); }
        catch (InvalidDataException) { }
        Motion[] upper = [new("A", 1, 0, -.005), new("B", 1, 10, .01)];
        Motion[] lower = [new("C", 1, 0, .003)];
        var drift=Drifts([("Base",0),("L1",4)],[("Base","EQ",lower),("L1","EQ",upper)],250,250,"EQ",true);
        Check(drift.Rows[0].IsNull("Peak Δ|u| (mm)")&&drift.Rows[0].IsNull("Peak |Δu| (mm)")&&
            drift.Rows[0]["Review"].ToString()!.Contains("1 unmatched upper"),"incomplete upper/lower held");
        Motion[] pairedLower=[lower[0],new Motion("D",1,10,.009)];
        var complete=Drifts([("Base",0),("L1",4)],[("Base","EQ",pairedLower),("L1","EQ",upper)],250,250,"EQ",true);
        Check(Near((double)complete.Rows[0]["Peak Δ|u| (mm)"],2)&&Near((double)complete.Rows[0]["Peak |Δu| (mm)"],8),"complete opposing signed displacements");
        Check((string)complete.Rows[0]["Signed governing upper"]=="A"&&(string)complete.Rows[0]["Signed governing lower"]=="C"&&
            Near((double)complete.Rows[0]["Signed Δu (mm)"],-8),"signed governing joint witness");
        var held=Drifts([("Base",0),("L1",4)],[("Base","EQ",pairedLower),("L1","EQ",upper)],250,250);
        Check(held.Rows[0].IsNull("Peak |Δu| (mm)"),"nonconcurrent drift held");
        var ambiguous=Drifts([("Base",0),("L1",4)],[("Base","EQ",new Motion[]{lower[0],lower[0] with{Name="D"}}),("L1","EQ",upper)],250,250,"EQ",true);
        Check(ambiguous.Rows[0].IsNull("Peak |Δu| (mm)"),"coincident lower joints held");
        var offset=Drifts([("Base",0),("L1",4)],[("Base","EQ",new Motion[]{lower[0] with{X=1.01},pairedLower[1]}),("L1","EQ",upper)],250,250,"EQ",true);
        Check(offset.Rows[0].IsNull("Peak |Δu| (mm)"),"nearby joints are not vertical matches under strict default");
        var torsion = Torsion([("L1", "EQ", upper)], modes, true, true, 1.5);
        Check(Near((double)torsion.Rows[0]["Max / min"], 2) &&
            Near((double)torsion.Rows[0]["Max / average"], 4d/3), "paired torsion");

        // Regression: IS 1893 Table 5 OR-condition — torsional first mode (T_theta > Tx & Ty) must be flagged even when Max/min <= 1.5
        Mode[] torsionalFirst = [new(1, 1.8, .05, .05, .85, .05, .05), new(2, 1.2, .80, .05, .05, .85, .10), new(3, 1.0, .05, .80, .05, .90, .90)];
        Motion[] lowRatio = [new("A", 1, 0, .010), new("B", 1, 10, .011)];
        var torPeriodOnly = Torsion([("L1", "EQ", lowRatio)], torsionalFirst, true, true, 1.5);
        Check(torPeriodOnly.Rows[0]["Comparison"].ToString()!.Contains("Torsional period exceeds"),
            "IS 1893 Table 5 torsional-period irregularity missed when edge ratio <= 1.5");
        Check(modal.Summary.AsEnumerable().Any(r => r[0].ToString()!.Contains("first 3 overall modes")),
            "Missing IS 1893 Cl. 7.7.5.2 first-3-overall-modes row");
        Check(Share(20, 80) == (20d, 80d, 1.25d) && Share(0, 80).Multiplier is null, "member shear denominator");
        Check(Near(Project(5, 5, .6, -.8, false), 1) && Near(Project(5, 5, .6, -.8, true), 5),
            "signed and unsigned projected shear");
    }
}
