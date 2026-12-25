using System.Data;
using CSiNET8PluginExample1;
using static CSiNET8PluginExample1.IsTallStabilityReview;
internal static class IsTallStabilityChecks
{
    internal static void Run()
    {
        int n=0;void Need(bool b,string m){if(!b)throw new Exception(m);n++;}
        void Reject(Action a){try{a();throw new Exception("Expected held stability scope");}catch(InvalidDataException){n++;}}
        string hash=new('A',64);Story[] st=[new("BASE",0),new("L1",3),new("L2",6)];
        var cs=new[]{"Wind","Earthquake"}.SelectMany(h=>new[]{"X","Y"}.SelectMany(a=>new[]{"+","-"}.Select(s=>new DemandCase(h,a,s,h+a+s,"Reviewed design case roster")))).ToArray();
        var sa=cs.Where(x=>x.Hazard=="Earthquake").SelectMany(x=>new[]{("L1","BASE",0d),("L2","L1",.012)}.Select(z=>
        {
            double q=x.Sense=="+"?1:-1;
            return new StoryAction(z.Item1,z.Item2,x.Axis,x.Sense,x.Case,10000,q*(z.Item3+.012),q*z.Item3,400*q,4,hash,"Reviewed concurrent signed design earthquake P, drift, shear and R");
        })).ToArray();
        var ba=cs.Select(x=>new BaseAction(x.Hazard,x.Axis,x.Sense,x.Case,x.Hazard=="Wind"?"UnfactoredWind":"UnscaledDesignEarthquake",1000*(x.Sense=="+"?1:-1),200*(x.Sense=="+"?1:-1),3000,600,hash,"Independent prescribed gravity/permanent and lateral state, soil resistance and actual lever arm")).ToArray();
        Strength[] cap=[new("L1","X",70,90,"Reviewed comparable lateral capacity"),new("L2","X",100,100,"Reviewed comparable lateral capacity"),new("L1","Y",60,80,"Reviewed comparable lateral capacity"),new("L2","Y",100,100,"Reviewed comparable lateral capacity")];
        var input=new Input(hash,"IS16700 2023 base; adopted Amendment1 review pending","Exact reviewed source and case roster",st,cs,sa,ba,cap,true);
        var r=Build(input);
        Need(r.StoryChecks.Rows.Count==8&&r.BaseChecks.Rows.Count==8&&r.Governing.Rows.Count==24,"Complete exact declared story and base cases; both independent FOS and story maxima retained.");
        Need(r.StoryChecks.AsEnumerable().All(x=>Math.Abs(Convert.ToDouble(x["Theta"])-.025)<1e-12&&Math.Abs(Convert.ToDouble(x["Design earthquake drift ratio"])-.004)<1e-12),"Independent P=10,000, delta=.012, V=400, h=3, R=4 gives theta .025 and drift ratio .004.");
        var wind=r.BaseChecks.AsEnumerable().First(x=>x["Hazard"].Equals("Wind"));
        var eq=r.BaseChecks.AsEnumerable().First(x=>x["Hazard"].Equals("Earthquake"));
        Need(Convert.ToDouble(wind["Lateral multiplier"])==1&&Convert.ToDouble(wind["Overturning FOS"])==3&&Convert.ToDouble(wind["Sliding FOS"])==3,"Unfactored wind 3000/1000, 600/200");
        Need(Convert.ToDouble(eq["Lateral multiplier"])==2.5&&Math.Abs(Convert.ToDouble(eq["Overturning FOS"])-1.2)<1e-12&&Math.Abs(Convert.ToDouble(eq["Sliding FOS"])-1.2)<1e-12&&eq["OT inequality"].ToString()!.StartsWith("Below")&&eq["Sliding inequality"].ToString()!.StartsWith("Below"),"Independent earthquake 2.5 multiplier once; old generic 3.0 false pass prevented");
        var x=r.Adjacency.AsEnumerable().Single(q=>q["Axis"].Equals("X"));var y=r.Adjacency.AsEnumerable().Single(q=>q["Axis"].Equals("Y"));
        Need(Math.Abs(Convert.ToDouble(x["Stiffness ratio"])-.7)<1e-12&&Math.Abs(Convert.ToDouble(x["Strength ratio"])-.9)<1e-12&&y["Base stiffness inequality"].ToString()!.StartsWith("Below")&&y["Base strength inequality"].ToString()!.StartsWith("Below"),"Independent adjacent stiffness 70%, strength 90%, adverse Y 60/80%");
        var adverse=sa.ToArray();adverse[0]=adverse[0] with{ShearKN=40};var bad=Build(input with{StoryActions=adverse});
        Need(Math.Abs(Convert.ToDouble(bad.StoryChecks.Rows[0]["Theta"])-.25)<1e-12&&bad.StoryChecks.Rows[0]["Base inequality"].ToString()!.StartsWith("Exceeds"),"Adverse exact concurrent coefficient >0.2");
        Need(r.StoryChecks.AsEnumerable().All(q=>q["Qualification"].ToString()!.Contains("second-order effects required"))&&r.BaseChecks.AsEnumerable().All(q=>q["Qualification"].ToString()!.StartsWith("NOT CHECKED")),"No no-amplification exemption and no current code pass");
        Need(Build(input with{ReviewedStoryStrength=null}).Adjacency.Rows.Count==0,"No invented adjacent capacity when absent.");
        Reject(()=>Build(input with{StoryActions=sa.Skip(1).ToArray()}));
        Reject(()=>Build(input with{StoryActions=[sa[0] with{Lower="L2"},..sa.Skip(1)]}));
        Reject(()=>Build(input with{StoryActions=[sa[0] with{R=0},..sa.Skip(1)]}));
        Reject(()=>Build(input with{StoryActions=[sa[0] with{ShearKN=-400},..sa.Skip(1)]}));
        Reject(()=>Build(input with{StoryActions=[sa[0] with{ModelHash=new string('B',64)},..sa.Skip(1)]}));
        Reject(()=>Build(input with{BaseActions=[ba[0] with{InputBasis="AlreadyAmplified"},..ba.Skip(1)]}));
        Reject(()=>Build(input with{BaseActions=[ba[0] with{SlidingResistanceKN=0},..ba.Skip(1)]}));
        Reject(()=>Build(input with{BaseActions=ba.Skip(1).ToArray()}));
        Reject(()=>Build(input with{ReviewedStoryStrength=cap.Skip(1).ToArray()}));
        Reject(()=>Build(input with{Reviewed=false}));
        var legacy=new TallGlobalInput("Witness",64,45,10,450,11.25,10.8,2,1.7,1.4,false,.94,.92,.7,.68,180000,4000,3600,4200,4300,2500,2600,.06,.05,1000,1000,3000,"III",TallStructuralSystem.RcStructuralWallOrDual,4,"Reviewed source");
        var old=TallBuildingAutomationEngine.Evaluate(TallCodeProfile.IndianStandards("III",TallStructuralSystem.RcStructuralWallOrDual,IndianTallEditionBasis.Legacy2016Reference),legacy,[]);
        Need(old.Checks.Where(q=>q.CheckId.StartsWith("OT_FOS_")).Count()==2&&old.Checks.Where(q=>q.CheckId.StartsWith("OT_FOS_")).All(q=>q.Status=="NOT_CHECKED"&&!q.Passed),"Actual legacy generic India FOS route held instead of misleading unscaled pass.");
        Console.WriteLine($"PASS {n} new IS16700 base concurrent stability and foundation FOS checks.");
    }
}
