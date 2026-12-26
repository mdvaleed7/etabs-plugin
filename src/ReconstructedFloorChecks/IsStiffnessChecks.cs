using CSiNET8PluginExample1;
internal static class IsStiffnessChecks
{
    internal static void Run()
    {
        int n=0;void Need(bool b,string why){if(!b)throw new Exception(why);n++;}
        void Reject(Action a){try{a();throw new Exception("Expected held IS stiffness scope");}catch(InvalidDataException){n++;}}
        double[] frame=[.95,.66,.78,.44,.9,.8,.81,.82],shell=[.9,.8,.7,.6,.5,.4,.3,.2,.91,.92];
        var u=IsStiffnessReview.BaseReference("Beam","Tall ULS",frame,false);
        Need(u.SequenceEqual(new[]{1,.66,.78,.44,.35,.35,.81,.82}),"IS16700 Table5 beam base A/I only; shear/torsion/mass/weight retained.");
        var s=IsStiffnessReview.BaseReference("Column","Tall SLS",frame,false);
        Need(s.SequenceEqual(new[]{1,.66,.78,.44,.9,.9,.81,.82}),"IS base column SLS not ULS; unrelated DOFs retained.");
        Need(IsStiffnessReview.BaseReference("Slab","Tall ULS",shell,false).SequenceEqual(new[]{1,1,.7,.25,.25,.4,.3,.2,.91,.92}),"Base slab direct bending and normal extensional only, twist/shear untouched.");
        Need(IsStiffnessReview.BaseReference("Wall","Tall ULS",shell,false).SequenceEqual(shell)&&IsStiffnessReview.BaseReference("Slab","Tall SLS",shell,true).SequenceEqual(shell),"No assumed wall or membrane bending mapping.");
        Need(frame[4]==.9&&shell[3]==.6,"Readonly reference original arrays unchanged.");
        Reject(()=>IsStiffnessReview.BaseReference("Slab","Tall Upper Bound",shell,false));
        var plan=IsStiffnessReview.Parse("Beam","1,KEEP,0.8,0.3,0.35,0.45","Reviewed adopted project edition","Reviewed factored case","Actual frame local axes",true);
        double[] objectNow=[1,.66,1,1,1,1,.81,.82],property=[1,1,1,1,1,.9,1,1];
        // A target below section plus a separate reduced object factor is deliberately rejected, even if product matches.
        Reject(()=>IsStiffnessReview.Propose(plan,objectNow,property,false));
        var updated=IsStiffnessReview.Propose(plan,objectNow,Enumerable.Repeat(1d,8).ToArray(),false);
        Need(updated.SequenceEqual(new[]{1,.66,.8,.3,.35,.45,.81,.82}),"Exact directional shear, torsion and two inertia targets; KEEP and mass/weight retained.");
        var divide=IsStiffnessReview.Parse("Beam","KEEP,KEEP,KEEP,KEEP,0.7,KEEP","Review","SLS","Map",true);
        var p2=Enumerable.Repeat(1d,8).ToArray();p2[4]=.7;
        var actual=IsStiffnessReview.Propose(divide,Enumerable.Repeat(1d,8).ToArray(),p2,false);
        Need(actual[4]==1&&p2[4]*actual[4]==.7,"Existing section factor satisfies target without double reduction.");
        Reject(()=>IsStiffnessReview.Parse("Beam","1,1,1,1,1,1,1,1","Review","Scope","Map",true));
        Reject(()=>IsStiffnessReview.Parse("Beam","1,1,1,1,1,1","Review","","Map",true));
        Reject(()=>IsStiffnessReview.Parse("Beam","1,1,1,1,1,1","Review","Scope","Map",false));
        Reject(()=>IsStiffnessReview.Parse("Beam","KEEP,KEEP,KEEP,KEEP,KEEP,KEEP","Review","Scope","Map",true));
        var mem=IsStiffnessReview.Parse("Wall","KEEP,KEEP,KEEP,0.5,KEEP,KEEP,KEEP,KEEP","Review","Scope","Map",true);
        Reject(()=>IsStiffnessReview.Propose(mem,shell,Enumerable.Repeat(1d,10).ToArray(),true));
        var zero=Enumerable.Repeat(1d,8).ToArray();zero[4]=0;Reject(()=>IsStiffnessReview.Propose(divide,objectNow,zero,false));
        Need(IsStiffnessReview.IsReference("Tall ULS")&&IsStiffnessReview.IsCustom(IsStiffnessReview.CustomBasis)&&!IsStiffnessReview.IsReference("ACI 318 SLS"),"Indian primary scopes isolated.");
        Console.WriteLine($"PASS {n} new IS16700 base reference and exact effective modifier review checks.");
    }
}
