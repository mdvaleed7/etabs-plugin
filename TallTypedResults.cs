using ETABSv1;

namespace CSiNET8PluginExample1;

// Typed CSI result APIs expose the step identity that ETABS 24 display tables omit for linear statics.
internal static class TallTypedResults
{
    internal sealed class SelectionRestoreException(string name,Exception cause):InvalidOperationException($"Could not restore ETABS result selection for {name}; review output selection. No results accepted.",cause);
    internal record Snapshot(double Fx,double Fy,Dictionary<(string Story,string Axis),double> Drifts)
    {
        internal static Snapshot Unavailable()=>new(double.NaN,double.NaN,[]);
        internal double Drift(string story,string axis)=>Drifts.TryGetValue((story.ToUpperInvariant(),axis.ToUpperInvariant()),out double value)?value:double.NaN;
    }

    private static void Check(int rc,string operation)
    {
        if(rc!=0)throw new InvalidOperationException($"{operation}: ETABS code {rc}.");
    }

    internal static T WithCase<T>(cAnalysisResultsSetup setup,string name,Func<T> read)
    {
        bool original=false;
        Check(setup.GetCaseSelectedForOutput(name,ref original),"Read result selection for "+name);
        if(original)return read();
        // Leave all other cases and combos untouched. Filter every typed response by exact returned case.
        try
        {
            Check(setup.SetCaseSelectedForOutput(name,true),"Temporarily enable result selection for "+name);
            bool enabled=false;
            Check(setup.GetCaseSelectedForOutput(name,ref enabled),"Verify result selection for "+name);
            if(!enabled)throw new InvalidOperationException($"Could not verify enabled results for {name}.");
            return read();
        }
        finally
        {
            try {
            Check(setup.SetCaseSelectedForOutput(name,false),"Restore result selection for "+name);
            bool restored=true;
            Check(setup.GetCaseSelectedForOutput(name,ref restored),"Verify restored result selection for "+name);
            if(restored)throw new InvalidOperationException($"Could not restore previous result selection for {name}.");
            } catch(Exception e) { throw new SelectionRestoreException(name,e); }
        }
    }

    internal static int[] ExactRows(string name,int count,string[]? cases,string[]? types,double[]? steps)
    {
        if(count<=0||cases?.Length!=count||types?.Length!=count||steps?.Length!=count||
           cases.Any(string.IsNullOrWhiteSpace))return [];
        int[] selected=Enumerable.Range(0,count).Where(i=>string.Equals(cases[i],name,StringComparison.OrdinalIgnoreCase)).ToArray();
        // Typed ETABS provides either its explicit Single Value marker or an empty string and numeric 0.
        return selected.All(i=>types[i] is string type&&TallLiveEvidence.SingleValue(type,steps[i]))?selected:[];
    }

    internal static Dictionary<(string Story,string Axis),double> DriftRows(string name,int count,string[] cases,string[] types,double[] steps,
        string[] stories,string[] directions,double[] drifts)
    {
        if(stories?.Length!=count||directions?.Length!=count||drifts?.Length!=count)return [];
        var selected=ExactRows(name,count,cases,types,steps);
        if(selected.Any(i=>string.IsNullOrWhiteSpace(stories[i])||string.IsNullOrWhiteSpace(directions[i])))return [];
        return selected.GroupBy(i=>(stories[i].Trim().ToUpperInvariant(),directions[i].Trim().ToUpperInvariant()))
            .Where(g=>(g.Key.Item2 is "X" or "Y")&&g.Count()==1&&double.IsFinite(drifts[g.Single()])&&drifts[g.Single()]>=0)
            .ToDictionary(g=>g.Key,g=>drifts[g.Single()]);
    }

