using CSiNET8PluginExample1;
internal static class Issued2025ReviewChecks
{
    internal static void Run()
    {
        void T(bool ok,string msg){if(!ok)throw new InvalidOperationException("Issued2025 "+msg);}
        var X=Issued2025ModeClass.Principal1Translation;var Y=Issued2025ModeClass.Principal2Translation;var O=Issued2025ModeClass.OtherReviewed;var Torsion=Issued2025ModeClass.TorsionalReviewed;
        Issued2025ModalMode[] modes=[new(1,2,.5,.02,X),new(2,1.6,.01,.4,Y),new(3,1.4,.02,.02,Torsion),new(4,1.2,.10,.02,X),
            new(5,1,.02,.20,Y),new(6,.8,.08,.02,X),new(7,.7,.02,.07,Y),new(8,.6,.14,.02,X),new(9,.5,.04,.15,Y),new(10,.4,.02,.03,O)];
        var e=new Issued2025Evidence("synthetic","VI","reviewed edition reference","synthetic principal axes","explicit synthetic classification","complete synthetic roster",modes,"",
            Issued2025DriftMethod.ResponseSpectrum,"synthetic combination/stiffness basis","synthetic actual displacement",["L1","L2"],[new("L1",.004,.003),new("L2",.0041,.002)]);
        var r=Issued2025Review.Review(e);
        Issued2025ReviewItem Find(IReadOnlyList<Issued2025ReviewItem> rows,string k)=>rows.Single(x=>x.Check==k);
        T(Math.Abs(Find(r,"First three lateral translational modes - principal 1").Observed!.Value-.68)<1e-12&&Math.Abs(Find(r,"First three lateral translational modes - principal 2").Observed!.Value-.67)<1e-12,"direction-specific first 3 not overall first 3");
        T(Find(r,"Principal translational period separation").Status=="REVIEW_WITHIN_REFERENCE","VI period screening");
        T(Find(r,"Storey drift L1").Status=="REVIEW_WITHIN_REFERENCE"&&Find(r,"Storey drift L2").Status=="REVIEW_EXCEEDS_REFERENCE","drift threshold both axes");
        T(Find(Issued2025Review.Review(e with{PrincipalAxisEvidence=""}),"First three lateral translational modes - principal 1").Status=="NOT_CHECKED","missing principal axes");
        T(Find(Issued2025Review.Review(e with{Modes=modes.Select(x=>x.Number==3?x with{ModeClass=Issued2025ModeClass.Unknown}:x).ToArray()}),"First three lateral translational modes - principal 2").Status=="NOT_CHECKED","unclassified row");
        T(Find(Issued2025Review.Review(e with{Modes=modes.Take(7).ToArray(),MissingMassCorrectionEvidence="claimed PDF"}),"Cumulative mass - principal 2").Status=="REVIEW_CORRECTION_NOT_VERIFIED","missing mass not approved by text");
        T(Find(Issued2025Review.Review(e with{Modes=modes.Select(x=>x.Number==2?x with{PeriodSec=1.8}:x).ToArray()}),"Principal translational period separation").Status=="REVIEW_BOUNDARY","exact 10pct boundary review");
        T(Find(Issued2025Review.Review(e with{ExpectedStoryNames=["L1","L2","L3"]}),"Storey drift").Status=="NOT_CHECKED","missing story roster");
        T(Find(Issued2025Review.Review(e with{ReviewedDisplacementBasisEvidence=""}),"Storey drift").Status=="NOT_CHECKED","missing displacement case provenance");
        T(Issued2025Review.Review(e).All(x=>!x.Status.Contains("PASS",StringComparison.Ordinal)),"no false code pass");
        T(Find(r,"Principal translation versus first torsional period").Status=="REVIEW_WITHIN_REFERENCE","VI translation periods exceed torsion");
        T(Find(Issued2025Review.Review(e with{Modes=modes.Select(x=>x.Number==3?x with{ModeClass=O}:x).ToArray()}),"Principal translation versus first torsional period").Status=="NOT_CHECKED","missing torsional classification");
        T(Find(Issued2025Review.Review(e with{Modes=modes.Select(x=>x.Number==3?x with{PeriodSec=1.6}:x).ToArray()}),"Principal translation versus first torsional period").Status=="REVIEW_BELOW_OR_EQUAL_REFERENCE","equal translation and torsion fails strict reference");
        T(Find(Issued2025Review.Review(e with{Zone="III"}),"Principal translation versus first torsional period").Status=="NOT_APPLICABLE","specific IV-VI requirement distinct");
        var unclassified=Issued2025Review.Review(e with{ModeClassificationEvidence="",Modes=modes.Select(x=>x with{ModeClass=Issued2025ModeClass.Unknown}).ToArray()});
        T(Find(unclassified,"Cumulative mass - principal 1").Observed.HasValue&&Find(unclassified,"First three lateral translational modes - principal 1").Status=="NOT_CHECKED","cumulative principal mass independent of mode shapes only with reviewed axes/roster");
        T(Find(Issued2025Review.Review(e with{Modes=modes.Select(x=>x.Number==4?x with{PeriodSec=2.5}:x).ToArray()}),"Cumulative mass - principal 1").Status=="NOT_CHECKED","unordered period roster rejected");
        GlobalModalRatio[] globals=[new(1,2,.5,.1,0,.5,.1,0),new(2,2,.1,.5,0,.6,.6,0),new(3,1.1,0,0,.6,.6,.6,.6),new(4,.8,.35,.35,.3,.95,.95,.9)];
        var numerical=GlobalModalReview.Calculate(globals);T(Math.Abs(numerical.TotalUX-.95)<1e-12&&Math.Abs(numerical.FirstThreeOverallUX!.Value-.6)<1e-12&&numerical.NearRepeatedPairs.SequenceEqual([1]),"global arithmetic and repeated pair detection");
        bool malformed=false;try{GlobalModalReview.Calculate(globals.Select(x=>x.Number==3?x with{SumUX=.69}:x).ToArray());}catch(InvalidDataException){malformed=true;}T(malformed,"cumulative ratio mismatch rejected");
        Console.WriteLine("18 issued-2025 modal classification/period/drift and global arithmetic reviewer fixtures OK (review only).");
    }
}
