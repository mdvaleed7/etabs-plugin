namespace CSiNET8PluginExample1;
/// <summary>Read-only numerical checks for global ETABS modal ratios. A numerical mass result here is not a principal-direction code verdict.</summary>
public sealed record GlobalModalRatio(int Number,double PeriodSec,double UX,double UY,double RZ,double SumUX,double SumUY,double SumRZ);
public sealed record GlobalModalReviewResult(int Count,double TotalUX,double TotalUY,double TotalRZ,double? FirstThreeOverallUX,double? FirstThreeOverallUY,int[] NearRepeatedPairs);
public static class GlobalModalReview
{
    public static GlobalModalReviewResult Calculate(IReadOnlyList<GlobalModalRatio> rows)
    {
        if(rows is null||rows.Count==0||rows.Count>5000)throw new InvalidDataException("Empty or excessive modal roster.");
        double x=0,y=0,z=0,previous=double.PositiveInfinity;List<int> near=[];
        static bool Ratio(double v)=>double.IsFinite(v)&&v>=0&&v<=1.001;
        for(int i=0;i<rows.Count;i++){
            var r=rows[i];if(r is null||r.Number!=i+1||!double.IsFinite(r.PeriodSec)||r.PeriodSec<=0||r.PeriodSec>previous*(1+1e-8)||
                !new[]{r.UX,r.UY,r.RZ,r.SumUX,r.SumUY,r.SumRZ}.All(Ratio))throw new InvalidDataException("Invalid, unordered or incomplete global modal row "+(i+1));
            x+=r.UX;y+=r.UY;z+=r.RZ;
            if(!Ratio(x)||!Ratio(y)||!Ratio(z)||Math.Abs(x-r.SumUX)>1e-7||Math.Abs(y-r.SumUY)>1e-7||Math.Abs(z-r.SumRZ)>1e-7)
                throw new InvalidDataException("Cumulative modal ratios do not reconcile at mode "+r.Number);
            if(i>0&&Math.Abs(previous-r.PeriodSec)/Math.Max(previous,r.PeriodSec)<=1e-8)near.Add(i);
            previous=r.PeriodSec;
        }
        return new(rows.Count,x,y,z,rows.Count>=3?rows.Take(3).Sum(r=>r.UX):null,rows.Count>=3?rows.Take(3).Sum(r=>r.UY):null,near.ToArray());
    }
}
