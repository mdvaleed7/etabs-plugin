using System.Data;
using System.Text.Json;
using static CSiNET8PluginExample1.ConnectedJointReview;
using static CSiNET8PluginExample1.ConnectedConfinementReview;
namespace CSiNET8PluginExample1;

/// <summary>Selected-case nominal SCWB and probable-mechanism joint shear for a strictly bounded ACI interior SMF joint.</summary>
internal static class ConnectedAciSmfReview
{
    internal const string Edition="ACI 318-19 IN-LB (2022 reapproval changes reviewed)";
    internal const string Clauses="18.7.2–3, 18.8.2–4, 15.2.8, 15.4.2.4, 21.2.4.4";
    internal const double PsiToMPa=0.006894757293168;
    internal sealed record BeamGeometry(string End,string Side,string Id,double Width,double Depth,double ClearExtension,double LargestBar,string Evidence);
    internal sealed record CaseRow(string End,string Axis,string Sense,double BelowCompression,double AboveCompression,
        double NegativeDevelopedTensionArea,double PositiveDevelopedTensionArea,double NegativeMpr,double PositiveMpr,double ColumnContribution,
        string NominalCapacityEvidence,string ProbableMechanismEvidence);
    internal sealed record Result(DataTable Checks,DataTable Basis);
    private static InvalidDataException Bad(string s)=>new("ACI special moment frame scope NOT CHECKED: "+s);
    private static bool V(string s)=>!string.IsNullOrWhiteSpace(s)&&!s.Any(char.IsControl);
    private static bool P(double d)=>double.IsFinite(d)&&d>0;
    public static Result Build(JointCapture i,JointCapture j,Section section,BeamGeometry[] geometry,CaseRow[] cases,double fcPsi,string adoptedScope,bool reviewed)
    {
        if(!reviewed||!V(adoptedScope)||!double.IsFinite(fcPsi)||fcPsi<3000||fcPsi>10000)throw Bad("explicit adopted ACI scope, review and normalweight joint cylinder strength 3000–10000 psi needed.");
        if(i.End!="I"||j.End!="J"||i.Column!=j.Column||i.Column!=section.Column||i.Case!=j.Case||
            i.Roster.SavedHash!=j.Roster.SavedHash||i.Roster.Model!=j.Roster.Model||i.Roster.Units!=j.Roster.Units||i.Roster.Joint==j.Roster.Joint||i.Roster.Story==j.Roster.Story)throw Bad("same exact saved column, distinct ends and single concurrent case.");
        if(!P(section.B)||!P(section.D)||Math.Min(section.B,section.D)<304.8||Math.Min(section.B,section.D)/Math.Max(section.B,section.D)<.4||
            !V(section.Material)||!V(section.Property))throw Bad("actual rectangular column dimensional limits.");
        var axes=section.Axes;
        if(axes.Length!=9||axes.Any(x=>!double.IsFinite(x)))throw Bad("actual local axes unavailable.");
        for(int u=0;u<3;u++)for(int v=u;v<3;v++)if(Math.Abs(axes[u]*axes[v]+axes[u+3]*axes[v+3]+axes[u+6]*axes[v+6]-(u==v?1:0))>1e-6)throw Bad("non-orthonormal local axes.");
        double det=axes[0]*(axes[4]*axes[8]-axes[5]*axes[7])-axes[1]*(axes[3]*axes[8]-axes[5]*axes[6])+axes[2]*(axes[3]*axes[7]-axes[4]*axes[6]);
        if(Math.Abs(det-1)>1e-6||Math.Abs(Math.Abs(axes[6])-1)>1e-6||Math.Abs(Math.Abs(axes[1])+Math.Abs(axes[2])-1)>1e-6||Math.Abs(Math.Abs(axes[4])+Math.Abs(axes[5])-1)>1e-6)throw Bad("only actual vertical global-aligned column axes.");
        string[] sides=["-X","+X","-Y","+Y"];
        var expected=new[]{"I","J"}.SelectMany(e=>sides.Select(s=>(e,s))).ToHashSet();
        if(geometry.Length!=8||!geometry.Select(x=>(x.End,x.Side)).ToHashSet().SetEquals(expected)||geometry.Select(x=>(x.End,x.Side)).Distinct().Count()!=8||
           cases.Length!=8||!cases.Select(x=>(x.End,x.Axis+x.Sense)).ToHashSet().SetEquals(new[]{"I","J"}.SelectMany(e=>new[]{"X+","X-","Y+","Y-"}.Select(s=>(e,s))))||
           cases.Select(x=>(x.End,x.Axis,x.Sense)).Distinct().Count()!=8)throw Bad("eight exact geometry rows and eight endpoint/direction/sense case rows.");
        End Selected(JointCapture c)=>c.Roster.Ends.SingleOrDefault(x=>x.Id==section.Column&&x.NativeEnd==c.End&&x.Kind=="Column")??throw Bad("selected actual column end missing.");
        var ci=Selected(i);var cj=Selected(j);
        if(ci.Joint!=cj.Other||cj.Joint!=ci.Other||ci.Section!=section.Property||cj.Section!=section.Property||ci.Side==cj.Side||
            Math.Abs(axes[6]-Math.Sign(cj.Joint.Z-ci.Joint.Z))>1e-6)throw Bad("actual selected column endpoints/section/local axis conflict.");
        var table=new DataTable("ACI selected event SCWB nominal and probable-mechanism joint shear — NOT FOR CONSTRUCTION");
        foreach(var h in new[]{"End","Joint","Case","Axis","Sense","Negative beam ID","Positive beam ID","Below column ID","Above column ID","Below compression kN","Above compression kN","Nominal beam sum kNm","Nominal column sum kNm","Column / beam","SCWB selected-case inequality","Negative Mpr kNm","Positive Mpr kNm","Negative tensile/compressive resultant kN","Positive tensile/compressive resultant kN","Reviewed opposing column shear kN","Vu kN","Joint depth mm","Effective width mm","Aj mm²","Joint f'c psi","Nominal Vn kN","Phi Vn kN","Joint shear arithmetic","Qualification"})table.Columns.Add(h,typeof(object));
        var basis=new DataTable("ACI adopted scope, geometry and exact source");basis.Columns.Add("Item");basis.Columns.Add("Evidence");
        basis.Rows.Add("Code",Edition+" | "+Clauses);basis.Rows.Add("Scope",adoptedScope);basis.Rows.Add("Section",JsonSerializer.Serialize(section));basis.Rows.Add("Reference","ACI 318-19 Chapter 18 / Chapter 15; https://www.concrete.org/publications/documenterrata");
        foreach(var c in new[]{i,j})
        {
            _=ConnectedJointReview.Build(c.Roster,c.Capacities,c.Target,c.Basis,c.Scope,c.Terminal,true);
            _=ActionTable(c.Roster,c.Case,c.Actions);
            if(Math.Abs(c.Target-1.2)>1e-9||c.Roster.Ends.Length!=6||!c.Roster.Ends.Select(x=>x.Side).ToHashSet().SetEquals(sides.Append("Above").Append("Below")))throw Bad("nominal capture basis with exact 1.2 target and 4 beam + 2 column interior continuous roster required.");
            End S(string side)=>c.Roster.Ends.Single(x=>x.Side==side);
            if(S("Below").Section!=section.Property||S("Above").Section!=section.Property)throw Bad("same actual assigned column section above/below only.");
            ActionRow A(End e)=>c.Actions.Single(x=>x.Member==e.Id&&x.NativeEnd==e.NativeEnd);
            double Along(string axis)=>axis=="X"?Math.Abs(axes[1])*section.D+Math.Abs(axes[2])*section.B:Math.Abs(axes[4])*section.D+Math.Abs(axes[5])*section.B;
            BeamGeometry G(string side)=>geometry.Single(x=>x.End==c.End&&x.Side==side);
            foreach(string side in sides)
            {
                var e=S(side);var g=G(side);string axis=side[1..];double h=Along(axis),w=Along(axis=="X"?"Y":"X");
                if(g.Id!=e.Id||!V(g.Evidence)||!P(g.Width)||!P(g.Depth)||!P(g.ClearExtension)||!P(g.LargestBar)||
                    g.Width>w||g.Width<.75*w||g.Depth>2*h||20*g.LargestBar>h||g.ClearExtension<g.Depth||g.ClearExtension>e.Length-h/2+1e-6||
                    Math.Abs(A(e).P)>1e-6)throw Bad("centered qualifying transverse beam width/extension, through Grade60 bar joint depth, and zero captured beam axial scope required: "+e.Id);
            }
            foreach(var f in cases.Where(x=>x.End==c.End))
            {
                if(f.Axis is not("X" or "Y")||f.Sense is not("+" or "-")||!V(f.NominalCapacityEvidence)||!V(f.ProbableMechanismEvidence)||
                   !new[]{f.BelowCompression,f.AboveCompression,f.NegativeDevelopedTensionArea,f.PositiveDevelopedTensionArea,f.NegativeMpr,f.PositiveMpr,f.ColumnContribution}.All(double.IsFinite)||
                   !P(f.NegativeDevelopedTensionArea)||!P(f.PositiveDevelopedTensionArea)||!P(f.NegativeMpr)||!P(f.PositiveMpr)||f.ColumnContribution<=0)throw Bad("explicit reviewed nominal and probable mechanism evidence, tension areas and opposing nonzero column shear.");
                var nb=S("-"+f.Axis);var pb=S("+"+f.Axis);var bc=S("Below");var ac=S("Above");
                if(Math.Abs(-A(bc).P-f.BelowCompression)>1e-6||Math.Abs(-A(ac).P-f.AboveCompression)>1e-6)throw Bad("axial inputs must equal the exact signed concurrent captured forces.");
                double Cap(End e){var x=c.Capacities.Single(x=>x.Member==e.Id&&x.NativeEnd==e.NativeEnd&&x.Axis==f.Axis);return f.Sense=="+"?x.Positive:x.Negative;}
                double mn1=Cap(nb),mn2=Cap(pb),beam=mn1+mn2,col=Cap(bc)+Cap(ac);
                if(!P(mn1)||!P(mn2)||!P(Cap(bc))||!P(Cap(ac))||f.NegativeMpr<mn1||f.PositiveMpr<mn2)throw Bad("positive reviewed nominal face capacities, separate probable beam capacities not smaller than nominal.");
                double h=Along(f.Axis),w=Along(f.Axis=="X"?"Y":"X"),b=Math.Min(w,Math.Min(G("-"+f.Axis).Width,G("+"+f.Axis).Width)+h),area=h*b;
                double t1=1.25*60000*PsiToMPa*f.NegativeDevelopedTensionArea/1000,t2=1.25*60000*PsiToMPa*f.PositiveDevelopedTensionArea/1000;
                double vu=t1+t2-f.ColumnContribution;
                // Both columns/beams continuous and both qualifying transverse beams independently reviewed: only this single nominal coefficient.
                double vn=20*Math.Sqrt(fcPsi)*PsiToMPa*area/1000,phiVn=.85*vn;
                if(!P(vu)||!P(vn)||!P(phiVn)||!P(col/beam)||!P(t1)||!P(t2))throw Bad("unsupported opposing-face equilibrium or invalid resistance.");
                table.Rows.Add(c.End,c.Roster.Joint,c.Case,f.Axis,f.Sense,nb.Id,pb.Id,bc.Id,ac.Id,f.BelowCompression,f.AboveCompression,beam,col,col/beam,col>=1.2*beam?"Meets selected-case nominal inequality":"Below selected-case nominal inequality",
                    f.NegativeMpr,f.PositiveMpr,t1,t2,f.ColumnContribution,vu,h,b,area,fcPsi,vn,phiVn,vu<=phiVn?"Within bounded joint shear inequality":"Exceeds bounded joint shear inequality",
                    "NOT CHECKED for full design — actual governing axial load envelope, probable force distribution, axial transfer, transverse reinforcement/anchorage and all other design conditions require independent review.");
                basis.Rows.Add(c.End+" "+f.Axis+f.Sense+" reviewed face data",JsonSerializer.Serialize(f));
            }
            basis.Rows.Add(c.End+" exact capture",JsonSerializer.Serialize(c));
            foreach(var g in geometry.Where(x=>x.End==c.End))basis.Rows.Add(c.End+" "+g.Side+" source geometry",JsonSerializer.Serialize(g));
        }
        basis.Rows.Add("Limits","Selected-case nominal capacities (not phi strengths or Mpr) at joint faces, same sense. Tension forces from developed As and Grade 60 probable stress, opposing probable column shear from independently reviewed compatible mechanism, not actual ETABS analysis shear. Centered, continuous, fully confined normalweight interior joint only. No mixed IS/ACI arithmetic, no column shear capacity design, no complete code compliance.");
        return new(table,basis);
    }
}
