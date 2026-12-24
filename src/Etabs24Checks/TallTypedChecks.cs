using System.Reflection;
using CSiNET8PluginExample1;
using ETABSv1;

internal static class TallTypedChecks
{
    internal static int Run()
    {
        const string full="QA_X_FULL", quarter="QA_X_QUARTER", notRun="QA_X_NOT_RUN";
        void Require(bool condition,string test){if(!condition)throw new InvalidOperationException(test);}
        var cases=new[]{full,quarter,full,quarter};
        var stamps=new[]{"Single Value","Single Value","Single Value","Single Value"};
        double[] steps=[0,0,0,0];
        string[] stories=["QA_3","QA_3","QA_2","QA_2"],directions=["X","X","X","X"];
        double[] drift=[.0116718666674,.00291796666685,.00945311111232,.00236327777808];
        Require(TallTypedResults.ExactRows(full,4,cases,stamps,steps).SequenceEqual([0,2]),"Full mixed case exact rows");
        Require(TallTypedResults.ExactRows(quarter,4,cases,stamps,steps).SequenceEqual([1,3]),"Quarter mixed case exact rows");
        Require(TallTypedResults.ExactRows(notRun,4,cases,stamps,steps).Length==0,"Not Run may not borrow previous case");
        Require(TallTypedResults.ExactRows(full,4,cases,stamps,[0,0,1,0]).Length==0,"Wrong step accepted");
        Require(TallTypedResults.ExactRows(full,4,cases,["Max","Single Value","Single Value","Single Value"],steps).Length==0,"Envelope accepted");
        Require(TallTypedResults.ExactRows(full,4,cases,stamps,[0]).Length==0,"Truncated step array accepted");
        Require(TallTypedResults.ExactRows(full,4,cases,stamps,[]).Length==0,"Missing step field treated as static");
        var f=TallTypedResults.DriftRows(full,4,cases,stamps,steps,stories,directions,drift);
        var q=TallTypedResults.DriftRows(quarter,4,cases,stamps,steps,stories,directions,drift);
        Require(f.Count==2&&q.Count==2&&Math.Abs(q[("QA_3","X")]-.25*f[("QA_3","X")])<1e-13,"Full/Quarter scaling");
        Require(!TallTypedResults.DriftRows(full,4,cases,stamps,steps,["QA_3","QA_3","QA_3","QA_2"],directions,drift)
            .ContainsKey(("QA_3","X")),"Duplicate story/direction accepted");
        Require(TallTypedResults.DriftRows(full,4,cases,stamps,steps,stories,directions,[0,1,double.NaN,1]).Values.Single()==0,
            "Finite actual zero not distinguished from corrupt result");
        Require(TallTypedResults.DriftRows(full,4,cases,stamps,steps,stories,directions,[-1,1,double.PositiveInfinity,1]).Count==0,
            "Invalid engineering drift accepted");
        var setup=DispatchProxy.Create<cAnalysisResultsSetup,ResultSelection>();
        var proxy=(ResultSelection)(object)setup;
        proxy.Selected[full]=true;
        proxy.Selected[quarter]=false;
        Require(TallTypedResults.WithCase(setup,full,()=>4)==4&&proxy.Writes.Count==0,"Already enabled result selection touched");
        Require(TallTypedResults.WithCase(setup,quarter,()=>proxy.Selected[full]&&proxy.Selected[quarter])&&
            proxy.Selected[full]&&!proxy.Selected[quarter]&&proxy.Writes.SequenceEqual([(quarter,true),(quarter,false)]),"Specific selection was not isolated/restored");
        try {TallTypedResults.WithCase<int>(setup,quarter,()=>throw new InvalidDataException("seeded read error"));throw new Exception("Seed error swallowed");}
        catch(InvalidDataException){}
        Require(!proxy.Selected[quarter]&&proxy.Selected[full],"Read failure did not restore exact selection");
        proxy.RefuseReset=true;
        try {TallTypedResults.WithCase(setup,quarter,()=>123);throw new Exception("Restoration failure was not surfaced");}
        catch(TallTypedResults.SelectionRestoreException){}
        proxy.RefuseReset=false;
        proxy.Selected[quarter]=false; proxy.Selected[notRun]=false;
        var fakeResults=DispatchProxy.Create<cAnalysisResults, CsiFixture>();
        var fakePoint=DispatchProxy.Create<cPointObj, CsiFixture>();
        var fakeModel=DispatchProxy.Create<cSapModel, CsiFixture>();
        ((CsiFixture)(object)fakeResults).Setup=setup;
        ((CsiFixture)(object)fakeModel).Results=fakeResults;
        ((CsiFixture)(object)fakeModel).Points=fakePoint;
        var log=new List<string>();
        var nativeF=TallTypedResults.Read(fakeModel,full,eUnits.kN_m_C,log.Add);
        var nativeQ=TallTypedResults.Read(fakeModel,quarter,eUnits.kN_m_C,log.Add);
        var nativeNone=TallTypedResults.Read(fakeModel,notRun,eUnits.kN_m_C,log.Add);
        Require(nativeF.Fx==60&&nativeQ.Fx==15&&nativeF.Fy==0&&nativeQ.Fy==0&&double.IsNaN(nativeNone.Fx),"Typed BaseReact Full, Quarter and Not Run");
        Require(Math.Abs(nativeF.Drift("QA_3","X")-.0116718666674)<1e-13&&Math.Abs(nativeQ.Drift("QA_3","X")-.00291796666685)<1e-13&&double.IsNaN(nativeNone.Drift("QA_3","X")),"Typed StoryDrifts Full, Quarter and Not Run");
        Require(TallTypedResults.Roof(fakeModel,full,"QA_3","X",eUnits.kN_m_C)==.075406&&
            TallTypedResults.Roof(fakeModel,quarter,"QA_3","X",eUnits.kN_m_C)==.0188515&&
            double.IsNaN(TallTypedResults.Roof(fakeModel,notRun,"QA_3","X",eUnits.kN_m_C)),"Exact typed JointDispl roof point");
        Require(proxy.Selected[full]&&!proxy.Selected[quarter]&&!proxy.Selected[notRun],"Whole read preserves per-case selection");
        ((CsiFixture)(object)fakePoint).Rotated=true;
        try { TallTypedResults.Roof(fakeModel,full,"QA_3","X",eUnits.kN_m_C);throw new Exception("Unverified local axes allowed"); }
        catch(InvalidOperationException e) when(e.Message.Contains("Global components are unverified")){}

        Console.WriteLine("PASS typed results: exact Full and Quarter, Not Run, mixed case, truncated/missing/step envelope, duplicate and invalid/zero drift, selection success/error/restore failure. No live CSI attach.");
        return 0;
    }
    public class CsiFixture:DispatchProxy
    {
        public cAnalysisResultsSetup? Setup;
        public cAnalysisResults? Results;
        public cPointObj? Points;
        public bool Rotated;
        protected override object? Invoke(MethodInfo? method,object?[]? args)
        {
            switch(method?.Name)
            {
                case "GetPresentUnits": return eUnits.kN_m_C;
                case "GetModelIsLocked": return true;
                case "get_Results": return Results;
                case "get_Setup": return Setup;
                case "get_PointObj": return Points;
                case "GetNameListOnStory": args![1]=1;args[2]=new[]{"QA_J3"};return 0;
                case "GetLocalAxes": args![1]=Rotated?10d:0d;args[2]=0d;args[3]=0d;args[4]=false;return 0;
                case "BaseReact":
                    args![0]=2;args[1]=new[]{"QA_X_FULL","QA_X_QUARTER"};args[2]=new[]{"Single Value","Single Value"};
                    args[3]=new[]{0d,0d};args[4]=new[]{-60d,-15d};args[5]=new[]{0d,0d};return 0;
                case "StoryDrifts":
                    args![0]=2;args[1]=new[]{"QA_3","QA_3"};args[2]=new[]{"QA_X_FULL","QA_X_QUARTER"};
                    args[3]=new[]{"Single Value","Single Value"};args[4]=new[]{0d,0d};args[5]=new[]{"X","X"};
                    args[6]=new[]{.0116718666674,.00291796666685};return 0;
                case "JointDispl":
                    args![2]=2;args[3]=new[]{"QA_J3","QA_J3"};args[5]=new[]{"QA_X_FULL","QA_X_QUARTER"};
                    args[6]=new[]{"Single Value","Single Value"};args[7]=new[]{0d,0d};args[8]=new[]{.075406,.0188515};return 0;
                default: throw new NotSupportedException(method?.Name);
            }
        }
    }

    public class ResultSelection:DispatchProxy
    {
        public Dictionary<string,bool> Selected=new();
        public List<(string Name,bool Enabled)> Writes=new();
        public bool RefuseReset;
        protected override object? Invoke(MethodInfo? method,object?[]? args)
        {
            if(args is not {Length:2}||args[0] is not string name)throw new NotSupportedException(method?.Name);
            if(method?.Name=="GetCaseSelectedForOutput"){args[1]=Selected[name];return 0;}
            if(method?.Name=="SetCaseSelectedForOutput"&&args[1] is bool yes)
            {
                Writes.Add((name,yes));if(!yes&&RefuseReset)return 1;Selected[name]=yes;return 0;
            }
            throw new NotSupportedException(method?.Name);
        }
    }
}
