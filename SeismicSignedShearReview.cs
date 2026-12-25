using System.Data;
using ETABSv1;
using static CSiNET8PluginExample1.SeismicReviewEngine;
using static CSiNET8PluginExample1.AnalysisTables;
namespace CSiNET8PluginExample1;
internal sealed partial class SeismicReviewForm
{
    // Strict normal vertical-member band only. A crossing brace, multi-storey shell,
    // unlabelled wall, partial end station or unresolved pier axis holds the partition.
    private void ConcurrentSignedShear()
    {
        var summary=Sheet("Concurrent signed bottom shear partition","Story","Case","Axis","Frame (kN)","Pier (kN)","Sum (kN)","Native story (kN)","Residual (kN)","Closure tolerance (kN)","Frame / story (%)","Pier / story (%)","Sign basis","Review");
        var detail=Sheet("Concurrent member identity and raw signs","Story","Case","Step","Source","Owner","Physical members","V2 kN","V3 kN","Axis 2 projection","Axis 3 projection","Bottom cut direction","Reviewed signed kN");
        string story=_floor.Text,selected=_load.Text,axis=AlongX?"X":"Y";
        try
        {
            if(_signedFrame.SelectedIndex<1||_signedPier.SelectedIndex<1||_signedStory.SelectedIndex<1||string.IsNullOrWhiteSpace(_signedBasis.Text))
                throw new InvalidDataException("Select and document independently reviewed frame, pier and story force sign mapping. Never fit signs to the closure residual.");
            int Sign(ComboBox c)=>c.SelectedIndex==1?1:-1;
            var convention=new SignedShearEvidence.Convention(Sign(_signedFrame),Sign(_signedPier),Sign(_signedStory),_signedBasis.Text.Trim());
            int n=0;string[] cases=[];int[] status=[];eLoadCaseType kind=default;int subtype=0;bool chosen=false;
            if(!_model.GetModelIsLocked()||_model.GetModelFilename()!=_file||_model.GetPresentUnits()!=_display||
                _model.Analyze.GetCaseStatus(ref n,ref cases,ref status)!=0||!TallLiveEvidence.Finished(n,cases,status).Contains(selected)||
                _model.LoadCases.GetTypeOAPI(selected,ref kind,ref subtype)!=0||kind!=eLoadCaseType.LinearStatic||
                _model.Results.Setup.GetCaseSelectedForOutput(selected,ref chosen)!=0||!chosen)
                throw new InvalidDataException("Exact Finished selected linear-static case required; spectrum/envelope or combination scope not checked.");
            var index=Array.FindIndex(_stories,s=>s.Name==story);
            if(index<0)throw new InvalidDataException("Unknown exact story.");
            double top=_stories[index].ElevationM,bottom=index==0?_base:_stories[index-1].ElevationM;
            if(top-bottom<=.002)throw new InvalidDataException("Invalid story height.");
            var points=Points();var expected=new Dictionary<(string Kind,string Id),List<string>>();
            var columns=new Dictionary<string,(double StationM,double[] Axes,int CutDirection)>(StringComparer.Ordinal);
            void Owner(string kind,string id,string obj)
            {
                if(string.IsNullOrWhiteSpace(id))throw new InvalidDataException("Missing owner of "+obj);
                if(!expected.TryGetValue((kind,id),out var list))expected.Add((kind,id),list=[]);
                list.Add(obj);
            }
            bool Band(double low,double high)
            {
                // Horizontal joints at the boundary do not cross the cut. Every crossing object
                // must cover exactly the selected story, rather than selecting an interior station.
                if(high<=bottom+.001||low>=top-.001||high-low<=.001||low>bottom+.001)return false;
                if(Math.Abs(low-bottom)>.001||Math.Abs(high-top)>.001)throw new InvalidDataException("Unsupported multi-level/partial-height crossing at selected bottom cut.");
                return true;
            }
            string[] ids=[];var frames=_model.FrameObj;
            if(frames.GetNameList(ref n,ref ids)!=0||n<0||(n>0&&ids?.Length!=n)||n>0&&ids.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=n)
                throw new InvalidDataException("Incomplete global frame roster.");
            foreach(string id in n==0?Array.Empty<string>():ids)
            {
                string a="",b="",pier="";
                if(frames.GetPoints(id,ref a,ref b)!=0||!points.TryGetValue(a,out var p)||!points.TryGetValue(b,out var q))
                    throw new InvalidDataException("Missing exact frame geometry: "+id);
                if(!Band(Math.Min(p.Z,q.Z),Math.Max(p.Z,q.Z)))continue;
                if(double.Hypot(q.X-p.X,q.Y-p.Y)>.001)throw new InvalidDataException("Sloping crossing frame held: "+id);
                eFrameDesignOrientation orientation=default;
                if(frames.GetDesignOrientation(id,ref orientation)!=0||orientation!=eFrameDesignOrientation.Column||frames.GetPier(id,ref pier)!=0)
                    throw new InvalidDataException("Non-column or unresolved frame ownership: "+id);
                if(!string.IsNullOrWhiteSpace(pier)&&!pier.Equals("None",StringComparison.OrdinalIgnoreCase)){Owner("Pier",pier,"frame:"+id);continue;}
                double[] tr=[];
                if(frames.GetTransformationMatrix(id,ref tr,true)!=0||tr?.Length!=9||tr.Any(v=>!double.IsFinite(v)))
                    throw new InvalidDataException("Missing frame axis matrix: "+id);
                _=GlobalMode(tr,0,1,0); // validate orthonormal matrix before projection.
                double det=tr[0]*(tr[4]*tr[8]-tr[5]*tr[7])-tr[1]*(tr[3]*tr[8]-tr[5]*tr[6])+tr[2]*(tr[3]*tr[7]-tr[4]*tr[6]);
                if(Math.Abs(det-1)>1e-5)throw new InvalidDataException("Frame axes are not right-handed: "+id);
                int cut=q.Z>p.Z?1:-1;
                if(Math.Abs(tr[6]-cut)>1e-5)throw new InvalidDataException("Local 1 axis conflicts with exact I/J geometry: "+id);
                columns.Add(id,(cut>0?0:Math.Abs(q.Z-p.Z),tr,cut));Owner("Frame",id,"frame:"+id);
            }
            var areas=_model.AreaObj;ids=[];
            if(areas.GetNameList(ref n,ref ids)!=0||n<0||(n>0&&ids?.Length!=n)||n>0&&ids.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=n)
                throw new InvalidDataException("Incomplete global area roster.");
            foreach(string id in n==0?Array.Empty<string>():ids)
            {
                int count=0;string[] vertices=[];bool opening=false;string pier="";
                if(areas.GetPoints(id,ref count,ref vertices)!=0||count<3||vertices?.Length!=count||vertices.Any(v=>!points.ContainsKey(v))||areas.GetOpening(id,ref opening)!=0)
                    throw new InvalidDataException("Missing exact shell geometry: "+id);
                if(opening)continue;
                var p=vertices.Select(v=>points[v]).ToArray();
                if(!Band(p.Min(v=>v.Z),p.Max(v=>v.Z)))continue;
                eAreaDesignOrientation orientation=default;
                if(areas.GetDesignOrientation(id,ref orientation)!=0||orientation!=eAreaDesignOrientation.Wall||areas.GetPier(id,ref pier)!=0||
                    string.IsNullOrWhiteSpace(pier)||pier.Equals("None",StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Unlabelled or unsupported crossing shell: "+id);
                Owner("Pier",pier,"area:"+id);
            }
            var roster=expected.Select(p=>new SignedShearEvidence.Member(p.Key.Id,p.Key.Kind,p.Value.ToArray())).ToArray();
            var rows=new List<SignedShearEvidence.Row>();
            DataRow[] Selected(DataTable t)=>t.AsEnumerable().Where(r=>Required(r,"Story")==story&&Required(r,"OutputCase")==selected).ToArray();
            bool Bottom(DataRow r)=>new[]{"Bottom","Bot"}.Contains(Required(r,"Location"),StringComparer.OrdinalIgnoreCase);
            if(columns.Count>0)
            {
                var table=Read(_model,"Element Forces - Columns");CheckUnits(table,true,"V2","V3");CheckUnits(table,false,"Station");
                var colRows=Selected(table);
                // A labelled frame is represented by its pier result; never add its own row.
                var known=roster.SelectMany(m=>m.PhysicalIds).Where(k=>k.StartsWith("frame:",StringComparison.Ordinal)).Select(k=>k[6..]).ToHashSet(StringComparer.Ordinal);
                if(colRows.Any(r=>!known.Contains(Required(r,"UniqueName"))))throw new InvalidDataException("Unexpected frame member in exact story column result table.");
                foreach(var entry in columns)
                {
                    var m=entry.Value;
                    var match=colRows.Where(r=>Required(r,"UniqueName")==entry.Key&&Math.Abs(Value(r,"Station")*_units.Metres-m.StationM)<=.0001).ToArray();
                    if(match.Length!=1)throw new InvalidDataException("Missing/duplicate physical bottom column station: "+entry.Key);
                    var r=match[0];
                    rows.Add(new(entry.Key,"Frame",selected,DriftEvidence.Step(r),Value(r,"V2")*_units.Kilonewtons,Value(r,"V3")*_units.Kilonewtons,
                        m.Axes[AlongX?1:4],m.Axes[AlongX?2:5],m.CutDirection));
                }
            }
            if(roster.Any(m=>m.Kind=="Pier"))
            {
                var forces=Read(_model,"Pier Forces");CheckUnits(forces,true,"V2","V3");
                var props=Read(_model,"Pier Section Properties");var ang=props.Columns.Cast<DataColumn>().Single(c=>c.ColumnName.Contains("AxisAngle",StringComparison.OrdinalIgnoreCase));
                var angleUnit=ang.ExtendedProperties["unit"]?.ToString()?.Trim();
                if(angleUnit is null||!(angleUnit.Equals("deg",StringComparison.OrdinalIgnoreCase)||angleUnit.Equals("degrees",StringComparison.OrdinalIgnoreCase)||angleUnit.Equals("degree",StringComparison.OrdinalIgnoreCase)||angleUnit=="°"))
                    throw new InvalidDataException("Cannot verify pier local axis angle in degrees.");
                var selectedRows=Selected(forces).Where(Bottom).ToArray();
                if(selectedRows.Length!=roster.Count(m=>m.Kind=="Pier"))throw new InvalidDataException("Missing/extra/duplicate bottom pier results.");
                foreach(var m in roster.Where(m=>m.Kind=="Pier"))
                {
                    var match=selectedRows.Where(r=>Required(r,"Pier")==m.Owner).ToArray();
                    var prop=props.AsEnumerable().Where(r=>Required(r,"Story")==story&&Required(r,"Pier")==m.Owner).ToArray();
                    if(match.Length!=1||prop.Length!=1)throw new InvalidDataException("Missing/ambiguous pier result or axis: "+m.Owner);
                    var r=match[0];double angle=Value(prop[0],ang.ColumnName)*Math.PI/180;
                    var (s,c)=Math.SinCos(angle);
                    rows.Add(new(m.Owner,"Pier",selected,DriftEvidence.Step(r),Value(r,"V2")*_units.Kilonewtons,Value(r,"V3")*_units.Kilonewtons,AlongX?c:s,AlongX?-s:c,1));
                }
            }
            string field=AlongX?"VX":"VY";
            var storyForces=Read(_model,"Story Forces");CheckUnits(storyForces,true,field);
            var storyRows=Selected(storyForces).Where(Bottom).ToArray();
            if(storyRows.Length!=1)throw new InvalidDataException("Missing/ambiguous exact story Bottom row.");
            var sr=storyRows[0];var step=DriftEvidence.Step(sr);
            // Tables may omit zero-valued step columns. The explicit raw metadata is retained;
            // only recognized single-value fields from the verified linear static case are equivalent.
            if(!step.SingleStatic||rows.Any(r=>!r.Step.SingleStatic))throw new InvalidDataException("Nonconcurrent result step.");
            var canonical=new DriftEvidence.StepIdentity("Single Value","0","");
            var normalized=rows.Select(r=>r with{Step=canonical}).ToArray();
            bool still=false;
            if(_model.GetModelFilename()!=_file||_model.GetPresentUnits()!=_display||!_model.GetModelIsLocked()||
                _model.Results.Setup.GetCaseSelectedForOutput(selected,ref still)!=0||!still)throw new InvalidDataException("Model or output selection changed during read.");
            var result=SignedShearEvidence.Evaluate(selected,roster,normalized,Value(sr,field)*_units.Kilonewtons,canonical,convention);
            foreach(var r in rows)
            {
                var m=roster.Single(v=>v.Owner==r.Owner&&v.Kind==r.Kind);
                detail.Rows.Add(story,selected,r.Step.Display,r.Kind,r.Owner,string.Join("; ",m.PhysicalIds),r.RawV2,r.RawV3,r.Axis2,r.Axis3,r.CutDirection,SignedShearEvidence.Project(r,convention));
            }
            summary.Rows.Add(story,selected,axis,result.Frames,result.Piers,result.Sum,result.Story,result.Residual,result.Limit,result.FrameShare,result.PierShare,
                $"Frame ×{convention.Frame}; pier ×{convention.Pier}; story ×{convention.Story}; story step {step.Display}; {convention.Basis}",result.Review);
        }
        catch(Exception ex) when(ex is InvalidDataException or InvalidOperationException or ArgumentException)
        {summary.Rows.Add(story,selected,axis,null,null,null,null,null,null,null,null,null,"NOT CHECKED: "+ex.Message);}
        ShowTable("Concurrent signed partition",summary);
        if(detail.Rows.Count>0)ShowTable("Concurrent ownership & signed inputs",detail);
    }
}
