using System.Data;
using static CSiNET8PluginExample1.SpectrumIterationPlanning;
internal static class SpectrumChecks
{
    internal static void Run()
    {
        int n=0;void Need(bool b,string msg){if(!b)throw new Exception(msg);n++;}
        void Reject(Action a){try{a();}catch(InvalidDataException){n++;return;}throw new Exception("Expected spectrum rejection");}
        var h=new string('A',64);var h2=new string('B',64);
        var u=new Term("U1","F",1,"Global",0);var s=u with{Factor=2};
        var o=new Observation("model.edb","kN_m_C",h,"Run 1","EQX","Load:EQX=1","RSX_SC","RSX_UN","Modal",h,"M1",h,1000,"Reviewed source and direction evidence","Reviewed target 100%", "exact reaction rows", "FX",100,s,u,1000,800,400);
        var p=Plan(o,null);
        Need(p.Index==1&&Math.Abs(p.Multiplier-1.25)<1e-8&&Math.Abs(p.ProposedFactor-2.5)<1e-8&&p.TargetKn==1000,"Independent 1000/800 multiplier, 2→2.5");
        var next=o with{SavedHash=h2,AnalysisWitness="Run 2",Scaled=s with{Factor=2.5},ScaledKn=1000};
        var q=Plan(next,p);Need(q.Index==2&&q.Multiplier==1&&q.ProposedFactor==2.5&&q.ObservedRatio==1,"Measured second iteration reaches target, unscaled stays");
        Need(Plan(o with{StaticKn=700},null).ProposedFactor==2,"No scale down");
        Reject(()=>Plan(next with{SavedHash=h},p));Reject(()=>Plan(next with{AnalysisWitness=o.AnalysisWitness},p));
        Reject(()=>Plan(next with{Scaled=s,ScaledKn=800},p));
        Reject(()=>Plan(next with{MassDigest=h2},p));Reject(()=>Plan(next with{SetupDigest=h2},p));
        Reject(()=>Plan(o with{Scaled=s with{Direction="U2"}},null));
        Reject(()=>Plan(o with{ScaledCase=o.UnscaledCase},null));
        Reject(()=>Plan(o with{ScaledKn=780},null));
        Reject(()=>Plan(o with{MassTonnes=0},null));Reject(()=>Plan(o with{AssociationBasis=""},null));
        Reject(()=>Plan(o with{SavedHash="UNKNOWN"},null));
        Need(Aligned(new("U1","F",1,"Global",90),"FY")&&!Aligned(new("U1","F",1,"Local",90),"FY"),"Explicit rotation and global axis");
        var t=new DataTable();foreach(string c in new[]{"OutputCase","StepType","StepNumber","StepLabel","FX"})t.Columns.Add(c);
        t.Rows.Add("EQX","","","","-1000");t.Rows.Add("RSX","Max","0","","800");t.Rows.Add("RSX","Min","0","","-750");t.Rows.Add("Other","Max","0","","10000");
        Need(Reaction(t.AsEnumerable(),"EQX","FX",1,false)==1000&&Reaction(t.AsEnumerable(),"RSX","FX",1,true)==800,"Exact case and permitted independent spectrum extrema");
        t.Rows.Add("RSX","Max","0","","810");Reject(()=>Reaction(t.AsEnumerable(),"RSX","FX",1,true));
        Reject(()=>Reaction(t.AsEnumerable(),"Missing","FX",1,true));Reject(()=>Reaction(t.AsEnumerable(),"RSX","FX",1,false));
        Console.WriteLine($"PASS {n} fresh measured spectrum iteration checks.");
    }
}
