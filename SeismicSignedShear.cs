using System.Data;
using ETABSv1;
using static CSiNET8PluginExample1.SeismicReviewEngine;
using static CSiNET8PluginExample1.AnalysisTables;

namespace CSiNET8PluginExample1;

internal sealed partial class SeismicReviewForm
{
    private void NativeSignedShearEvidence(string story,string selected)
    {
        var table=Sheet("Signed story shear partition","Storey","Case","Step","Source","Member","Signed shear (kN)","Review");
        try
        {
            int n=0;string[] names=[];int[] states=[];eLoadCaseType kind=default;int subtype=0;bool output=false;
            if(_pierSign.SelectedIndex==0||_storySign.SelectedIndex==0)throw new InvalidDataException("Review native pier and story signs against an independent benchmark, then select both mappings.");
            if(!_model.GetModelIsLocked()||_model.Analyze.GetCaseStatus(ref n,ref names,ref states)!=0||
                !TallLiveEvidence.Finished(n,names,states).Contains(selected)||_model.LoadCases.GetTypeOAPI(selected,ref kind,ref subtype)!=0||
                kind!=eLoadCaseType.LinearStatic||_model.Results.Setup.GetCaseSelectedForOutput(selected,ref output)!=0||!output)
                throw new InvalidDataException("Require one finished, selected linear-static case.");
            double pierSign=_pierSign.SelectedIndex==1?1:-1,storySign=_storySign.SelectedIndex==1?1:-1;
            static string Step(DataRow r)
            {
                string type=r.Table.Columns.Contains("StepType")?r["StepType"].ToString()!.Trim():"";
                if(type is not ("" or "None" or "Static"))throw new InvalidDataException("Envelope or multistep results are held.");
                return r.Table.Columns.Contains("StepNumber")&&!string.IsNullOrWhiteSpace(r["StepNumber"].ToString())
                    ? Value(r,"StepNumber").ToString("R",System.Globalization.CultureInfo.InvariantCulture):"0";
            }
            DataRow[] Rows(DataTable t)=>t.AsEnumerable().Where(r=>Required(r,"Story")==story&&Required(r,"OutputCase")==selected).ToArray();
            var force=Read(_model,"Story Forces");string axis=AlongX?"VX":"VY";CheckUnits(force,true,axis);
            var reference=Rows(force).Where(r=>Required(r,"Location").StartsWith("Bot",StringComparison.OrdinalIgnoreCase)).ToArray();
            if(reference.Length!=1)throw new InvalidDataException("Require one exact story bottom force.");
            string step=Step(reference[0]);double storyValue=storySign*Value(reference[0],axis)*_units.Kilonewtons;
            var expectedPiers=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var freeColumns=new HashSet<string>(StringComparer.OrdinalIgnoreCase);var frames=_model.FrameObj;var areas=_model.AreaObj;
            if(areas.GetNameListOnStory(story,ref n,ref names)!=0||n<0||(names?.Length??0)!=n)throw new InvalidDataException("Incomplete shell roster.");
            foreach(string id in names)
            {
                eAreaDesignOrientation orientation=default;bool opening=false;string pier="";
                if(areas.GetDesignOrientation(id,ref orientation)!=0)throw new InvalidDataException("Unknown shell orientation.");
                if(orientation!=eAreaDesignOrientation.Wall)continue;
                if(areas.GetOpening(id,ref opening)!=0)throw new InvalidDataException("Unknown opening.");
                if(opening)continue;
                if(areas.GetPier(id,ref pier)!=0||string.IsNullOrWhiteSpace(pier)||pier.Equals("None",StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Unlabelled wall "+id);
                expectedPiers.Add(pier);
            }
            if(frames.GetNameListOnStory(story,ref n,ref names)!=0||n<0||(names?.Length??0)!=n)throw new InvalidDataException("Incomplete frame roster.");
            foreach(string id in names)
            {
                eFrameDesignOrientation orientation=default;string pier="";
                if(frames.GetDesignOrientation(id,ref orientation)!=0||frames.GetPier(id,ref pier)!=0)throw new InvalidDataException("Unknown frame membership.");
                if(!string.IsNullOrWhiteSpace(pier)&&!pier.Equals("None",StringComparison.OrdinalIgnoreCase))expectedPiers.Add(pier);
                else if(orientation==eFrameDesignOrientation.Column)freeColumns.Add(id);
            }
            var items=new List<SignedShearPartition.Contribution>();
            if(freeColumns.Count>0)
            {
                var columns=Read(_model,"Element Forces - Columns");CheckUnits(columns,true,"V2","V3");
                var groups=Rows(columns).GroupBy(r=>Required(r,"UniqueName"),StringComparer.OrdinalIgnoreCase).ToDictionary(g=>g.Key,g=>g.ToArray(),StringComparer.OrdinalIgnoreCase);
                if(freeColumns.Any(id=>!groups.ContainsKey(id)))throw new InvalidDataException("Missing unlabelled column result.");
                foreach(string id in freeColumns)
                {
                    double[] matrix=[];if(frames.GetTransformationMatrix(id,ref matrix,true)!=0||matrix.Length!=9||matrix.Any(v=>!double.IsFinite(v)))
                        throw new InvalidDataException("Unknown frame axes: "+id);
                    var rows=groups[id];double station=matrix[6]>0?rows.Min(r=>Value(r,"Station")):rows.Max(r=>Value(r,"Station"));
                    var bottom=rows.Where(r=>Math.Abs(Value(r,"Station")-station)<1e-8).ToArray();
                    if(bottom.Length!=1)throw new InvalidDataException("Ambiguous bottom station for "+id);
                    var r=bottom[0];double value=SignedShearPartition.BottomFrame(Value(r,"V2"),Value(r,"V3"),
                        matrix[AlongX?1:4],matrix[AlongX?2:5],matrix[6])*_units.Kilonewtons;
                    items.Add(new(id,false,selected,Step(r),value));
                }
            }
            if(expectedPiers.Count>0)
            {
                var pier=Read(_model,"Pier Forces");CheckUnits(pier,true,"V2","V3");
                var bottom=Rows(pier).Where(r=>Required(r,"Location").StartsWith("Bot",StringComparison.OrdinalIgnoreCase)).ToArray();
                if(bottom.Length!=expectedPiers.Count||!bottom.Select(r=>Required(r,"Pier")).ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(expectedPiers))
                    throw new InvalidDataException("Incomplete or duplicate pier bottom roster.");
                var sections=Read(_model,"Pier Section Properties");
                string angle=sections.Columns.Cast<DataColumn>().Single(c=>c.ColumnName.Contains("AxisAngle",StringComparison.OrdinalIgnoreCase)).ColumnName;
                string angleUnit=sections.Columns[angle]!.ExtendedProperties["unit"]?.ToString()?.Trim()??"";
                if(!new[]{"deg","degree","degrees"}.Contains(angleUnit,StringComparer.OrdinalIgnoreCase))
                    throw new InvalidDataException("Cannot verify pier axis angle in degrees.");
                foreach(var r in bottom)
                {
                    string id=Required(r,"Pier");var section=sections.AsEnumerable().Where(q=>Required(q,"Story")==story&&Required(q,"Pier")==id).ToArray();
                    if(section.Length!=1)throw new InvalidDataException("Unknown pier axis "+id);
                    var (s,c)=Math.SinCos(Value(section[0],angle)*Math.PI/180);
                    double value=(Value(r,"V2")*(AlongX?c:s)+Value(r,"V3")*(AlongX?-s:c))*_units.Kilonewtons*pierSign;
                    items.Add(new(id,true,selected,Step(r),value));
                }
            }
            var sum=SignedShearPartition.Sum(selected,step,storyValue,items);
            bool still=false;if(_model.GetModelFilename()!=_file||_model.GetPresentUnits()!=_display||!_model.GetModelIsLocked()||
                _model.Results.Setup.GetCaseSelectedForOutput(selected,ref still)!=0||!still)throw new InvalidDataException("Model or output selection changed.");
            foreach(var item in items)table.Rows.Add(story,selected,step,item.Pier?"Pier (includes assigned frames)":"Unassigned column",item.Id,item.Value,"Signed projection");
            table.Rows.Add(story,selected,step,"Frame sum","",sum.Frames,"");table.Rows.Add(story,selected,step,"Pier sum","",sum.Piers,"");
            table.Rows.Add(story,selected,step,"Story reference","",storyValue,"User-reviewed sign mapping");
            table.Rows.Add(story,selected,step,"Residual","",sum.Residual,"Review other resisting systems, offsets and sign mapping. Equilibrium not certified.");
        }
        catch(Exception ex) when(ex is InvalidDataException or InvalidOperationException or ArgumentException)
        {table.Rows.Clear();table.Rows.Add(story,selected,"","NOT CHECKED","",null,ex.Message);}
        ShowTable("Signed partition",table);
    }
}
