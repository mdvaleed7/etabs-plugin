using System.Data;
using System.Text.Json;
using static CSiNET8PluginExample1.ConnectedJointReview;
using static CSiNET8PluginExample1.ConnectedConfinementReview;
namespace CSiNET8PluginExample1;

/// <summary>IS-first reviewed design P-M all-combination SCWB ledger.
/// No inference of Indian-code sectional curves or adopted amendment coefficient.</summary>
internal static class ConnectedIsPmEnvelope
{
    internal sealed record RequiredCase(string Axis,string Sense,string Case,string Evidence);
    internal sealed record CaseRow(string End,string Axis,string Sense,string Case,string Below,string Above,
        double BelowPu,double AbovePu,double BelowMr,double AboveMr,string ModelHash,string AxialEvidence,string PmEvidence);
    internal sealed record Result(DataTable Cases,DataTable Governing,DataTable Basis);
    private static InvalidDataException Bad(string s)=>new("IS reviewed P-M combination ledger NOT CHECKED: "+s);
    private static bool V(string s)=>!string.IsNullOrWhiteSpace(s)&&!s.Any(char.IsControl);
    private static bool P(double x)=>double.IsFinite(x)&&x>0;
    public static Result Build(JointCapture i,JointCapture j,RequiredCase[] required,CaseRow[] rows,double reviewedTarget,string adoptedEvidence,bool reviewed)
    {
        if(!reviewed||!P(reviewedTarget)||!V(adoptedEvidence)||i.Target!=reviewedTarget||j.Target!=reviewedTarget||
            i.End!="I"||j.End!="J"||i.Column!=j.Column||i.Case!=j.Case||i.Roster.Model!=j.Roster.Model||i.Roster.SavedHash!=j.Roster.SavedHash||
            i.Roster.Units!=j.Roster.Units||i.Roster.Joint==j.Roster.Joint||i.Roster.Story==j.Roster.Story)throw Bad("exact same saved column, both distinct end captures, and explicitly reviewed adopted IS basis/target required.");
        var captures=new[]{i,j};
        foreach(var c in captures)
        {
            _=ConnectedJointReview.Build(c.Roster,c.Capacities,c.Target,c.Basis,c.Scope,c.Terminal,true);
            _=ActionTable(c.Roster,c.Case,c.Actions);
            if(c.Roster.Ends.Length!=6||!c.Roster.Ends.Select(x=>x.Side).ToHashSet().SetEquals(new[]{"Above","Below","-X","+X","-Y","+Y"})||
                !c.Roster.Ends.Any(x=>x.Id==c.Column&&x.NativeEnd==c.End&&x.Kind=="Column"))throw Bad("actual two-column/four-beam interior joint roster required.");
        }
        End Selected(JointCapture c)=>c.Roster.Ends.Single(x=>x.Id==c.Column&&x.NativeEnd==c.End);
        if(Selected(i).Joint!=Selected(j).Other||Selected(j).Joint!=Selected(i).Other||Selected(i).Side==Selected(j).Side)throw Bad("selected physical column end connectivity conflicts.");
        if(required.Length is <4 or >800||required.Any(r=>r.Axis is not("X" or "Y")||r.Sense is not("+" or "-")||!V(r.Case)||!V(r.Evidence))||
            required.Select(r=>(r.Axis,r.Sense,r.Case)).Distinct().Count()!=required.Length||
            !required.Select(r=>(r.Axis,r.Sense)).ToHashSet().SetEquals(new[]{("X","+"),("X","-"),("Y","+"),("Y","-")})||
            !required.Any(r=>r.Case==i.Case))throw Bad("explicit reviewed complete axis/sense load-combination roster (including captured selected case), unique exact IDs.");
        var expected=required.SelectMany(r=>new[]{("I",r.Axis,r.Sense,r.Case),("J",r.Axis,r.Sense,r.Case)}).ToHashSet();
        if(rows.Length!=expected.Count||rows.Select(r=>(r.End,r.Axis,r.Sense,r.Case)).Distinct().Count()!=rows.Length||
            !rows.Select(r=>(r.End,r.Axis,r.Sense,r.Case)).ToHashSet().SetEquals(expected))throw Bad("one complete reviewed row per declared load combination, end, axis and common rotation.");
        var table=new DataTable("IS reviewed design P-M comparison per declared combination");
        foreach(var h in new[]{"End","Joint","Axis","Sense","Case","Below column","Above column","Below Pu signed kN (compression +)","Above Pu signed kN (compression +)","Below design MR kNm","Above design MR kNm","Negative beam","Positive beam","Negative beam design MR kNm","Positive beam design MR kNm","Sum column kNm","Sum beam kNm","Column / beam ratio","Reviewed adopted target","Arithmetic","Axial source","P-M source","Qualification"})table.Columns.Add(h,typeof(object));
        var governing=new DataTable("IS governing reviewed concurrent combination by joint and rotation");
        foreach(var h in new[]{"End","Joint","Axis","Sense","Governing case (ties retained)","Below Pu signed kN","Above Pu signed kN","Below MR kNm","Above MR kNm","Minimum concurrent ratio","Reviewed target","Arithmetic","Qualification"})governing.Columns.Add(h,typeof(object));
        var basis=new DataTable("IS reviewed adoption, complete case roster and exact original sources");basis.Columns.Add("Item");basis.Columns.Add("Evidence");
        basis.Rows.Add("Reference","IS 13920:2016 Cl. 7.2.1 and 2017 Amendment 1 (all-combination design P-M basis), IITGN-WB examples EQ06 table 4.2/5.2; confirm separately adopted amendments including 2020 and IS456.");
        basis.Rows.Add("Adopted basis",adoptedEvidence+" | independently supplied ratio target "+reviewedTarget.ToString("G17",System.Globalization.CultureInfo.InvariantCulture));
        basis.Rows.Add("Case roster",JsonSerializer.Serialize(required));
        foreach(var c in captures)
        {
            basis.Rows.Add(c.End+" exact original capture",JsonSerializer.Serialize(c));
            End Side(string s)=>c.Roster.Ends.Single(e=>e.Side==s);
            var below=Side("Below");var above=Side("Above");
            double Pu(End e)=>-c.Actions.Single(a=>a.Member==e.Id&&a.NativeEnd==e.NativeEnd).P;
            foreach(var r in rows.Where(r=>r.End==c.End))
            {
                if(r.ModelHash!=c.Roster.SavedHash||r.Below!=below.Id||r.Above!=above.Id||!V(r.AxialEvidence)||!V(r.PmEvidence)||
                    !double.IsFinite(r.BelowPu)||!double.IsFinite(r.AbovePu)||!P(r.BelowMr)||!P(r.AboveMr))throw Bad("exact member identities/saved source, finite signed axial actions, independently reviewed positive design moments and P-M provenance required.");
                double Cap(End e){var a=c.Capacities.Single(x=>x.Member==e.Id&&x.NativeEnd==e.NativeEnd&&x.Axis==r.Axis);return r.Sense=="+"?a.Positive:a.Negative;}
                if(r.Case==c.Case&&(Math.Abs(r.BelowPu-Pu(below))>1e-6||Math.Abs(r.AbovePu-Pu(above))>1e-6||
                    Cap(below)>0&&Math.Abs(r.BelowMr-Cap(below))>Math.Max(1e-6,Cap(below)*1e-7)||
                    Cap(above)>0&&Math.Abs(r.AboveMr-Cap(above))>Math.Max(1e-6,Cap(above)*1e-7)))
                    throw Bad("selected case ledger conflicts with native signed axial action or captured nonplaceholder design capacity.");
                var nb=Side("-"+r.Axis);var pb=Side("+"+r.Axis);double n=Cap(nb),p=Cap(pb),sumB=n+p,sumC=r.BelowMr+r.AboveMr,ratio=sumC/sumB;
                if(!P(n)||!P(p)||!P(sumC)||!P(ratio)||!P(reviewedTarget*sumB))throw Bad("positive finite independently reviewed opposing design moments/ratio required.");
                table.Rows.Add(r.End,c.Roster.Joint,r.Axis,r.Sense,r.Case,below.Id,above.Id,r.BelowPu,r.AbovePu,r.BelowMr,r.AboveMr,nb.Id,pb.Id,n,p,sumC,sumB,ratio,reviewedTarget,
                    ratio>=reviewedTarget?"Within reviewed inequality":"Below reviewed inequality",r.AxialEvidence,r.PmEvidence,
                    "NOT CHECKED for complete code — selected capture verified; other actions/capacities and case completeness independently supplied.");
                basis.Rows.Add(r.End+" "+r.Axis+r.Sense+" "+r.Case+" exact reviewed source",JsonSerializer.Serialize(r));
            }
        }
        foreach(var group in table.AsEnumerable().GroupBy(r=>(End:(string)r["End"],Axis:(string)r["Axis"],Sense:(string)r["Sense"])))
        {
            double min=group.Min(r=>(double)r["Column / beam ratio"]);
            foreach(var r in group.Where(r=>Math.Abs((double)r["Column / beam ratio"]-min)<=Math.Max(1e-12,min*1e-12)))
                governing.Rows.Add(r["End"],r["Joint"],r["Axis"],r["Sense"],r["Case"],r["Below Pu signed kN (compression +)"],r["Above Pu signed kN (compression +)"],r["Below design MR kNm"],r["Above design MR kNm"],r["Column / beam ratio"],reviewedTarget,r["Arithmetic"],
                "NOT CHECKED for full compliance; minimum same-case concurrent ratio, no cross-case extrema splicing.");
        }
        basis.Rows.Add("Limits","IS-primary comparison of independently calculated design moment resistances at actual member faces for each declared load combination. No computed P-M diagram, no interpolation/extrapolation or assumed default code multiplier. Only selected native case checked against captured actions; others use exact reviewed source IDs and supplied evidence. Full load-combination completeness and adopted clause/edition, reinforcement, shear, joints, detailing and design remain engineer review.");
        return new(table,governing,basis);
    }
}
