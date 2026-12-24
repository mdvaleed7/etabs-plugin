using CSiNET8PluginExample1;
internal static class TallAuditMathChecks
{
    internal static void Run()
    {
        void T(bool ok,string name){if(!ok)throw new InvalidOperationException("Tall setup audit "+name);}
        T(TallAuditMath.ReviewMass(true,false,true,[new("Dead",1,1)]).PossibleDoubleCount,"possible self-mass overlap");
        T(TallAuditMath.ReviewMass(false,false,true,[new("Mass",1,0)]).Valid,"load-only source valid structurally");
        T(!TallAuditMath.ReviewMass(false,false,true,[new("Mass",1,0),new("mass",.5,0)]).Valid,"duplicate pattern names");
        T(!TallAuditMath.ReviewMass(true,false,false,[new("Mass",1,0)]).Valid,"flags mismatch");
        double[] vals(double f)=>[1,1,1,1,f,f,1,1];
        var rows=new[]{new TallAuditMath.ModRow("Frame section","S","","","",vals(.5)),new TallAuditMath.ModRow("Frame object","O","S","None","",vals(.7))};
        var mode=TallAuditMath.Effective(rows).Single();
        T(mode.DoubleReduction&&Math.Abs(mode.Effective![4]-.35)<1e-12,"effective factor multiplication");
        T(TallAuditMath.Effective([rows[0],rows[1] with {AutoSelect="List"}])[0].Effective is null,"unresolved auto-select hold");
        T(TallAuditMath.Effective([rows[0],rows[0],rows[1]])[0].Effective is null,"duplicate section hold");
        var a=new[]{new TallAuditMath.RawMode("MOD","Mode",1,2,.7,.1,.05,.7,.1,.05),new TallAuditMath.RawMode("MOD","Mode",2,1,.1,.7,.05,.8,.8,.1)};
        var b=new[]{new TallAuditMath.SignedMode("MOD","Mode",1,2,-4,1,2,3,4),new TallAuditMath.SignedMode("MOD","Mode",2,1,1,-3,1,3,4)};
        T(TallAuditMath.ExactModal("MOD",a,b)[0].SignedX==-4,"signed factors retained");
        bool Reject(TallAuditMath.RawMode[] r,TallAuditMath.SignedMode[] f){try{TallAuditMath.ExactModal("MOD",r,f);return false;}catch(InvalidDataException){return true;}}
        T(Reject([a[0],a[1] with {Step=3}],b),"gap rejects");
        T(Reject([a[0],a[1] with {SumUX=.9}],b),"sum mismatch rejects");
        T(Reject(a,[b[0],b[1] with {Case="OTHER"}]),"wrong selected case rejects");
        T(Reject(a,[b[0],b[1] with {Period=.9}]),"period mismatch rejects");
        T(TallAuditMath.ValidSpectrum([new("U1","F",9.81,"Global",0)]),"read source terms");
        T(!TallAuditMath.ValidSpectrum([new("U1","F",double.NaN,"Global",0)]),"invalid native scale");
        T(TallAuditMath.ValidCurve([0,.2,2],[1,2.5,.5])&&!TallAuditMath.ValidCurve([0,.2,.2],[1,2.5,.5]),"curve ordering");
        Console.WriteLine("15 typed setup evidence guards: mass source, effective modifiers, modal roster and spectrum values OK (offline).");
    }
}
