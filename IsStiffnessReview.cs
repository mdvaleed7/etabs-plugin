using System.Globalization;
namespace CSiNET8PluginExample1;

/// <summary>IS16700:2023 base reference plus explicitly reviewed project effective DOF values.
/// Table 5 identifies section A/I, not arbitrary ETABS shear/torsion/area shell mapping.</summary>
internal static class IsStiffnessReview
{
    internal const string CustomBasis="IS reviewed exact effective factors";
    internal static bool IsReference(string basis)=>basis is "Tall ULS" or "Tall SLS" or "Frame ULS";
    internal static bool IsCustom(string basis)=>basis==CustomBasis;
    internal static string[] Labels(string category)=>category is "Beam" or "Column"?["A","As2","As3","J","I22","I33"]:category is "Wall" or "Slab"?["F11","F22","F12","M11","M22","M12","V13","V23"]:throw Bad("one exact category required.");
    private static InvalidDataException Bad(string s)=>new("IS stiffness review NOT CHECKED: "+s);
    private static bool V(string s)=>!string.IsNullOrWhiteSpace(s)&&!s.Any(char.IsControl);
    private static bool Valid(double x)=>double.IsFinite(x)&&x>=0;
    private static void Check(string category,double[] before,double[] section)
    {
        int n=Labels(category).Length+2;
        if(before.Length!=n||section.Length!=n||before.Any(x=>!Valid(x))||section.Any(x=>!Valid(x)))throw Bad("complete nonnegative native factor arrays required.");
    }
    internal static double[] BaseReference(string category,string basis,double[] before,bool membrane)
    {
        Check(category,before,before);
        if(!IsReference(basis))throw Bad("not IS base reference.");
        var a=before.ToArray();
        if(basis=="Frame ULS"&&category is not("Beam" or "Column"))return a; // legacy IS1893 frame-only scope
        var p=SetupReviewMath.ModifierPreset(category,basis);
        if(category is "Beam" or "Column"){a[0]=p.Axial;a[4]=a[5]=p.Bending;}
        else if(category=="Slab"&&!membrane){a[0]=a[1]=p.Axial;a[3]=a[4]=p.Bending;}
        // Wall membrane action cannot separately represent gross axial A and flexural I via a uniform f11/f22 reduction.
        // Membrane slabs have no representable bending DOF. Leave both unsupported categories unchanged.
        // Shear, torsion, twist, transverse shear, mass, weight are not prescribed here and remain untouched.
        return a;
    }
    internal sealed record Plan(string Category,string AdoptedEvidence,string LoadScope,string MappingEvidence,double?[] Target);
    internal static Plan Parse(string category,string text,string adopted,string scope,string mapping,bool reviewed)
    {
        if(!reviewed||!V(adopted)||!V(scope)||!V(mapping))throw Bad("explicit adopted code/amendment, load scope, local-axis/section mapping and reviewed project values required.");
        var labels=Labels(category);var tokens=text.Split(',').Select(x=>x.Trim()).ToArray();
        if(tokens.Length!=labels.Length)throw Bad("provide exact ordered "+string.Join("/",labels)+" values or KEEP (exclude mass/weight).");
        var values=tokens.Select(x=>x.Equals("KEEP",StringComparison.OrdinalIgnoreCase)?(double?)null:
            double.TryParse(x,NumberStyles.Float,CultureInfo.InvariantCulture,out double d)&&d>=.001&&d<=10&&double.IsFinite(d)?d:throw Bad("effective factor must be KEEP or finite 0.001–10.")).ToArray();
        if(values.All(x=>!x.HasValue))throw Bad("no reviewed change requested.");
        return new(category,adopted,scope,mapping,values);
    }
    internal static double[] Propose(Plan p,double[] before,double[] section,bool membrane)
    {
        Check(p.Category,before,section);
        var n=Labels(p.Category).Length;
        if(p.Target.Length!=n||p.Target.All(x=>!x.HasValue)||p.Target.Any(x=>x.HasValue&&(!double.IsFinite(x.Value)||x.Value<.001||x.Value>10))||
           !V(p.AdoptedEvidence)||!V(p.LoadScope)||!V(p.MappingEvidence))throw Bad("invalid or incomplete reviewed plan.");
        if(membrane&&(p.Category is "Wall" or "Slab")&&p.Target.Skip(3).Any(x=>x.HasValue))throw Bad("membrane shell bending/transverse DOF is unsupported, use KEEP.");
        var a=before.ToArray();
        for(int k=0;k<n;k++)if(p.Target[k] is double value)
        {
            if(section[k]<=0)throw Bad("zero section factor cannot be used to resolve an effective target.");
            double proposed=value/section[k];
            if(proposed<.001||proposed>10||!double.IsFinite(proposed))throw Bad("proposed object factor exceeds bounded range.");
            if(section[k]<.999999&&proposed<.999999)throw Bad("target would split cracking across section and object; assign on a reviewed single level instead.");
            a[k]=proposed;
        }
        if(SetupReviewMath.HasDoubleReduction(section,a,n==6))throw Bad("existing unmodified DOF contains double reduction; resolve independently before assigning.");
        return a;
    }
}
