using System.Data;
using System.Globalization;
using System.Text.Json;
using static CSiNET8PluginExample1.ConnectedJointReview;
namespace CSiNET8PluginExample1;
internal static class ConnectedConfinementReview
{
    internal sealed record JointCapture(Roster Roster,string Column,string End,string Case,Capacity[] Capacities,ActionRow[] Actions,double Target,string Basis,string Scope,string Terminal);
    internal sealed record Section(string Column,string Property,string Material,double B,double D,double[] Axes);
    internal sealed record Settings(string AdoptedAmendmentEvidence,string GeometryAndCaseReview,string SwayEvidence,double ClearHeight,double Cover,double Fck,double FyMain,double FyHoop,
        int BarsB,int BarsD,int MainDia,int HoopDia,bool FullHeight,bool Reviewed);
    internal sealed record Result(ConfinementInput Input,DataTable Demand,DataTable Basis,DataTable Trial);
    private static InvalidDataException Bad(string s)=>new("Connected column review NOT CHECKED: "+s);
    private static bool V(string s)=>!string.IsNullOrWhiteSpace(s)&&!s.Any(char.IsControl);
    private static void VerifyJoint(JointCapture j)
    {
        _=ConnectedJointReview.Build(j.Roster,j.Capacities,j.Target,j.Basis,j.Scope,j.Terminal,true);
        _=ConnectedJointReview.ActionTable(j.Roster,j.Case,j.Actions);
        if(j.End is not("I" or "J")||!V(j.Column)||!V(j.Case))throw Bad("exact selected column end/case required.");
    }
    public static Result Build(JointCapture i,JointCapture j,Section section,Settings s)
    {
        VerifyJoint(i);VerifyJoint(j);
        if(!s.Reviewed||new[]{s.AdoptedAmendmentEvidence,s.GeometryAndCaseReview,s.SwayEvidence,section.Material,section.Property}.Any(x=>!V(x))||
            i.End!="I"||j.End!="J"||i.Column!=j.Column||i.Column!=section.Column||i.Case!=j.Case||i.Roster.Model!=j.Roster.Model||
            i.Roster.SavedHash!=j.Roster.SavedHash||i.Roster.Units!=j.Roster.Units||i.Roster.Joint==j.Roster.Joint||i.Roster.Story==j.Roster.Story||
            !new[]{section.B,section.D,s.ClearHeight,s.Cover,s.Fck,s.FyMain,s.FyHoop}.All(double.IsFinite)||section.B<=0||section.D<=0||
            s.ClearHeight<=0||s.Cover<=0||s.Fck<20||s.FyMain<=0||s.FyHoop<=0||s.BarsB<2||s.BarsD<2||s.MainDia<=0||s.HoopDia<=0)
            throw Bad("same saved column, distinct I/J joints, same selected factored case, reviewed code/geometry/capacity basis and actual uniform rect cage inputs required.");
        End Get(JointCapture c)=>c.Roster.Ends.SingleOrDefault(e=>e.Id==section.Column&&e.NativeEnd==c.End&&e.Kind=="Column")??throw Bad("selected column did not connect at exact end.");
        var ei=Get(i);var ej=Get(j);
        if(ei.Joint!=ej.Other||ej.Joint!=ei.Other||ei.Section!=section.Property||ej.Section!=section.Property||ei.Side is not("Above" or "Below")||ej.Side is not("Above" or "Below")||ei.Side==ej.Side)
            throw Bad("end geometry or actual assigned rectangular section conflicts.");
        double h=Math.Abs(ej.Joint.Z-ei.Joint.Z);
        if(Math.Abs(ei.Length-h)>.001||Math.Abs(ej.Length-h)>.001||h<500||s.ClearHeight>h)throw Bad("only reviewed vertical single-storey column geometry and clear height <= centreline storey height supported.");
        var a=section.Axes;
        if(a.Length!=9||a.Any(x=>!double.IsFinite(x)))throw Bad("missing local axis matrix.");
        for(int u=0;u<3;u++)for(int v=u;v<3;v++)if(Math.Abs(a[u]*a[v]+a[u+3]*a[v+3]+a[u+6]*a[v+6]-(u==v?1:0))>1e-6)throw Bad("invalid local axes.");
        double det=a[0]*(a[4]*a[8]-a[5]*a[7])-a[1]*(a[3]*a[8]-a[5]*a[6])+a[2]*(a[3]*a[7]-a[4]*a[6]);
        if(Math.Abs(det-1)>1e-6||Math.Abs(a[6]-Math.Sign(ej.Joint.Z-ei.Joint.Z))>1e-6)throw Bad("local 1 axis does not match native I/J.");
        // CSI matrix is global rows of local basis. B = T2 along local 3; D = T3 along local 2.
        string Axis(double x,double y)=>Math.Abs(Math.Abs(x)-1)<1e-6&&Math.Abs(y)<1e-6?"X":Math.Abs(Math.Abs(y)-1)<1e-6&&Math.Abs(x)<1e-6?"Y":throw Bad("rotated section principal axes held; no unreviewed mapping.");
        string bAxis=Axis(a[2],a[5]),dAxis=Axis(a[1],a[4]);if(bAxis==dAxis)throw Bad("invalid independent horizontal axes.");
        var basis=new ReviewedDuctileActions.Basis(i.Roster.SavedHash,"IS 13920:2016 + Amendments 1-2",s.AdoptedAmendmentEvidence,s.GeometryAndCaseReview);
        var demand=new DataTable("Connected column beam-hinge demand — one selected case only");
        foreach(string c in new[]{"End","Joint","Lateral axis","Compression kN","Original V2 kN","Original V3 kN","Projected signed shear kN","Negative side member","Positive side member","Positive pair kNm","Negative pair kNm","Beam-hinge sway + kN","Beam-hinge sway - kN","Case-specific demand kN","Review"})demand.Columns.Add(c,typeof(object));
        var provenance=new DataTable("Connected physical joint and manual inputs");provenance.Columns.Add("Item");provenance.Columns.Add("Evidence");
        var sums=new Dictionary<string,double>{{"X",0},{"Y",0}};var shears=new Dictionary<string,double>{{"X",0},{"Y",0}};List<double> compression=[];
        foreach(var c in new[]{i,j})
        {
            var f=c.Actions.Single(x=>x.Member==section.Column&&x.NativeEnd==c.End);compression.Add(-f.P);
            foreach(string axis in new[]{"X","Y"})
            {
                var aa=c.Roster.Ends.Where(e=>e.Side=="-"+axis).ToArray();var bb=c.Roster.Ends.Where(e=>e.Side=="+"+axis).ToArray();
                if(aa.Length!=1||bb.Length!=1)throw Bad("exactly one opposing beam per side in both directions at each joint required; terminal/no-beam/multiple-beam directions held.");
                var ca=c.Capacities.Single(z=>z.Member==aa[0].Id&&z.Axis==axis);var cb=c.Capacities.Single(z=>z.Member==bb[0].Id&&z.Axis==axis);
                // Explicit reviewed mapping: positive common rotation = A sagging/B hogging; negative opposite. No raw sign inference.
                double projected=axis=="X"?a[1]*f.V2+a[2]*f.V3:a[4]*f.V2+a[5]*f.V3;
                var q=new ReviewedDuctileActions.ColumnDirection(basis,section.Column,axis,h/1000,ca.Positive,ca.Negative,cb.Negative,cb.Positive,[c.Case],
                    [new(c.Case,c.Roster.SavedHash,"Concurrent ULS",projected,s.GeometryAndCaseReview)],true,s.SwayEvidence+" | "+ca.Evidence+" | "+cb.Evidence);
                var d=ReviewedDuctileActions.ColumnShearDemand(q);
                if(d.GoverningKN==null||!double.IsFinite(d.GoverningKN.Value))throw Bad(d.Reason);
                double plus=ca.Positive+cb.Positive,minus=ca.Negative+cb.Negative;
                sums[axis]=Math.Max(sums[axis],Math.Max(plus,minus));shears[axis]=Math.Max(shears[axis],Math.Abs(projected));
                demand.Rows.Add(c.End,c.Roster.Joint,axis,-f.P,f.V2,f.V3,projected,ca.Member,cb.Member,plus,minus,d.RightSwayKN,d.LeftSwayKN,d.GoverningKN,
                    "Beam-hinge demand component and selected-case end magnitude only; complete case, column-hinge and joint shear NOT CHECKED.");
            }
            provenance.Rows.Add("Joint "+c.End+" basis",c.Basis+" | "+c.Scope+" | "+c.Terminal);
            provenance.Rows.Add("Joint "+c.End+" exact snapshot",JsonSerializer.Serialize(c));
        }
        if(compression.Max()<0)throw Bad("both selected end actions show tension; compression-based legacy trial held.");
        var input=new ConfinementInput{MemberMark=section.Column,Kind=ConfinementMemberKind.RectangularColumn,WidthBMm=section.B,DepthDMm=section.D,StoreyHeightMm=h,ClearHeightMm=s.ClearHeight,
            CoverToHoopMm=s.Cover,FckMPa=s.Fck,FyMainMPa=s.FyMain,FyHoopMPa=s.FyHoop,BarsAlongB=s.BarsB,BarsAlongD=s.BarsD,MainBarDiaMm=s.MainDia,MinMainBarDiaMm=s.MainDia,
            FixedHoopDiaMm=s.HoopDia,FullHeightConfinement=s.FullHeight,PuMaxKN=compression.Max(),PuMinKN=compression.Min(),VuAnalysisX_KN=shears[bAxis],VuAnalysisY_KN=shears[dAxis],
            SumBeamMomentCapX_KNm=sums[bAxis],SumBeamMomentCapY_KNm=sums[dAxis]};
        var legacy=ConfinementWallEngine.Design(input);
        var trial=ConfinementWallEngine.ToDataTable(legacy);
        foreach(DataRow row in trial.Rows)row["Status"]="NOT_CHECKED — preliminary trial only";
        provenance.Rows.Add("Member section/mapping",JsonSerializer.Serialize(section)+" | B/local3="+bAxis+"; D/local2="+dAxis);
        provenance.Rows.Add("Manual reviewed input",JsonSerializer.Serialize(s));provenance.Rows.Add("Transferred trial input",JsonSerializer.Serialize(input));
        provenance.Rows.Add("Reference","IITGN-WB Examples on IS 13920:2016 (EQ06, examples 6b.6.3–6b.6.4): beam-hinge column shear component 1.4 times opposite beam moment pair/storey height. BIS lists 2017 and 2020 amendments. User must verify adopted edition and applicability.");
        provenance.Rows.Add("Limits","Input transfer uses maximum same-sense opposing pair at either end, not sum of two joints and no repeated factor. Only one selected concurrent linear-static case at two centreline ends; not full envelope, no actual connection/slab or column plastic hinge qualification. Legacy trial outputs not code checks. No SCWB or joint shear capacity approval.");
        return new(input,demand,provenance,trial);
    }
}