    internal static Snapshot Read(cSapModel model,string name,eUnits expectedUnits,Action<string> diagnostic)
    {
        if(!model.GetModelIsLocked()||model.GetPresentUnits()!=expectedUnits)
            throw new InvalidOperationException("Locked ETABS results and unchanged known display units required.");
        var results=model.Results;
        var response=WithCase(results.Setup,name,()=>
        {
            double forceX=double.NaN,forceY=double.NaN;
            try
            {
                int n=0;string[] cases=[],types=[];double[] steps=[],fx=[],fy=[],fz=[],mx=[],my=[],mz=[];double x=0,y=0,z=0;
                Check(results.BaseReact(ref n,ref cases,ref types,ref steps,ref fx,ref fy,ref fz,ref mx,ref my,ref mz,ref x,ref y,ref z),"Read typed BaseReact");
                var selected=ExactRows(name,n,cases,types,steps);
                if(selected.Length==1&&fx?.Length==n&&fy?.Length==n)
                {
                    int i=selected[0];
                    forceX=double.IsFinite(fx[i])?Math.Abs(fx[i]):double.NaN;
                    forceY=double.IsFinite(fy[i])?Math.Abs(fy[i]):double.NaN;
                }
                else diagnostic($"{name}: typed base reaction NOT_CHECKED; need one exact single-step row.");
            }
            catch(Exception e){diagnostic($"{name}: base reaction NOT_CHECKED: {e.Message}");}
            Dictionary<(string Story,string Axis),double> accepted=[];
            try
            {
                int n=0;string[] stories=[],cases=[],types=[],directions=[],labels=[];double[] steps=[],drifts=[],x=[],y=[],z=[];
                Check(results.StoryDrifts(ref n,ref stories,ref cases,ref types,ref steps,ref directions,ref drifts,ref labels,ref x,ref y,ref z),"Read typed StoryDrifts");
                accepted=DriftRows(name,n,cases,types,steps,stories,directions,drifts);
                diagnostic($"{name}: {accepted.Count} verified typed story/axis drift records.");
            }
            catch(Exception e){diagnostic($"{name}: story drift NOT_CHECKED: {e.Message}");}
            return new Snapshot(forceX,forceY,accepted);
        });
        if(!model.GetModelIsLocked()||model.GetPresentUnits()!=expectedUnits)
            throw new InvalidOperationException("Model lock or units changed during typed result reading.");
        return response;
    }

    internal static double Roof(cSapModel model,string name,string story,string axis,eUnits expectedUnits)
    {
        if(!model.GetModelIsLocked()||model.GetPresentUnits()!=expectedUnits)
            throw new InvalidOperationException("Locked ETABS results and unchanged known display units required.");
        int pointCount=0;string[] points=[];
        Check(model.PointObj.GetNameListOnStory(story,ref pointCount,ref points),"Get exact roof points");
        if(pointCount<1||points?.Length!=pointCount||points.Any(string.IsNullOrWhiteSpace)||points.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=pointCount)
            throw new InvalidOperationException("Incomplete or ambiguous roof point inventory.");
        var results=model.Results;
        double roof=WithCase(results.Setup,name,()=>
        {
            double maximum=0;
            foreach(string point in points)
            {
                double a=0,b=0,c=0;bool advanced=false;
                Check(model.PointObj.GetLocalAxes(point,ref a,ref b,ref c,ref advanced),"Verify roof point axes at "+point);
                if(advanced||a!=0||b!=0||c!=0)
                    throw new InvalidOperationException($"Global components are unverified for rotated/advanced point {point}.");
                int n=0;string[] obj=[],elm=[],cases=[],types=[];double[] steps=[],u1=[],u2=[],u3=[],r1=[],r2=[],r3=[];
                Check(results.JointDispl(point,eItemTypeElm.ObjectElm,ref n,ref obj,ref elm,ref cases,ref types,ref steps,ref u1,ref u2,ref u3,ref r1,ref r2,ref r3),
                    $"Read typed roof displacement at {point}");
                var selected=ExactRows(name,n,cases,types,steps);
                double[]? vector=axis=="X"?u1:axis=="Y"?u2:null;
                if(selected.Length!=1||obj?.Length!=n||vector?.Length!=n||
                   !string.Equals(obj[selected[0]],point,StringComparison.OrdinalIgnoreCase)||!double.IsFinite(vector[selected[0]]))
                    return double.NaN;
                maximum=Math.Max(maximum,Math.Abs(vector[selected[0]]));
            }
            return maximum;
        });
        if(!model.GetModelIsLocked()||model.GetPresentUnits()!=expectedUnits)
            throw new InvalidOperationException("Model lock or units changed during typed roof result reading.");
        return roof;
    }
}
