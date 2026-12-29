using System.Data;
using ETABSv1;
using static CSiNET8PluginExample1.SeismicReviewEngine;
using static CSiNET8PluginExample1.AnalysisTables;
namespace CSiNET8PluginExample1;
internal sealed partial class SeismicReviewForm
{
    // Physical shell-only roster. No whole-story fallback; explicit point-only and nonconforming floor memberships need separate verification.
    private (DiaphragmEvidenceMath.Partition[] Parts,Dictionary<string,(double X,double Y,double Z)> Points) PhysicalDiaphragms(string story)
    {
        var point=Points();var level=_stories.SingleOrDefault(s=>s.Name==story)??throw new InvalidDataException("Unknown exact story.");
        var area=_model.AreaObj;int n=0;string[] names=[];if(area.GetNameListOnStory(story,ref n,ref names)!=0||n<1||names?.Length!=n||names.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=n)throw new InvalidDataException("Missing exact floor shell inventory on "+story);
        List<DiaphragmEvidenceMath.Shell> shells=[];
        foreach(var name in names){eAreaDesignOrientation type=default;if(area.GetDesignOrientation(name,ref type)!=0)throw new InvalidDataException("Failed shell orientation "+name);if(type!=eAreaDesignOrientation.Floor)continue;bool opening=false;if(area.GetOpening(name,ref opening)!=0)throw new InvalidDataException("Failed floor opening assignment "+name);if(opening)continue;
            string owner="";int count=0;string[] ids=[];if(area.GetDiaphragm(name,ref owner)!=0||string.IsNullOrWhiteSpace(owner)||owner.Equals("None",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Floor shell does not have resolved diaphragm "+name);
            if(area.GetPoints(name,ref count,ref ids)!=0||ids?.Length!=count||count<3||ids.Any(id=>!point.TryGetValue(id,out var p)||Math.Abs(p.Z-level.ElevationM)>.001))throw new InvalidDataException("Floor shell vertices not bound to exact story "+name);
            foreach(var id in ids){eDiaphragmOption option=default;string direct="";if(_model.PointObj.GetDiaphragm(id,ref option,ref direct)!=0)throw new InvalidDataException("Failed point diaphragm read "+id);if(option==eDiaphragmOption.Disconnect||option==eDiaphragmOption.DefinedDiaphragm&&!owner.Equals(direct,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Conflicting joint and shell diaphragm at "+id);}
            shells.Add(new(name,owner,ids));}
        return (DiaphragmEvidenceMath.Partitions(shells.ToArray()),point);
    }
    private void NativeEdgeDriftEvidence()
    {
        string selected=_load.Text;if(string.IsNullOrWhiteSpace(selected)||!_model.GetModelIsLocked())throw new InvalidDataException("Choose exact finished locked linear-static case.");
        int n=0;string[] cases=[];int[] states=[];if(_model.Analyze.GetCaseStatus(ref n,ref cases,ref states)!=0||!TallLiveEvidence.Finished(n,cases,states).Contains(selected))throw new InvalidDataException("Exact selected case is not Finished.");
        eLoadCaseType type=default;int subtype=0;if(_model.LoadCases.GetTypeOAPI(selected,ref type,ref subtype)!=0||type!=eLoadCaseType.LinearStatic)throw new InvalidDataException("Only a single concurrent linear-static case qualifies this read; spectrum/modal/envelope results held.");
        bool output=false;if(_model.Results.Setup.GetCaseSelectedForOutput(selected,ref output)!=0||!output)throw new InvalidDataException("Select exact case output in ETABS. Reader never changes selection.");
        string[] story=[],label=[],name=[],load=[],step=[];double[] num=[],dispX=[],dispY=[],dx=[],dy=[];
        if(_model.Results.JointDrifts(ref n,ref story,ref label,ref name,ref load,ref step,ref num,ref dispX,ref dispY,ref dx,ref dy)!=0||n<=0||new Array[]{story,label,name,load,step,num,dispX,dispY,dx,dy}.Any(a=>a.Length!=n))throw new InvalidDataException("Incomplete typed JointDrifts result arrays; check exact case output selection.");
        var matched=TallTypedResults.ExactRows(selected,n,load,step,num);if(matched.Length==0)throw new InvalidDataException("No exact concurrent single-value JointDrifts results.");
        // JointDrifts returns displacements in the current length unit, and drifts as ratios.
        // Keep both witnesses. An edge displacement ratio and an interstorey ratio need not agree.
        DataTable Edges(string title,string quantity) => Sheet(title,"Storey","Diaphragm","Case","Axis","Joint A","Joint B",
            quantity+" A",quantity+" B","Max/min absolute","Max/average absolute","Transverse width (m)","Review");
        var drift=Edges("Concurrent diaphragm edge drift witness","Drift ratio");
        var displacement=Edges("Concurrent diaphragm edge displacements","Displacement (mm)");
        string axis=AlongX?"Global X":"Global Y";
        foreach(var st in _stories.Where(s=>_scope.SelectedIndex==0||_scope.Text==s.Name))
        {
            try
            {
                var roster=PhysicalDiaphragms(st.Name);
                foreach(var p in roster.Parts)
                {
                    if(!p.EdgeConnected)throw new InvalidDataException("Disconnected same-name diaphragm "+p.Name);
                    var ids=p.Members.ToHashSet(StringComparer.OrdinalIgnoreCase);
                    var indices=matched.Where(i=>story[i]==st.Name&&ids.Contains(name[i])).ToArray();
                    DiaphragmEvidenceMath.EdgePair[] Pairs(double[] x,double[] y,double scale) =>
                        DiaphragmEvidenceMath.EdgeDrifts(indices.Select(i=>{
                            var q=roster.Points[name[i]];
                            return new DiaphragmEvidenceMath.SignedMotion(name[i],q.X,q.Y,x[i]*scale,y[i]*scale);
                        }).ToArray(),p.Members,AlongX);
                    var d=Pairs(dx,dy,1);
                    var u=Pairs(dispX,dispY,1000*_units.Metres);
                    void Add(DataTable table,DiaphragmEvidenceMath.EdgePair q) =>
                        table.Rows.Add(st.Name,p.Name,selected,axis,q.A,q.B,q.DriftA,q.DriftB,q.MaxOverMin,q.MaxOverAverage,q.Width,
                            "OBSERVED ONLY - not a principal-axis/code torsion verdict");
                    foreach(var pair in d)Add(drift,pair);
                    foreach(var pair in u)Add(displacement,pair);
                }
            }
            catch(Exception ex) when(ex is InvalidDataException or InvalidOperationException or ArgumentException)
            {
                foreach(var table in new[]{drift,displacement})
                    table.Rows.Add(st.Name,"",selected,axis,null,null,null,null,null,null,null,"NOT CHECKED: "+ex.Message);
            }
        }
        bool still=false;if(_model.GetModelFilename()!=_file||_model.GetPresentUnits()!=_display||!_model.GetModelIsLocked()||_model.Results.Setup.GetCaseSelectedForOutput(selected,ref still)!=0||!still)throw new InvalidDataException("Model lock/units/selection changed during read.");
        ShowTable("Concurrent edge drifts",drift);
        ShowTable("Concurrent edge displacements",displacement);
        _status.Text="Native drift ratios and signed displacements (mm) at matched opposite stations on the same diaphragm. Spectrum/envelope results, disconnected floors, unknown membership and code classification remain NOT CHECKED.";
    }
    private void NativePierBottomEvidence(string storyName,string selected)
    {
        var table=Sheet("Exact native signed pier rows","Storey","Case","Pier","P (kN)","V2 local (kN)","V3 local (kN)","T (kN m)","Review");
        try{
            int n=0;string[] cs=[];int[] status=[];eLoadCaseType kind=default;int subtype=0;bool chosen=false;
            if(!_model.GetModelIsLocked()||_model.Analyze.GetCaseStatus(ref n,ref cs,ref status)!=0||!TallLiveEvidence.Finished(n,cs,status).Contains(selected)||_model.LoadCases.GetTypeOAPI(selected,ref kind,ref subtype)!=0||kind!=eLoadCaseType.LinearStatic||_model.Results.Setup.GetCaseSelectedForOutput(selected,ref chosen)!=0||!chosen)throw new InvalidDataException("Need exact Finished selected linear-static case; PierForce has no output-step field. Spectrum/envelope held.");
            var expected=new HashSet<string>(StringComparer.OrdinalIgnoreCase);string[] ids=[];var areas=_model.AreaObj;
            if(areas.GetNameListOnStory(storyName,ref n,ref ids)!=0||n<0||(ids?.Length??0)!=n)throw new InvalidDataException("Cannot identify exact story shell labels.");
            foreach(var id in ids??[]){eAreaDesignOrientation typ=default;if(areas.GetDesignOrientation(id,ref typ)!=0)throw new InvalidDataException("Unknown shell type "+id);if(typ!=eAreaDesignOrientation.Wall)continue;bool opening=false;string label="";if(areas.GetOpening(id,ref opening)!=0)throw new InvalidDataException("Unknown opening "+id);if(opening)continue;if(areas.GetPier(id,ref label)!=0||string.IsNullOrWhiteSpace(label)||label.Equals("None",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Missing wall pier membership "+id);expected.Add(label);}
            var frames=_model.FrameObj;if(frames.GetNameListOnStory(storyName,ref n,ref ids)!=0||n<0||(ids?.Length??0)!=n)throw new InvalidDataException("Cannot identify exact story frame labels.");
            foreach(var id in ids??[]){string label="";if(frames.GetPier(id,ref label)!=0)throw new InvalidDataException("Frame pier assignment unavailable "+id);if(!string.IsNullOrWhiteSpace(label)&&!label.Equals("None",StringComparison.OrdinalIgnoreCase))expected.Add(label);}
            if(expected.Count==0)throw new InvalidDataException("No reviewed labelled pier roster.");
            string[] stories=[],pier=[],load=[],location=[];double[] p=[],v2=[],v3=[],t=[],m2=[],m3=[];
            if(_model.Results.PierForce(ref n,ref stories,ref pier,ref load,ref location,ref p,ref v2,ref v3,ref t,ref m2,ref m3)!=0||n<=0||new Array[]{stories,pier,load,location,p,v2,v3,t,m2,m3}.Any(a=>a.Length!=n))throw new InvalidDataException("Incomplete typed PierForce arrays.");
            var ix=Enumerable.Range(0,n).Where(i=>stories[i]==storyName&&load[i]==selected&&location[i].Equals("Bottom",StringComparison.OrdinalIgnoreCase)).ToArray();
            if(ix.Length!=expected.Count||!ix.Select(i=>pier[i]).ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(expected)||ix.Select(i=>pier[i]).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=ix.Length)throw new InvalidDataException("Missing/duplicate/extraneous exact story Bottom pier results.");
            foreach(int i in ix){if(!new[]{p[i],v2[i],v3[i],t[i],m2[i],m3[i]}.All(double.IsFinite))throw new InvalidDataException("Nonfinite typed pier result");table.Rows.Add(storyName,selected,pier[i],p[i]*_units.Kilonewtons,v2[i]*_units.Kilonewtons,v3[i]*_units.Kilonewtons,t[i]*_units.Kilonewtons*_units.Metres,"OBSERVED native local sign; global axis mapping and concurrent column/pier/base equilibrium NOT CHECKED");}
            bool still=false;if(_model.GetModelFilename()!=_file||_model.GetPresentUnits()!=_display||!_model.GetModelIsLocked()||_model.Results.Setup.GetCaseSelectedForOutput(selected,ref still)!=0||!still)throw new InvalidDataException("State changed during exact pier read.");
        }catch(Exception ex) when(ex is InvalidDataException or InvalidOperationException or ArgumentException){table.Rows.Clear();table.Rows.Add(storyName,selected,"",null,null,null,null,"NOT CHECKED: "+ex.Message);}
        ShowTable("Typed pier Bottom rows",table);
    }
    private void NativeConcurrentStoryWitness()
    {
        var table=Sheet("Concurrent axial-shear-drift witness","Storey","Case","Axis","Reported axial P (kN)","Signed shear V (kN)","Native drift ratio","Story height (m)","Review");
        string selected=_load.Text;
        try{
            int n=0;string[] cs=[];int[] status=[];eLoadCaseType kind=default;int subtype=0;bool chosen=false;
            if(!_model.GetModelIsLocked()||_model.Analyze.GetCaseStatus(ref n,ref cs,ref status)!=0||!TallLiveEvidence.Finished(n,cs,status).Contains(selected)||_model.LoadCases.GetTypeOAPI(selected,ref kind,ref subtype)!=0||kind!=eLoadCaseType.LinearStatic||_model.Results.Setup.GetCaseSelectedForOutput(selected,ref chosen)!=0||!chosen)throw new InvalidDataException("Need exact Finished selected single linear-static case; no spectrum or envelope concurrency assumed.");
            var forces=Read(_model,"Story Forces");CheckUnits(forces,true,"P","VX","VY");
            string[] stories=[],cases=[],types=[],dirs=[],labels=[];double[] step=[],drift=[],x=[],y=[],z=[];
            if(_model.Results.StoryDrifts(ref n,ref stories,ref cases,ref types,ref step,ref dirs,ref drift,ref labels,ref x,ref y,ref z)!=0||n<=0||new Array[]{stories,cases,types,step,dirs,drift,labels,x,y,z}.Any(a=>a.Length!=n))throw new InvalidDataException("Incomplete typed StoryDrifts arrays.");
            var ix=TallTypedResults.ExactRows(selected,n,cases,types,step);if(ix.Length==0)throw new InvalidDataException("No exact typed single-value drift results.");
            var levels=_stories.OrderBy(s=>s.ElevationM).ToArray();double lower=_base;
            foreach(var st in levels){double height=st.ElevationM-lower;lower=st.ElevationM;if(st.ElevationM<=Cut)continue;
                var rows=forces.AsEnumerable().Where(r=>Required(r,"OutputCase")==selected&&Required(r,"Story")==st.Name&&Required(r,"Location").StartsWith("Bot",StringComparison.OrdinalIgnoreCase)).ToArray();
                foreach(string axis in new[]{"X","Y"}){var d=ix.Where(i=>stories[i]==st.Name&&dirs[i].Equals(axis,StringComparison.OrdinalIgnoreCase)).ToArray();
                    bool one=rows.Length==1&&d.Length==1&&height>0&&double.IsFinite(height)&&double.IsFinite(drift[d[0]])&&drift[d[0]]>=0;
                    if(one&&forces.Columns.Contains("StepType")){string stepType=rows[0]["StepType"].ToString()!.Trim();one=stepType==""||stepType.Equals("Single Value",StringComparison.OrdinalIgnoreCase);}
                    if(one&&forces.Columns.Contains("StepNumber")){string number=rows[0]["StepNumber"].ToString()!.Trim();one=number==""||double.TryParse(number,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out double stepNumber)&&stepNumber==0;}
                    if(!one){table.Rows.Add(st.Name,selected,axis,null,null,null,null,"NOT CHECKED: missing/ambiguous/nonconcurrent bottom force or drift");continue;}
                    double axial=Value(rows[0],"P")*_units.Kilonewtons,shear=Value(rows[0],axis=="X"?"VX":"VY")*_units.Kilonewtons;
                    if(!double.IsFinite(axial)||!double.IsFinite(shear)){table.Rows.Add(st.Name,selected,axis,null,null,null,null,"NOT CHECKED: nonfinite forces");continue;}
                    table.Rows.Add(st.Name,selected,axis,axial,shear,drift[d[0]],height,"OBSERVED same case only; confirm axial sign, compression/gravity basis and adopted P-Delta formula before calculating stability coefficient.");}}
            bool still=false;if(_model.GetModelFilename()!=_file||_model.GetPresentUnits()!=_display||!_model.GetModelIsLocked()||_model.Results.Setup.GetCaseSelectedForOutput(selected,ref still)!=0||!still)throw new InvalidDataException("State changed during concurrent read.");
        }catch(Exception ex) when(ex is InvalidDataException or InvalidOperationException or ArgumentException){table.Rows.Clear();table.Rows.Add("",selected,"",null,null,null,null,"NOT CHECKED: "+ex.Message);}
        ShowTable("Concurrent P-V-drift witness",table);
    }
}
