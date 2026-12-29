using System.Text.Json;
using static CSiNET8PluginExample1.BeamContinuityReview;
namespace CSiNET8PluginExample1;

/// <summary>Bounded ACI 318-19 (inch-pound equation) full-yield straight tension review.
/// No bar sizing, no reinforcement reduction, no joint/seismic/termination approval.</summary>
internal static class BeamAciDevelopmentReview
{
    internal const string Edition="ACI 318-19 IN-LB (2022 reapproval changes reviewed)";
    internal const string Clauses="25.4.1.4, 25.4.2.1, 25.4.2.4, 25.4.2.5, 25.5.1.3–4, 25.5.2.1";
    internal sealed record Input(int Dia,int BarNumber,double FcPsi,double ICb,double JCb,double? LapCb,string Evidence);
    internal sealed record Lengths(double I,double J,double? Lap,double? NoncontactLimit);
    private static InvalidDataException Bad(string msg)=>new("ACI straight tension scope NOT CHECKED: "+msg);
    private static bool Valid(double x)=>double.IsFinite(x)&&x>0;
    private static bool Evidence(string x)=>!string.IsNullOrWhiteSpace(x)&&!x.Any(char.IsControl);
    // The integer Helper diameter is rounded UP from the actual US nominal #5 or #6
    // and used conservatively both in cb/db and in length. No size reduction, Ktr credit,
    // excess As reduction or favorable casting-position factor.
    internal static Lengths Calculate(Input a,bool lap,bool applicable)
    {
        if(!applicable||!Evidence(a.Evidence))throw Bad("explicit adopted edition, errata, scope and measured geometry review required.");
        if((a.Dia,a.BarNumber) is not ((16,5) or (20,6)))throw Bad("only reviewed US Grade 60 #5/#6 represented as 16/20 mm rounded-up geometry.");
        if(!double.IsFinite(a.FcPsi)||a.FcPsi<2500||a.FcPsi>10000)throw Bad("supported normalweight cylinder strength is 2500–10000 psi.");
        if(!Valid(a.ICb)||!Valid(a.JCb)||a.ICb<a.Dia||a.JCb<a.Dia||lap&&(!a.LapCb.HasValue||!Valid(a.LapCb.Value)||a.LapCb.Value<a.Dia)||!lap&&a.LapCb.HasValue)
            throw Bad("review actual governing center-cover / half center-spacing at each terminal and lap; cb at least rounded bar diameter, lap cb only for a lap option.");
        double Raw(double cb)
        {
            // Eq. 25.4.2.4a in inch-pound stress units; d in mm yields length in mm.
            // Conservative psi_t=1.3, psi_s=1.0 (omit size reduction); psi_e=psi_g=lambda=1; Ktr=0.
            return (3d/40)*60000*1.3*a.Dia/(Math.Sqrt(a.FcPsi)*Math.Min(2.5,cb/a.Dia));
        }
        double i=Math.Max(304.8,Raw(a.ICb)),j=Math.Max(304.8,Raw(a.JCb));
        double? ls=lap?Math.Max(304.8,1.3*Raw(a.LapCb!.Value)):null; // Class B, no reduced development length
        return new(i,j,ls,ls.HasValue?Math.Min(152.4,ls.Value/5):null);
    }
    internal static void CheckAndAppend(Result output,Rule[] rules,Pair[] pairs,Input[] inputs,bool lap,bool applicable)
    {
        if(inputs.Length!=rules.Length||inputs.Select(x=>x.Dia).Distinct().Count()!=inputs.Length||
            !inputs.Select(x=>x.Dia).ToHashSet().SetEquals(rules.Select(x=>x.Diameter)))throw Bad("exact one calculation per actual through diameter.");
        var calculated=inputs.ToDictionary(a=>a.Dia,a=>Calculate(a,lap,applicable));
        foreach(var r in rules)
        {
            var l=calculated[r.Diameter];
            if(r.IEmbed+1e-7<l.I||r.JEmbed+1e-7<l.J||lap&&r.Lap+1e-7<l.Lap!.Value)
                throw Bad($"T{r.Diameter}: calculated I={l.I:F1}, J={l.J:F1}, lap={l.Lap:F1} mm; existing reviewed limits are smaller. Do not silently change the geometry.");
        }
        if(lap)foreach(var p in pairs)
        {
            var a=output.Through.Single(x=>x.Id==p.Left);var b=output.Through.Single(x=>x.Id==p.Right);
            var l=calculated[a.Dia];double spacing=double.Hypot(a.Y-b.Y,a.Z-b.Z);
            if(inputs.Single(x=>x.Dia==a.Dia).LapCb!.Value>spacing/2+1e-7)throw Bad("reviewed lap cb exceeds half the actual pair center spacing: "+p.Left+" / "+p.Right);
            if(spacing>l.NoncontactLimit!.Value+1e-7)throw Bad("noncontact splice transverse separation exceeds bounded limit: "+p.Left+" / "+p.Right);
        }
        output.Basis.Rows.Add("ACI bounded source",Edition+" | "+Clauses+" | https://www.concrete.org/publications/documenterrata");
        output.Basis.Rows.Add("ACI scope","Full-yield tension straight uncoated unbundled normalweight cast-in-place Grade 60 ordinary flexural bars; minimum 12 in, conservative casting and size factors, no confinement credit, Class B noncontact lap only. No general code/fabrication approval.");
        foreach(var a in inputs)
        {
            var l=calculated[a.Dia];var r=rules.Single(x=>x.Diameter==a.Dia);
            output.Basis.Rows.Add("ACI reviewed T"+a.Dia,JsonSerializer.Serialize(new{Input=a,CalculatedMm=l,ReviewedLimits=r,Status="Reviewed selected length limits meet calculated bounded length demand; actual full code design NOT CHECKED"}));
        }
        output.Basis.Rows.Add("ACI unresolved","Adoption/errata, actual bar grade/material certificates, critical sections and development on both sides, actual region cover/spacing, transverse reinforcement, support/joint forces, permissible splice locations and all other code/design requirements remain project engineer review. No IS/Eurocode or ACI 318-25 equivalence.");
    }
}
