using System.Data;
using static CSiNET8PluginExample1.ConnectedConfinementReview;
using static CSiNET8PluginExample1.ConnectedJointReview;
namespace CSiNET8PluginExample1;
/// <summary>Case-specific independently reviewed resistance worksheet; no implicit code edition factors.</summary>
internal static class ConnectedCodeChecks
{
    internal sealed record Face(string End,string Axis,string Sense,string NegativeBeam,string PositiveBeam,string BelowColumn,string AboveColumn,
        double BelowCompressionKN,double AboveCompressionKN,double NegativeBeamForceKN,double PositiveBeamForceKN,double ColumnReactionKN,
        double EffectiveBreadthMm,double EffectiveDepthMm,double StressFactor,double ScwbFactor,double ColumnShearResistanceKN,
        string ClauseEvidence,string FaceAndAxialBasis,string JointGeometryBasis,string ColumnShearBasis);
    private static InvalidDataException Bad(string message)=>new("Connected capacity worksheet NOT CHECKED: "+message);
    public static DataTable Build(JointCapture i,JointCapture j,Section section,Settings settings,Face[] faces,bool reviewed)
    {
        var actual=ConnectedConfinementReview.Build(i,j,section,settings);
        if(!reviewed||faces.Length!=8||faces.Select(f=>(f.End,f.Axis,f.Sense)).Distinct().Count()!=8||
            !faces.Select(f=>(f.End,f.Axis,f.Sense)).ToHashSet().SetEquals(new[]{"I","J"}.SelectMany(e=>new[]{"X","Y"}.SelectMany(a=>new[]{"+","-"}.Select(s=>(e,a,s))))))
            throw Bad("all eight endpoint/direction/rotation rows and explicit independent review required.");
        var table=new DataTable("Selected-case SCWB, column and joint shear arithmetic — NOT CHECKED for complete code");
        foreach(var h in new[]{"End","Joint","Case","Axis","Sense","Negative beam","Positive beam","Below column","Above column",
            "Below compression kN","Above compression kN","Beam moment sum kNm","Column moment sum kNm","Column / beam ratio","Reviewed SCWB factor","SCWB arithmetic",
            "Column demand kN","Reviewed column resistance kN","Column arithmetic","Negative beam joint force kN","Positive beam joint force kN","Column contribution kN","Joint demand kN",
            "Effective breadth mm","Effective depth mm","Reviewed stress factor","Joint resistance kN","Joint arithmetic","Adopted clause evidence","Face/axial basis","Joint geometry basis","Column shear basis","Qualification"})
            table.Columns.Add(h,typeof(object));
        foreach(var f in faces)
        {
            var c=f.End=="I"?i:j;
            string[] evidence=[f.ClauseEvidence,f.FaceAndAxialBasis,f.JointGeometryBasis,f.ColumnShearBasis];
            if(evidence.Any(x=>string.IsNullOrWhiteSpace(x)||x.Any(char.IsControl)))throw Bad("explicit adopted edition/clauses, compatible axial/face resistance, effective joint geometry/confinement and shear resistance evidence required.");
            double[] values=[f.BelowCompressionKN,f.AboveCompressionKN,f.NegativeBeamForceKN,f.PositiveBeamForceKN,f.ColumnReactionKN,f.EffectiveBreadthMm,f.EffectiveDepthMm,f.StressFactor,f.ScwbFactor,f.ColumnShearResistanceKN];
            if(values.Any(x=>!double.IsFinite(x))||f.EffectiveBreadthMm<=0||f.EffectiveDepthMm<=0||f.StressFactor<=0||f.ScwbFactor<=0||f.ColumnShearResistanceKN<=0)
                throw Bad("finite signed forces and positive reviewed geometry/factors/resistance required.");
            End Side(string side,string id)
            {
                var a=c.Roster.Ends.Where(e=>e.Side==side).ToArray();
                return a.Length==1&&a[0].Id==id?a[0]:throw Bad("worksheet requires exact interior opposing beams and both actual adjacent columns; terminal or incomplete geometry held.");
            }
            var nb=Side("-"+f.Axis,f.NegativeBeam);var pb=Side("+"+f.Axis,f.PositiveBeam);var bc=Side("Below",f.BelowColumn);var ac=Side("Above",f.AboveColumn);
            double Axial(End e)=>-c.Actions.Single(x=>x.Member==e.Id&&x.NativeEnd==e.NativeEnd).P;
            if(Math.Abs(Axial(bc)-f.BelowCompressionKN)>1e-6||Math.Abs(Axial(ac)-f.AboveCompressionKN)>1e-6)
                throw Bad("reviewed axial inputs must match exact concurrent signed native actions.");
            double Cap(End e){var a=c.Capacities.Single(x=>x.Member==e.Id&&x.NativeEnd==e.NativeEnd&&x.Axis==f.Axis);return f.Sense=="+"?a.Positive:a.Negative;}
            double b=Cap(nb)+Cap(pb),col=Cap(bc)+Cap(ac);
            if(!(b>0)||!double.IsFinite(col/b)||!double.IsFinite(b*f.ScwbFactor)||f.ScwbFactor!=c.Target)throw Bad("positive beam denominator and same captured reviewed SCWB reference required.");
            // For this strictly axis-aligned column, effective joint dimensions may not exceed selected actual section.
            var a=section.Axes;
            double along=f.Axis=="X"?Math.Abs(a[1])*section.D+Math.Abs(a[2])*section.B:Math.Abs(a[4])*section.D+Math.Abs(a[5])*section.B;
            double perp=f.Axis=="X"?Math.Abs(a[4])*section.D+Math.Abs(a[5])*section.B:Math.Abs(a[1])*section.D+Math.Abs(a[2])*section.B;
            if(f.EffectiveDepthMm>along+1e-6||f.EffectiveBreadthMm>perp+1e-6)
                throw Bad("reviewed effective dimensions exceed selected actual column section; adjacent column/face dimensions still require independent review.");
            // Review inputs are signed physical horizontal forces at joint faces, not raw frame moment or V2/V3 signs.
            if(f.NegativeBeamForceKN==0||f.PositiveBeamForceKN==0||Math.Sign(f.NegativeBeamForceKN)!=Math.Sign(f.PositiveBeamForceKN)||
                Math.Sign(f.NegativeBeamForceKN)!=(f.Sense=="+"?1:-1)||f.ColumnReactionKN!=0&&Math.Sign(f.ColumnReactionKN)==Math.Sign(f.NegativeBeamForceKN))
                throw Bad("explicit force projection must follow common sway direction, opposing column contribution; zero beam-face force not supported.");
            double residual=f.NegativeBeamForceKN+f.PositiveBeamForceKN+f.ColumnReactionKN;
            if(!double.IsFinite(residual)||Math.Sign(residual)!=Math.Sign(f.NegativeBeamForceKN))throw Bad("column contribution reverses or cancels the reviewed joint force; bounded equilibrium scope inapplicable.");
            double joint=Math.Abs(residual);
            double jointRes=f.StressFactor*Math.Sqrt(settings.Fck)*f.EffectiveBreadthMm*f.EffectiveDepthMm/1000;
            double column=Convert.ToDouble(actual.Demand.AsEnumerable().Single(r=>r["End"].Equals(f.End)&&r["Lateral axis"].Equals(f.Axis))["Case-specific demand kN"]);
            if(new[]{joint,jointRes,column}.Any(x=>!double.IsFinite(x))||jointRes<=0||joint==0)throw Bad("invalid resistance or unqualified zero joint demand.");
            string Compare(double demand,double resist)=>demand<=resist?"Within reviewed arithmetic":"Exceeds reviewed arithmetic";
            table.Rows.Add(f.End,c.Roster.Joint,c.Case,f.Axis,f.Sense,nb.Id,pb.Id,bc.Id,ac.Id,f.BelowCompressionKN,f.AboveCompressionKN,b,col,col/b,f.ScwbFactor,Compare(b*f.ScwbFactor,col),
                column,f.ColumnShearResistanceKN,Compare(column,f.ColumnShearResistanceKN),f.NegativeBeamForceKN,f.PositiveBeamForceKN,f.ColumnReactionKN,joint,
                f.EffectiveBreadthMm,f.EffectiveDepthMm,f.StressFactor,jointRes,Compare(joint,jointRes),f.ClauseEvidence,f.FaceAndAxialBasis,f.JointGeometryBasis,f.ColumnShearBasis,
                "NOT CHECKED — selected static case only; reviewed supplied capacities/forces/factors; no PM curve, full load envelope, confinement classification, anchorage or code certification.");
        }
        return table;
    }
}
