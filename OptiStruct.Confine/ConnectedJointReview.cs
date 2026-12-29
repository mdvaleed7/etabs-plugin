using System.Data;
using System.Globalization;
using System.Net;
using System.Text;
namespace CSiNET8PluginExample1;
internal static class ConnectedJointReview
{
    internal sealed record Point(string Id,double X,double Y,double Z);
    internal sealed record End(string Id,string Label,string Story,string Section,string Kind,string NativeEnd,Point Joint,Point Other)
    {
        public double Length=>Math.Sqrt(Math.Pow(Other.X-Joint.X,2)+Math.Pow(Other.Y-Joint.Y,2)+Math.Pow(Other.Z-Joint.Z,2));
        public double Station=>NativeEnd=="I"?0:Length;
        public string Side
        {
            get
            {
                double dx=Other.X-Joint.X,dy=Other.Y-Joint.Y,dz=Other.Z-Joint.Z,tol=Math.Max(.5,Length*1e-6);
                if(Kind=="Column"&&Math.Abs(dx)<=tol&&Math.Abs(dy)<=tol&&Math.Abs(dz)>tol)return dz>0?"Above":"Below";
                if(Kind=="Beam"&&Math.Abs(dz)<=tol)
                {
                    if(Math.Abs(dy)<=tol&&Math.Abs(dx)>tol)return dx>0?"+X":"-X";
                    if(Math.Abs(dx)<=tol&&Math.Abs(dy)>tol)return dy>0?"+Y":"-Y";
                }
                return "Unsupported";
            }
        }
    }
    internal sealed record Other(int Type,string Id,int PointNumber);
    internal sealed record Roster(string Model,string Units,string SavedHash,string Joint,string Label,string Story,End[] Ends,Other[] Others);
    internal sealed record Capacity(string Member,string NativeEnd,string Axis,double Positive,double Negative,string Evidence);
    internal sealed record ActionRow(string Member,string NativeEnd,string Case,string StepType,double Step,double Station,double P,double V2,double V3,double T,double M2,double M3);
    internal sealed record Result(DataTable Geometry,DataTable CapacityRows,DataTable Summary,DataTable? Actions,DataTable Basis);
    private static InvalidDataException Bad(string s)=>new("Joint review NOT CHECKED: "+s);
    private static bool Valid(string s)=>!string.IsNullOrWhiteSpace(s)&&!s.Any(char.IsControl);
    public static void Validate(Roster r)
    {
        if(new[]{r.Model,r.Units,r.Joint,r.Label,r.Story}.Any(x=>!Valid(x))||r.SavedHash.Length!=64||!r.SavedHash.All(Uri.IsHexDigit)||
            r.Ends.Length==0||r.Ends.Length>100||r.Ends.Select(e=>e.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=r.Ends.Length||
            r.Ends.Any(e=>new[]{e.Id,e.Label,e.Story,e.Section,e.Other.Id}.Any(x=>!Valid(x))||e.NativeEnd is not("I" or "J")||e.Joint.Id!=r.Joint||e.Other.Id==r.Joint||
              !new[]{e.Joint.X,e.Joint.Y,e.Joint.Z,e.Other.X,e.Other.Y,e.Other.Z,e.Length}.All(double.IsFinite)||e.Length<=.5)||
            r.Ends.Any(e=>e.Joint!=r.Ends[0].Joint)||r.Others.Any(x=>!Valid(x.Id))||
            r.Others.Select(o=>(o.Type,o.Id)).Distinct().Count()!=r.Others.Length)
            throw Bad("incomplete, duplicate or changed exact physical point/frame-end roster.");
    }
    public static DataTable GeometryTable(Roster r)
    {
        Validate(r);var t=new DataTable("Exact connected physical frame ends and other objects");
        foreach(string c in new[]{"Type","ID","Label","Story","Section","Joint end","Other point","Side","Length mm","Object station mm","ΔX mm","ΔY mm","ΔZ mm","Review"})t.Columns.Add(c,typeof(object));
        foreach(var e in r.Ends)t.Rows.Add(e.Kind,e.Id,e.Label,e.Story,e.Section,e.NativeEnd,e.Other.Id,e.Side,e.Length,e.Station,e.Other.X-e.Joint.X,e.Other.Y-e.Joint.Y,e.Other.Z-e.Joint.Z,e.Side=="Unsupported"?"NOT CHECKED for global axis capacity":"Exact end identity; centerline station, not member face");
        foreach(var o in r.Others)t.Rows.Add("Other object "+o.Type,o.Id,null,r.Story,null,null,null,null,null,null,null,null,null,$"Point number {o.PointNumber}; excluded from frame-only capacity arithmetic, independently review contribution.");
        return t;
    }
    public static (string Member,string NativeEnd,string Axis)[] Expected(Roster r)
    {
        Validate(r);
        return r.Ends.SelectMany(e=>e.Side is "+X" or "-X"?new[]{(e.Id,e.NativeEnd,"X")}:e.Side is "+Y" or "-Y"?new[]{(e.Id,e.NativeEnd,"Y")}:
            e.Side is "Above" or "Below"?new[]{(e.Id,e.NativeEnd,"X"),(e.Id,e.NativeEnd,"Y")}:Array.Empty<(string,string,string)>()).ToArray();
    }
    public static DataTable ActionTable(Roster r,string selected,ActionRow[] actions) =>
        StationTable(r,selected,actions,null);

    internal static DataTable StationTable(Roster r,string selected,ActionRow[] actions,
        IReadOnlyDictionary<string,double>? stations)
    {
        Validate(r);
        var ends=r.Ends.ToDictionary(e=>e.Id,StringComparer.Ordinal);
        if(stations!=null && (stations.Count!=ends.Count || ends.Values.Any(e=>
            !stations.TryGetValue(e.Id,out double s)||!double.IsFinite(s)||s<0||s>e.Length)))
            throw Bad("incomplete or invalid native station roster.");
        if(!Valid(selected)||actions.Length!=r.Ends.Length||actions.Select(a=>(a.Member,a.NativeEnd)).Distinct().Count()!=actions.Length||
            !actions.Select(a=>(a.Member,a.NativeEnd)).ToHashSet().SetEquals(r.Ends.Select(e=>(e.Id,e.NativeEnd)))||
            actions.Any(a=>a.Case!=selected||!(a.StepType.Length==0||a.StepType.Equals("Single Value",StringComparison.OrdinalIgnoreCase))||a.Step!=0||
                !new[]{a.Step,a.Station,a.P,a.V2,a.V3,a.T,a.M2,a.M3}.All(double.IsFinite)||
                Math.Abs(a.Station-(stations==null?ends[a.Member].Station:stations[a.Member]))>1e-3))
            throw Bad("exact concurrent linear-static native end rows missing, duplicated, wrong step or station.");
        var table=new DataTable("Concurrent original local member-end actions");
        foreach(string c in new[]{"Member","End","Case","Step type","Step number","Station from I mm","P kN","V2 kN","V3 kN","T kNm","M2 kNm","M3 kNm","Review"})table.Columns.Add(c,typeof(object));
        foreach(var a in actions)
        {
            double offset=Math.Abs(a.Station-ends[a.Member].Station);
            string location=offset>.001?$"Offset face {offset:G8} mm from joint centreline. No extrapolation.":"Centreline end.";
            table.Rows.Add(a.Member,a.NativeEnd,a.Case,a.StepType,a.Step,a.Station,a.P,a.V2,a.V3,a.T,a.M2,a.M3,
                location+" Native local actions only. Capacity and joint equilibrium not checked.");
        }
        return table;
    }
    public static Result Build(Roster r,Capacity[] capacities,double target,string basis,string scope,string terminalBasis,bool reviewed,DataTable? actions=null)
    {
        Validate(r);
        if(!reviewed||!double.IsFinite(target)||target<=0||!Valid(basis)||!Valid(scope))throw Bad("explicit independent capacity basis, target, connection scope and review required.");
        if(r.Ends.Any(e=>e.Side=="Unsupported")||r.Others.Any(o=>o.Type!=5))throw Bad("skew/inclined or other unsupported joint connection; global axis frame capacity comparison held.");
        var columns=r.Ends.Where(e=>e.Kind=="Column").ToArray();
        if(columns.Length is <1 or >2||columns.GroupBy(c=>c.Side).Any(g=>g.Count()>1)||columns.Length==1&&!Valid(terminalBasis))
            throw Bad("actual one/two-column roster and explicit reviewed terminal condition required; no doubled single-column assumption.");
        var expected=Expected(r);
        if(capacities.Length!=expected.Length||capacities.Select(c=>(c.Member,c.NativeEnd,c.Axis)).Distinct().Count()!=capacities.Length||
            !capacities.Select(c=>(c.Member,c.NativeEnd,c.Axis)).ToHashSet().SetEquals(expected)||
            capacities.Any(c=>!new[]{c.Positive,c.Negative}.All(double.IsFinite)||c.Positive<0||c.Negative<0||!Valid(c.Evidence)))
            throw Bad("complete independently supplied capacity evidence for each connected member end and aligned axis required; no design-demand substitution.");
        var detail=new DataTable("Reviewed moment capacity magnitudes by common joint rotation sense");
        foreach(string key in new[]{"Member","End","Kind","Side","Direction","Positive sense kNm","Negative sense kNm","Independent capacity / sign / axial basis"})detail.Columns.Add(key,typeof(object));
        foreach(var c in capacities){var e=r.Ends.Single(e=>e.Id==c.Member&&e.NativeEnd==c.NativeEnd);detail.Rows.Add(c.Member,c.NativeEnd,e.Kind,e.Side,c.Axis,c.Positive,c.Negative,c.Evidence);}
        var detailResults=new DataTable("Frame-only opposed end sums — arithmetic reference");
        foreach(string key in new[]{"Lateral direction","Common rotation sense","Beam negative side kNm","Beam positive side kNm","Column below kNm","Column above kNm","Beam sum kNm","Column sum kNm","Column / beam","Reviewed target","Review"})detailResults.Columns.Add(key,typeof(object));
        foreach(string axis in new[]{"X","Y"})
        foreach(bool positive in new[]{true,false})
        {
            double? Sum(string side)
            {
                var entries=capacities.Where(c=>c.Axis==axis&&r.Ends.Single(e=>e.Id==c.Member).Side==side).ToArray();
                return entries.Length==0?null:entries.Sum(c=>positive?c.Positive:c.Negative);
            }
            var bm=Sum("-"+axis);var bp=Sum("+"+axis);var low=Sum("Below");var high=Sum("Above");
            double? beam=bm.HasValue||bp.HasValue?(bm??0)+(bp??0):null,col=low.HasValue||high.HasValue?(low??0)+(high??0):null;
            if(beam.HasValue&&!double.IsFinite(beam.Value)||col.HasValue&&!double.IsFinite(col.Value))throw Bad("nonfinite aggregate capacity.");
            double? ratio=beam>0&&col.HasValue?col/beam:null;
            if(ratio.HasValue&&!double.IsFinite(ratio.Value))throw Bad("nonfinite capacity ratio.");
            string note=ratio.HasValue?(ratio>=target?"Within":"Below")+" reviewed arithmetic reference; code, effective slab, demand and joint shear NOT CHECKED.":"NOT CHECKED — no aligned beam or zero denominator.";
            detailResults.Rows.Add(axis,positive?"+":"-",bm,bp,low,high,beam,col,ratio,target,note);
        }
        var provenance=new DataTable("Joint scope and capacity basis");provenance.Columns.Add("Item");provenance.Columns.Add("Evidence");
        provenance.Rows.Add("Source",$"{r.Model} | {r.Units} | saved-file SHA256 {r.SavedHash} (not a hash of unsaved model edits) | joint {r.Joint} ({r.Story})");
        provenance.Rows.Add("Reference",basis);provenance.Rows.Add("Scope",scope);provenance.Rows.Add("Terminal condition",columns.Length==1?terminalBasis:"Actual above + below columns");
        provenance.Rows.Add("Capacity meaning","Lateral X/Y refers to bending in the corresponding vertical plane; establish common joint-rotation sign, not raw local-axis signs. Independent opposing joint-rotation magnitudes, not ETABS demand. User must establish face capacities, compatible axial load, beam slab contribution and relevant code edition. No shear-transfer/confined joint or seismic code qualification.");
        return new(GeometryTable(r),detail,detailResults,actions?.Copy(),provenance);
    }
    public static string Html(Result r)
    {
        var h=new StringBuilder("<!doctype html><html><meta charset='utf-8'><title>Connected joint review</title><style>table{width:100%;border-collapse:collapse}td,th{border:1px solid #aab;padding:4px;overflow-wrap:anywhere}</style><h1>Connected beam-column joint review — NOT FOR CONSTRUCTION</h1>");
        using var writer=new StringWriter(h,CultureInfo.InvariantCulture);
        foreach(var t in new[]{r.Basis,r.Geometry,r.CapacityRows,r.Summary,r.Actions}.Where(t=>t!=null))
            ScheduleExport.WriteReportTable(writer,t!.TableName,ScheduleExport.Rows(t),"Source review and arithmetic only.");
        return h.Append("</html>").ToString();
    }
}
