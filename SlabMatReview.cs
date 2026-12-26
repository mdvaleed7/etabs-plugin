using System.Data;
using System.Globalization;
using System.Xml.Linq;
namespace CSiNET8PluginExample1;

// No code coefficients or native shell sign conversion: reviewed, transformed, per-metre demands only.
internal static class SlabMatReview
{
    internal const string Notice="REVIEWED GEOMETRY ONLY — NOT FOR CONSTRUCTION. No adopted code compliance, anchorage, lap, punching or native results qualification.";
    internal record Panel(string Id,string Story,string Property,string SourceHash,string Code,string GeometryBasis,string AxesBasis,string SupportBasis,
        string ActionType,double X,double Y,double D,double Cover,double Fck,double Fy,double MinimumClear,double Density,bool Reviewed,bool OpeningBase=false);
    internal record ActionRow(string Key,double Mx,double My,double Vx,double Vy,double XBottom,double XTop,double YBottom,double YTop,string Basis);
    internal record MatInput(string Id,double Diameter,double MaxPitch,double MinSteel,double? ReviewedCut,string Basis);
    internal record Mat(string Id,double Dia,double Pitch,double Provided,double Required,string Governing,int Count,double FaceDepth,double InPanelLength,double? Cut,double? Mass,double InPanelMass,double EdgeOffset);
    internal record Line(string Layer,double X,double Y,double X2,double Y2);
    internal record Result(Panel Panel,Mat[] Mats,ActionRow[] Actions,DataTable Schedule,DataTable Basis);
    internal static readonly string[] MatIds=["XB","XT","YB","YT"];
    static bool Positive(double x)=>double.IsFinite(x)&&x>0;
    static bool Nonnegative(double x)=>double.IsFinite(x)&&x>=0;
    static bool Named(string s)=>!string.IsNullOrWhiteSpace(s)&&!s.Any(char.IsControl);
    static void Need(bool yes,string issue){if(!yes)throw new InvalidDataException(issue);}
    internal static Result Build(Panel p,string[] roster,ActionRow[] actions,MatInput[] inputs)
    {
        Need(p.Reviewed&&new[]{p.Id,p.Story,p.Property,p.Code,p.GeometryBasis,p.AxesBasis,p.SupportBasis}.All(Named)
            &&p.SourceHash.Length==64&&p.SourceHash.All(Uri.IsHexDigit),"Review exact panel ID, property, model SHA256, code and geometry/axis/support provenance.");
        Need(p.ActionType is "OneWay" or "TwoWay","Only reviewed rectangular beam-supported one/two way panels; no flat slab, cantilever or irregular geometry. Openings require explicit separate clipping and trim review.");
        Need(new[]{p.X,p.Y,p.D,p.Cover,p.Fck,p.Fy,p.MinimumClear,p.Density}.All(Positive)&&p.X>2*p.Cover&&p.Y>2*p.Cover&&p.X<=30000&&p.Y<=30000,
            "Invalid or unsupported rectangular geometry/materials.");
        Need(roster.Length is >0 and <=10000&&roster.All(Named)&&roster.Distinct(StringComparer.Ordinal).Count()==roster.Length
            &&actions.Select(a=>a.Key).Distinct(StringComparer.Ordinal).Count()==actions.Length&&roster.ToHashSet(StringComparer.Ordinal).SetEquals(actions.Select(a=>a.Key)),
            "Exact reviewed case/step/strip/station roster must be supplied once, with no missing/extra rows.");
        Need(actions.All(a=>Named(a.Basis)&&new[]{a.Mx,a.My,a.Vx,a.Vy}.All(double.IsFinite)&&new[]{a.XBottom,a.XTop,a.YBottom,a.YTop}.All(Nonnegative)
            &&(a.Mx<=0||a.XBottom>0)&&(a.Mx>=0||a.XTop>0)&&(a.My<=0||a.YBottom>0)&&(a.My>=0||a.YTop>0)),
            "Signed transformed moments require positive independently reviewed tension-face steel, and concurrent shear/action basis.");
        Need(inputs.Length==4&&inputs.Select(i=>i.Id).Distinct(StringComparer.Ordinal).Count()==4&&MatIds.ToHashSet().SetEquals(inputs.Select(i=>i.Id)),
            "Supply each exact XB, XT, YB, YT input once.");
        Need(inputs.All(i=>Named(i.Basis)&&Positive(i.Diameter)&&Positive(i.MaxPitch)&&Positive(i.MinSteel)&&i.Diameter<=p.D/2
            &&(i.ReviewedCut is null||Positive(i.ReviewedCut.Value))),"Each mat needs a reviewed bar diameter, maximum pitch, minimum steel and basis; cut absent or positive.");
        var by=inputs.ToDictionary(i=>i.Id); var mats=new List<Mat>();
        double Lower(string face)=>p.Cover+by["X"+face].Diameter+by["Y"+face].Diameter;
        Need(p.D-Lower("B")-Lower("T")>=p.MinimumClear,"Top/bottom two-layer mats collide or lack reviewed central clear gap.");
        foreach(string id in MatIds)
        {
            var i=by[id]; bool x=id[0]=='X';string face=id[1].ToString();
            double spread=x?p.Y:p.X, run=x?p.X:p.Y, dia=i.Diameter, offset=p.Cover+dia/2;
            double width=spread-2*offset,length=run-2*p.Cover, area=Math.PI*dia*dia/4;
            double Ask(ActionRow a)=>id switch{"XB"=>a.XBottom,"XT"=>a.XTop,"YB"=>a.YBottom,_=>a.YTop};
            var gov=actions.OrderByDescending(Ask).ThenBy(a=>a.Key,StringComparer.Ordinal).First();
            double req=Math.Max(i.MinSteel,Ask(gov)), max=Math.Min(i.MaxPitch,1000*area/req);
            // First and last bar at same cover; equal center distances within reviewed maximum.
            Need(width>0&&length>0&&max>0&&width/max<=4999,"Invalid strip geometry or excessive bar count.");
            int intervals=(int)Math.Ceiling(width/max);double pitch=width/intervals;
            Need(pitch-dia+1e-9>=p.MinimumClear,"Selected diameter cannot meet required steel, pitch and minimum clear spacing together.");
            double provided=1000*area/pitch, depth=p.Cover+(x?0:by["X"+face].Diameter)+dia/2;
            double volumePerMm=area/1e9, unitMass=volumePerMm*p.Density;
            Need(i.ReviewedCut is null||i.ReviewedCut.Value>=length,"Reviewed total cut cannot be shorter than shown in-panel bar length.");
            mats.Add(new(id,dia,pitch,provided,req,Ask(gov)>=i.MinSteel?gov.Key:"REVIEWED MINIMUM",intervals+1,depth,length,i.ReviewedCut,
                i.ReviewedCut is double c?c*(intervals+1)*unitMass:null,length*(intervals+1)*unitMass,offset));
        }
        var t=new DataTable(p.OpeningBase?"UNCUT opening baseline — NOT EXPORTABLE":"Rectangular slab reviewed mats — draft");
        foreach(var col in new[]{"Mat","Dia mm","Actual pitch mm","Provided mm²/m","Reviewed required mm²/m","Governing source","Count","Depth from face mm","In-panel length each mm","In-panel kg","Reviewed cut each mm","Reviewed cut kg","Status"}) t.Columns.Add(col);
        string N(double v)=>v.ToString("0.###",CultureInfo.InvariantCulture);
        foreach(var m in mats)t.Rows.Add(m.Id,N(m.Dia),N(m.Pitch),N(m.Provided),N(m.Required),m.Governing,m.Count,N(m.FaceDepth),N(m.InPanelLength),N(m.InPanelMass),
            m.Cut is double c?N(c):"NOT CHECKED",m.Mass is double mass?N(mass):"NOT CHECKED",p.OpeningBase?"UNCUT BASELINE — not valid opening detail":"Meets supplied steel/spacing only");
        var b=new DataTable("Source, concurrent signed actions and limits");
        b.Columns.Add("Evidence");b.Columns.Add("Reviewed value");b.Columns.Add("Basis");
        b.Rows.Add("Panel",p.Id+" / "+p.Story+" / "+p.Property,p.SourceHash);
        b.Rows.Add("Code",p.Code,"Adopted code verification NOT CHECKED");
        if(p.OpeningBase)b.Rows.Add("Opening base","UNCUT theoretical grid only","Actual open slab demand must be independently reviewed; opening/trim route required; uncut package blocked.");
        b.Rows.Add("Geometry",N(p.X)+" × "+N(p.Y)+" × "+N(p.D)+" mm; clear cover "+N(p.Cover),p.GeometryBasis);
        b.Rows.Add("Supports",p.ActionType,p.SupportBasis);b.Rows.Add("Axes/sign", "Positive bottom tension; negative top; transformed effective moments incl twisting as reviewed",p.AxesBasis);
        b.Rows.Add("Materials",$"fck {N(p.Fck)} MPa; fy {N(p.Fy)} MPa; minimum clear {N(p.MinimumClear)} mm; density {N(p.Density)} kg/m³","Reviewed, not verified code");
        foreach(var a in actions)b.Rows.Add(a.Key,$"Mx/My {N(a.Mx)}/{N(a.My)} kNm/m; Vx/Vy {N(a.Vx)}/{N(a.Vy)} kN/m; XB/XT/YB/YT required {N(a.XBottom)}/{N(a.XTop)}/{N(a.YBottom)}/{N(a.YTop)} mm²/m",a.Basis);
        foreach(var i in inputs)b.Rows.Add(i.Id,$"Dia {N(i.Diameter)}; max pitch {N(i.MaxPitch)}; min steel {N(i.MinSteel)}; reviewed cut {(i.ReviewedCut is double c?N(c):"not supplied")}",i.Basis);
        foreach(string check in new[]{"Adopted code minimum reinforcement / max pitch","Flexural resistance and interaction","One-way shear","Deflection","Crack width","Corner restraint/torsion","Anchorage/laps/curtailment/support extension","Punching / irregular / openings"}) b.Rows.Add(check,"NOT CHECKED",Notice);
        return new(p,mats.ToArray(),actions.ToArray(),t,b);
    }
    internal static Line[] Drawing(Result r)
    {
        var p=r.Panel;double gap=Math.Max(500,p.X*.15);var lines=new List<Line>();
        foreach(var face in new[]{"B","T"})
        {
            double o=face=="T"?p.X+gap:0;
            lines.AddRange([new(face+"_PANEL",o,0,o+p.X,0),new(face+"_PANEL",o+p.X,0,o+p.X,p.Y),new(face+"_PANEL",o+p.X,p.Y,o,p.Y),new(face+"_PANEL",o,p.Y,o,0)]);
            foreach(var m in r.Mats.Where(m=>m.Id.EndsWith(face)))
                for(int j=0;j<m.Count;j++)
                {
                    double v=m.EdgeOffset+j*m.Pitch;
                    lines.Add(m.Id[0]=='X'?new(m.Id,o+p.Cover,v,o+p.X-p.Cover,v):new(m.Id,o+v,p.Cover,o+v,p.Y-p.Cover));
                }
        }
        return lines.ToArray();
    }
    internal static string Svg(Result r)
    {
        XNamespace s="http://www.w3.org/2000/svg";var p=r.Panel;double gap=Math.Max(500,p.X*.15),w=2*p.X+gap;
        var svg=new XElement(s+"svg",new XAttribute("viewBox",FormattableString.Invariant($"-200 -600 {w+400} {p.Y+850}")),new XAttribute("width",1100),
            new XElement(s+"title",p.Id+" slab review: "+Notice),new XElement(s+"text",new XAttribute("x",0),new XAttribute("y",-400),new XAttribute("font-size",180),"BOTTOM — "+p.Id+" — NOT FOR CONSTRUCTION"),
            new XElement(s+"text",new XAttribute("x",p.X+gap),new XAttribute("y",-150),new XAttribute("font-size",180),"TOP — geometry only"));
        foreach(var l in Drawing(r))svg.Add(new XElement(s+"line",new XAttribute("x1",l.X),new XAttribute("y1",p.Y-l.Y),new XAttribute("x2",l.X2),new XAttribute("y2",p.Y-l.Y2),
            new XAttribute("stroke",l.Layer.EndsWith("PANEL")?"black":l.Layer.StartsWith("X")?"#b52d38":"#2463a8"),new XAttribute("stroke-width",l.Layer.EndsWith("PANEL")?8:3),new XAttribute("class",l.Layer)));
        return svg.ToString();
    }
    internal static string Dxf(Result r)
    {
        var sb=new System.Text.StringBuilder();void Pair(int c,object v){sb.Append(c.ToString(CultureInfo.InvariantCulture)).Append("\r\n").Append(Convert.ToString(v,CultureInfo.InvariantCulture)).Append("\r\n");}
        Pair(0,"SECTION");Pair(2,"HEADER");Pair(9,"$INSUNITS");Pair(70,4);Pair(0,"ENDSEC");Pair(0,"SECTION");Pair(2,"ENTITIES");
        foreach(var l in Drawing(r)){Pair(0,"LINE");Pair(8,l.Layer);Pair(10,l.X);Pair(20,l.Y);Pair(30,0);Pair(11,l.X2);Pair(21,l.Y2);Pair(31,0);}
        Pair(0,"TEXT");Pair(8,"REVIEW_ONLY");Pair(10,0);Pair(20,-300);Pair(30,0);Pair(40,150);Pair(1,"NOT FOR CONSTRUCTION - BOTTOM LEFT / TOP RIGHT, mm");
        Pair(0,"ENDSEC");Pair(0,"EOF");return sb.ToString();
    }
}
