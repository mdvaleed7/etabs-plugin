using CSiNET8PluginExample1;

internal static class TallBoundStudyChecks
{
    internal static void Run()
    {
        static void Check(bool valid,string label) { if(!valid)throw new InvalidOperationException("Bound study: "+label); }
        string Hash(char c)=>new(c,64);
        TallBoundVariant V(string v,char id,double factor,double signed)=>new(v,Hash(id),Hash('A'),Hash('B'),Hash('C'),Hash('6'),Hash('7'),true,"synthetic solver record",
            [new("P1","BackstayDiaphragm",factor,factor,factor,factor)],
            [new("L1","QX","shear","X","kN",signed)]);
        var up=V("Upper",'D',.5,-80);var lo=V("Lower",'E',.15,100);
        var x=new TallBoundStudyInput(TallSensitivityKind.PodiumBackstay,"synthetic reviewed edition","synthetic reviewed roster",up,lo);
        var r=TallBoundStudy.Compare(x);
        Check(r.Status=="REVIEW_ONLY"&&r.Envelopes.Single().SignedMin==-80&&r.Envelopes.Single().SignedMax==100&&r.Envelopes.Single().GoverningAbsoluteVariant=="Lower","signed envelope review");
        Check(TallBoundStudy.Compare(x with{Lower=lo with {GeometryHash=Hash('F')}}).Status=="NOT_CHECKED","geometry mismatch");
        Check(TallBoundStudy.Compare(x with{Lower=lo with {NonTargetStateHash=Hash('8')}}).Status=="NOT_CHECKED","non-target stiffness mismatch");
        Check(TallBoundStudy.Compare(x with{Lower=lo with {AnalysisSetupHash=Hash('8')}}).Status=="NOT_CHECKED","analysis setup mismatch");
        Check(TallBoundStudy.Compare(x with{Lower=lo with {CasesFinished=false}}).Status=="NOT_CHECKED","unsolved");
        Check(TallBoundStudy.Compare(x with{Lower=lo with {ModelSha256=up.ModelSha256}}).Status=="NOT_CHECKED","same model");
        Check(TallBoundStudy.Compare(x with{Lower=lo with {Objects=[lo.Objects[0] with{Role="TowerColumn"}]}}).Status=="NOT_CHECKED","block global member scope");
        Check(TallBoundStudy.Compare(x with{Lower=lo with {Objects=[lo.Objects[0] with{ActualEffectiveAxialOrSpringFactor=.09}]}}).Status=="NOT_CHECKED","actual effective factor mismatch");
        Check(TallBoundStudy.Compare(x with{Lower=lo with{Observations=[lo.Observations[0] with{Unit="N"}]}}).Status=="NOT_CHECKED","unit mismatch");
        Check(TallBoundStudy.Compare(x with{Lower=lo with{Observations=[lo.Observations[0],lo.Observations[0]]}}).Status=="NOT_CHECKED","duplicate rows");
        Check(TallBoundStudy.Compare(x with{Kind=TallSensitivityKind.FoundationFlexibility}).Status=="NOT_CHECKED","foundation must have support-target manifest");
        Check(TallBoundStudy.IsGenericBoundBasis("Tall Upper Bound")&&TallBoundStudy.IsGenericBoundBasis("ACI Backstay Lower")&&TallBoundStudy.IsGenericBoundBasis("Eurocode Lower Bound")&&!TallBoundStudy.IsGenericBoundBasis("Tall ULS"),"legacy generic bounds write guard");
        Console.WriteLine("12 bound sensitivity manifest and generic-writer guard fixtures OK (review only).");
    }
}
