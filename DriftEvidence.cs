using System.Data;
using static CSiNET8PluginExample1.SeismicReviewEngine;
namespace CSiNET8PluginExample1;

// Signed drift is a concurrent pair diagnostic only; never subtract independent envelope extremes.
internal static class DriftEvidence
{
    internal readonly record struct StepIdentity(string Type,string Number,string Label)
    {
        public string Display=>$"type({Type.Length})=[{Type}] number({Number.Length})=[{Number}] label({Label.Length})=[{Label}]";
        public bool SingleStatic => (Type.Length==0||new[]{"Single Value","None","Static"}.Contains(Type,StringComparer.OrdinalIgnoreCase))
            && (Number.Length==0||double.TryParse(Number,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var value)&&value==0)
            && Label.Length==0;
    }
    internal static StepIdentity Step(DataRow row)
    {
        string Exact(string key)=>row.Table.Columns.Contains(key)&&!row.IsNull(key)?row[key].ToString()!.Trim():"";
        return new(Exact("StepType"),Exact("StepNumber"),Exact("StepLabel"));
    }
    private static bool Valid(Motion m)=>!string.IsNullOrWhiteSpace(m.Name)&&double.IsFinite(m.X)&&double.IsFinite(m.Y)&&double.IsFinite(m.U);
    private static double Distance(Motion a,Motion b)=>Math.Sqrt(Math.Pow(a.X-b.X,2)+Math.Pow(a.Y-b.Y,2));
    public static DataTable Build((string Name,double Elevation)[] levels,
        IEnumerable<(string Story,string Step,Motion[] Values)> input,double driftDivisor,double movementDivisor,
        string caseName,bool concurrent,IReadOnlyDictionary<string,string[]>? expected,double xyToleranceMetres)
    {
        if(levels.Length<2||levels.Any(x=>string.IsNullOrWhiteSpace(x.Name)||!double.IsFinite(x.Elevation))||
           levels.Select(x=>x.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=levels.Length||
           levels.Zip(levels.Skip(1)).Any(p=>p.Second.Elevation-p.First.Elevation<=.002)||
           !double.IsFinite(driftDivisor)||driftDivisor<=0||!double.IsFinite(movementDivisor)||movementDivisor<=0)
            throw new InvalidDataException("Invalid drift levels or review references.");
        if(!double.IsFinite(xyToleranceMetres)||xyToleranceMetres<1e-6||xyToleranceMetres>.05)
            throw new InvalidDataException("XY match tolerance must be explicitly reviewed within 0.001–50 mm.");
        double tol=xyToleranceMetres;
        var table=Sheet($"Movement • references 1/{driftDivisor:G6}, 1/{movementDivisor:G6}",
            "Storey","Step","Interval (m)","Pairs","Basis","Peak |u| (mm)","|u| / H",
            "Peak Δ|u| (mm)","Δ|u| / h","Peak |Δu| (mm)","|Δu| / h","Review",
            "Case","Lower storey","Upper count","Lower count","Unmatched upper","Unmatched lower",
            "Peak movement joint","Signed movement (mm)","Magnitude upper","Magnitude lower","Signed governing upper","Signed governing lower",
            "Signed upper (mm)","Signed lower (mm)","Signed Δu (mm)");
        var groups=input.ToArray();
        var stepGroups=groups.GroupBy(g=>g.Step,StringComparer.Ordinal).ToArray();
        var steps=stepGroups.Length==0?new[]{"NO RESULTS"}:stepGroups.Select(g=>g.Key).ToArray();
        foreach(var step in steps)
        {
            var byStory=groups.Where(g=>g.Step==step).GroupBy(g=>g.Story,StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g=>g.Key,g=>g.ToArray(),StringComparer.OrdinalIgnoreCase);
            bool Retrieve(string name,out Motion[] values,out string problem)
            {
                values=[];problem="";
                if(!byStory.TryGetValue(name,out var data)||data.Length!=1||data[0].Values.Length==0){problem="missing/ambiguous "+name+" results";return false;}
                values=data[0].Values;
                if(values.Any(m=>!Valid(m))||values.Select(m=>m.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=values.Length){problem="nonfinite or duplicate "+name+" joints";return false;}
                if(expected!=null&&(!expected.TryGetValue(name,out var roster)||roster.Length==0||roster.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=roster.Length||
                    !values.Select(m=>m.Name).ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(roster)))
                {problem="incomplete or extra "+name+" joint roster";return false;}
                return true;
            }
            for(int i=1;i<levels.Length;i++)
            {
                var (level,z)=levels[i];var below=levels[i-1].Name;
                double h=z-levels[i-1].Elevation,height=z-levels[0].Elevation;
                bool upperOk=Retrieve(level,out var upper,out string upperProblem),lowerOk=Retrieve(below,out var lower,out string lowerProblem);
                var peak=upperOk?upper.OrderByDescending(m=>Math.Abs(m.U)).ThenBy(m=>m.Name,StringComparer.Ordinal).First():null;
                double? movement=peak==null?null:Math.Abs(peak.U);
                var matches=new List<(Motion Up,Motion Low)>();
                int ambiguous=0;var used=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if(upperOk&&lowerOk)
                {
                    foreach(var u in upper)
                    {
                        var candidates=lower.Where(l=>Distance(u,l)<=tol+1e-12).ToArray();
                        if(candidates.Length!=1){if(candidates.Length>1)ambiguous++;continue;}
                        var l=candidates[0];
                        // Reverse uniqueness prevents two upper points claiming one lower point.
                        if(upper.Count(v=>Distance(v,l)<=tol+1e-12)!=1){ambiguous++;continue;}
                        if(!used.Add(l.Name)){ambiguous++;continue;}
                        matches.Add((u,l));
                    }
                }
                bool full=upperOk&&lowerOk&&matches.Count==upper.Length&&matches.Count==lower.Length&&ambiguous==0;
                bool qualified=concurrent&&full;
                (Motion Up,Motion Low)? signed=qualified?matches.OrderByDescending(p=>Math.Abs(p.Up.U-p.Low.U)).ThenBy(p=>p.Up.Name,StringComparer.Ordinal).First():null;
                (Motion Up,Motion Low)? magnitude=qualified?matches.OrderByDescending(p=>Math.Abs(Math.Abs(p.Up.U)-Math.Abs(p.Low.U))).ThenBy(p=>p.Up.Name,StringComparer.Ordinal).First():null;
                double? signedDelta=signed.HasValue?signed.Value.Up.U-signed.Value.Low.U:null;
                double? mag=magnitude.HasValue?Math.Abs(Math.Abs(magnitude.Value.Up.U)-Math.Abs(magnitude.Value.Low.U)):null;
                string note=qualified?(Math.Abs(signedDelta!.Value)/h>1/driftDivisor?"OBSERVED signed difference exceeds reference":"OBSERVED signed difference within reference; compare solver drift"):
                    "NOT CHECKED: "+(!concurrent?"not one concurrent signed case/step; ":"")+(!upperOk?upperProblem+"; ":"")+(!lowerOk?lowerProblem+"; ":"")+
                    (upperOk&&lowerOk&&!full?$"{upper.Length-matches.Count} unmatched upper, {lower.Length-matches.Count} unmatched lower, {ambiguous} ambiguous; ":"");
                if(concurrent&&movement/height>1/movementDivisor)note+=" • movement exceeds reference";
                table.Rows.Add(level,step,h,matches.Count,FormattableString.Invariant($"Euclidean {tol*1000:G8} mm XY; bijective exact roster; no level-max fallback"),1000*movement,concurrent?movement/height:null,
                    1000*mag,mag/h,1000*(signedDelta.HasValue?Math.Abs(signedDelta.Value):(double?)null),signedDelta.HasValue?Math.Abs(signedDelta.Value)/h:null,note,
                    caseName,below,upper.Length,lower.Length,upper.Length-matches.Count,lower.Length-matches.Count,peak?.Name,1000*peak?.U,
                    magnitude?.Up.Name,magnitude?.Low.Name,signed?.Up.Name,signed?.Low.Name,1000*signed?.Up.U,1000*signed?.Low.U,1000*signedDelta);
            }
        }
        return table;
    }
}
