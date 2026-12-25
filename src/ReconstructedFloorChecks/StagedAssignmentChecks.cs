using static CSiNET8PluginExample1.StagedAssignmentEvidence;
using static CSiNET8PluginExample1.StagedConstructionPlanning;
internal static class StagedAssignmentChecks
{
    internal static void Run()
    {
        int n=0;void Need(bool ok,string s){if(!ok)throw new Exception(s);n++;}
        void Reject(Action work){try{work();throw new Exception("Expected stage hold");}catch(InvalidDataException){n++;}}
        var plan=Build(new("QA.edb","kN_m_C",new string('A',64),"Elastic","Timed","Reviewed time setup","2026-12-25T00:00:00Z"),
            [new("M",35,30000,"cube","CEB-FIP 2010","Normal",60,250,1,1,3,3,true,"reviewed material")],
            [new Group("G",[new Member("Frame","B1","M")])],
            [new Stage(1,"Add",5,false),new Stage(2,"Load",7,true),new Stage(3,"Wait",30,true)],
            [new Operation(1,1,"Add","G","",null,-3.5,"cast age"),new Operation(2,1,"Load","G","DL",1,null,"load"),new Operation(3,1,"Wait","","",null,null,"time")],
            new HashSet<string>(),new HashSet<string>{"DL"});
        var mapped=MapPlan(plan);
        Need(mapped[0].Operations[0].Code==1&&mapped[0].Operations[0].Age==3.5,"Fractional adding age as native double days");
        Need(mapped[1].Operations[0].Code==4&&mapped[1].Operations[0].LoadType=="Load"&&mapped[1].Operations[0].Factor==1,"Explicit load code 4, not conditional code 3");
        Need(mapped[2].Operations.Length==0&&mapped[2].Duration==30,"Wait as positive duration and zero ops, no fake opcode");
        Need(PlanMapping(plan).Rows.Count==6,"All native candidate stage/operation rows include wait note");
        var options=new Controls("","MASS",1,1,1,10,10,200,20,20,20,1e-6,true,1e-3,5,.1,1,.001,10,1,false);
        var a=new CaseSnapshot("A",false,options,mapped);var b=new CaseSnapshot("B",true,options,mapped);
        Need(Compare(a,b).Length==64,"Matched normalized native pair digest");
        var harmless=mapped[0] with{Comment="alternate comments",Operations=[mapped[0].Operations[0] with{LoadType="unused",LoadName="unused",Factor=999}]};
        Need(Compare(a,b with{Stages=[harmless,..mapped.Skip(1)]})==Compare(a,b),"Ignored fields do not masquerade as actual load");
        Reject(()=>Compare(a,b with{Timed=false}));Reject(()=>Compare(a,b with{Name="A"}));
        Reject(()=>Compare(a,b with{Options=options with{Geom=2}}));Reject(()=>Compare(a,b with{Options=options with{Conv=.001}}));
        Reject(()=>Compare(a with{Options=options with{InitialCase="Prior"}},b with{Options=options with{InitialCase="Prior"}}));
        Reject(()=>Compare(a,b with{Stages=[mapped[0] with{Duration=6},..mapped.Skip(1)]}));
        Reject(()=>Compare(a,b with{Stages=[mapped[0] with{Operations=[mapped[0].Operations[0] with{Age=4}]},..mapped.Skip(1)]}));
        Reject(()=>Compare(a,b with{Stages=[mapped[0],mapped[1] with{Operations=[mapped[1].Operations[0] with{Factor=.5}]},mapped[2]]}));
        Reject(()=>Compare(a,b with{Stages=[mapped[0],mapped[1] with{Operations=[mapped[1].Operations[0] with{Code=3}]},mapped[2]]}));
        Reject(()=>Compare(a,b with{Stages=[mapped[0],mapped[1] with{Operations=[mapped[1].Operations[0] with{Code=6}]},mapped[2]]}));
        Reject(()=>Compare(a,b with{Stages=[mapped[0],mapped[1] with{Operations=[mapped[1].Operations[0] with{ObjectName="Other"}]},mapped[2]]}));
        Reject(()=>Compare(a,b with{Stages=[mapped[0],mapped[1] with{OutputName="different"},mapped[2]]}));
        Console.WriteLine($"PASS {n} fresh staged assignment feasibility and readback checks.");
    }
}
