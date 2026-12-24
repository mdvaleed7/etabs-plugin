namespace CSiNET8PluginExample1;

public enum Issued2025ModeClass { Unknown, Principal1Translation, Principal2Translation, CoupledReviewedTranslation, OtherReviewed, TorsionalReviewed }
public enum Issued2025DriftMethod { Unknown, EquivalentStatic, ResponseSpectrum, ResponseHistory }
public sealed record Issued2025ModalMode(int Number,double PeriodSec,double Principal1MassFraction,double Principal2MassFraction,Issued2025ModeClass ModeClass);
public sealed record Issued2025StoryDrift(string Story,double DriftRatio1,double DriftRatio2);
public sealed record Issued2025Evidence(string Model, string Zone,string AdoptedBasisEvidence,string PrincipalAxisEvidence,string ModeClassificationEvidence,
    string ModalRosterEvidence,Issued2025ModalMode[] Modes,string MissingMassCorrectionEvidence,
    Issued2025DriftMethod DriftMethod,string ReviewedCombinationAndStiffnessEvidence,string ReviewedDisplacementBasisEvidence,
    string[] ExpectedStoryNames,Issued2025StoryDrift[] StoryDrifts);
public sealed record Issued2025ReviewItem(string Check,string Clause,double? Observed,double? Reference,string Status,string Note);
/// <summary>Limited issued-2025 clause arithmetic review, not an overall code/design verdict or a native ETABS extractor.</summary>
public static class Issued2025Review
{
    public static IReadOnlyList<Issued2025ReviewItem> Review(Issued2025Evidence? e)
    {
        var list=new List<Issued2025ReviewItem>();
        void Row(string check,string clause,double? v,double? lim,string status,string note)=>list.Add(new(check,clause,v,lim,status,note));
        bool Text(string? v)=>!string.IsNullOrWhiteSpace(v);
        static bool Ratio(double x)=>double.IsFinite(x)&&x>=0&&x<=1;
        bool basis=e is not null&&Text(e.Model)&&e.Zone is "II" or "III" or "IV" or "V" or "VI"&&Text(e.AdoptedBasisEvidence);
        Row("Adopted edition and amendments","IS 1893 Parts 1 & 5:2025; IS 16700 where applicable",null,null,"NOT_CHECKED",
            basis?"Inputs reference an adopted edition; jurisdiction, project adoption, amendments and precedence require engineer review.":"Missing model/zone/edition basis. No current-code verdict.");
        const string modesClause="IS 1893 (Part 5):2025 7.1.3.5(d)";
        const string separationClause="IS 1893 (Part 5):2025 7.1.3.5(c),(d)";
        const string totalClause="IS 1893 (Part 1):2025 8.3.3.2(d),(e)(3)";
        const string driftClause="IS 1893 (Part 5):2025 7.2.2/Table 4; 7.2.2.3";
        var a=e?.Modes?.OrderBy(x=>x.Number).ToArray()??[];
        bool massRoster=basis&&Text(e!.PrincipalAxisEvidence)&&Text(e.ModalRosterEvidence)&&a.Length>0&&a.Length<=5000&&
            a.Select((x,i)=>x.Number==i+1).All(x=>x)&&a.All(x=>double.IsFinite(x.PeriodSec)&&x.PeriodSec>0&&
            Ratio(x.Principal1MassFraction)&&Ratio(x.Principal2MassFraction))&&
            a.Zip(a.Skip(1),(x,y)=>y.PeriodSec<=x.PeriodSec*(1+1e-8)).All(x=>x);
        double total1=a.Sum(x=>x.Principal1MassFraction),total2=a.Sum(x=>x.Principal2MassFraction);
        massRoster&=double.IsFinite(total1)&&total1>=0&&total1<=1.001&&double.IsFinite(total2)&&total2>=0&&total2<=1.001;
        bool classified=massRoster&&Text(e!.ModeClassificationEvidence)&&a.All(x=>Enum.IsDefined(x.ModeClass)&&x.ModeClass!=Issued2025ModeClass.Unknown);
        const string torsionClause="IS 1893 (Part 5):2025 7.1.3.5(d)(b)(2)";
        bool torsionApplicable=basis&&e!.Zone is "IV" or "V" or "VI";
        if(!classified){
            foreach(var z in new[]{("First three lateral translational modes - principal 1",modesClause),("First three lateral translational modes - principal 2",modesClause),
                ("Principal translational period separation",separationClause)})
                Row(z.Item1,z.Item2,null,null,"NOT_CHECKED","Need complete ordered modal roster, principal directions and independently reviewed translation/coupling classification. Do not infer from largest global mass ratio.");
            Row("Principal translation versus first torsional period",torsionClause,null,null,basis&&!torsionApplicable?"NOT_APPLICABLE":"NOT_CHECKED",
                basis&&!torsionApplicable?"This specific requirement is stated for Zones IV, V and VI; general separation review is separate.":"Need independently classified fundamental lateral translation in each direction and first torsional mode.");
        }else{
            Issued2025ModalMode[] first1=a.Where(x=>x.ModeClass is Issued2025ModeClass.Principal1Translation or Issued2025ModeClass.CoupledReviewedTranslation).Take(3).ToArray();
            Issued2025ModalMode[] first2=a.Where(x=>x.ModeClass is Issued2025ModeClass.Principal2Translation or Issued2025ModeClass.CoupledReviewedTranslation).Take(3).ToArray();
            void First(string label,Issued2025ModalMode[] rows,Func<Issued2025ModalMode,double> get){
                if(rows.Length!=3){Row(label,modesClause,null,.65,"NOT_CHECKED","Fewer than three independently classified lateral translational modes in this principal direction.");return;}
                double v=rows.Sum(get);
                Row(label,modesClause,v,.65,v>=.65-1e-10?"REVIEW_WITHIN_REFERENCE":"REVIEW_BELOW_REFERENCE",
                    "Reviewed direction-specific mode IDs: "+string.Join(",",rows.Select(x=>x.Number))+". Not first three overall or unreviewed axis-dominant modes.");
            }
            First("First three lateral translational modes - principal 1",first1,x=>x.Principal1MassFraction);
            First("First three lateral translational modes - principal 2",first2,x=>x.Principal2MassFraction);
            if(first1.Length==0||first2.Length==0)Row("Principal translational period separation",separationClause,null,.10,"NOT_CHECKED","Fundamental translation in each principal direction is needed.");
            else{
                double t1=first1[0].PeriodSec,t2=first2[0].PeriodSec,sep=Math.Abs(t1-t2)/Math.Max(t1,t2);
                Row("Principal translational period separation",separationClause,sep,.10,
                    Math.Abs(sep-.10)<=1e-9?"REVIEW_BOUNDARY":sep>.10?"REVIEW_WITHIN_REFERENCE":"REVIEW_BELOW_REFERENCE",
                    "General closely-spaced mode restriction in (c); (d) further addresses IV/V/VI. Resolve exact boundary/edition applicability with reviewer.");
            }
            var torsion=a.FirstOrDefault(x=>x.ModeClass==Issued2025ModeClass.TorsionalReviewed);
            if(!torsionApplicable)Row("Principal translation versus first torsional period",torsionClause,null,null,"NOT_APPLICABLE","This specific requirement is stated for Zones IV, V and VI.");
            else if(first1.Length==0||first2.Length==0||torsion is null)Row("Principal translation versus first torsional period",torsionClause,null,null,"NOT_CHECKED","Need reviewed first torsional mode and both fundamental translational modes; do not infer from largest global RZ.");
            else{
                double t1=first1[0].PeriodSec,t2=first2[0].PeriodSec,tt=torsion.PeriodSec;
                Row("Principal translation versus first torsional period",torsionClause,Math.Min(t1,t2),tt,
                    Math.Min(t1,t2)>tt*(1+1e-9)?"REVIEW_WITHIN_REFERENCE":"REVIEW_BELOW_OR_EQUAL_REFERENCE",
                    $"Both independently classified fundamental translational periods ({t1:G6}, {t2:G6} s) must exceed first torsional mode {torsion.Number} ({tt:G6} s). Equality is not a pass.");
            }
        }
        void Total(string label,double v){
            if(!massRoster){Row(label,totalClause,null,.90,"NOT_CHECKED","Require complete consecutive ordered ratio roster in independently reviewed principal axes; global ratios alone do not prove principal mass.");return;}
            Row(label,totalClause,v,.90,v>=.90-1e-10?"REVIEW_WITHIN_REFERENCE":Text(e!.MissingMassCorrectionEvidence)?"REVIEW_CORRECTION_NOT_VERIFIED":"REVIEW_MISSING_MASS_REQUIRED",
                v>=.90-1e-10?"Numerical cumulative mass threshold only, independent of mode-shape classification.":"Actual missing-mass response calculation, combination and evidence must be checked; a text reference cannot qualify the correction.");
        }
        Total("Cumulative mass - principal 1",total1);Total("Cumulative mass - principal 2",total2);
        var wanted=e?.ExpectedStoryNames??[];var drifts=e?.StoryDrifts??[];
        bool valid=basis&&e!.DriftMethod!=Issued2025DriftMethod.Unknown&&Enum.IsDefined(e.DriftMethod)&&Text(e.ReviewedCombinationAndStiffnessEvidence)&&
            Text(e.ReviewedDisplacementBasisEvidence)&&wanted.Length>0&&wanted.All(Text)&&wanted.Distinct(StringComparer.Ordinal).Count()==wanted.Length&&
            drifts.Length==wanted.Length&&drifts.Select(x=>x.Story).Distinct(StringComparer.Ordinal).Count()==drifts.Length&&
            new HashSet<string>(wanted,StringComparer.Ordinal).SetEquals(drifts.Select(x=>x.Story))&&
            drifts.All(x=>double.IsFinite(x.DriftRatio1)&&double.IsFinite(x.DriftRatio2)&&x.DriftRatio1>=0&&x.DriftRatio2>=0);
        if(!valid)Row("Storey drift",driftClause,null,.004,"NOT_CHECKED","Require whole reviewed story roster, principal directional ratios, method, stiffness/combination basis and actual displacement evidence.");
        else foreach(var d in drifts){
            double max=Math.Max(d.DriftRatio1,d.DriftRatio2);
            Row("Storey drift "+d.Story,driftClause,max,.004,max<=.004+1e-10?"REVIEW_WITHIN_REFERENCE":"REVIEW_EXCEEDS_REFERENCE",
                "Both principal axes; Part 5 distinguishes displacement response from force-resultant amplification for spectrum/history under 7.2.2.3. This tool does not scale displacement.");
        }
        return list;
    }
}
