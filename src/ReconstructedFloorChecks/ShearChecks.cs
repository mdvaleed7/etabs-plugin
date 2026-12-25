using CSiNET8PluginExample1;
using static CSiNET8PluginExample1.SignedShearEvidence;
internal static class ShearChecks
{
    internal static void Run()
    {
        int n=0;void Need(bool b,string message){if(!b)throw new Exception(message);n++;}
        void Reject(Action a){try{a();}catch(InvalidDataException){n++;return;}throw new Exception("Expected concurrent partition rejection");}
        bool Near(double a,double b)=>Math.Abs(a-b)<1e-8;
        var step=new DriftEvidence.StepIdentity("Single Value","0","");
        Member[] roster=[new("C1","Frame",["frame:C1"]),new("C2","Frame",["frame:C2"]),new("P1","Pier",["area:A1","area:A2","frame:C3"])];
        Row[] rows=[new("C1","Frame","EQX",step,30,0,1,0,1),new("C2","Frame","EQX",step,10,0,1,0,-1),new("P1","Pier","EQX",step,80,0,1,0,1)];
        Convention sign=new(1,1,1,"independent positive bottom internal cut basis");
        var result=Evaluate("EQX",roster,rows,100,step,sign);
        Need(Near(result.Frames,20)&&Near(result.Piers,80)&&Near(result.Sum,100)&&Near(result.Residual,0),"Independent signed frame cancellation, pier group counted once");
        Need(Near(result.FrameShare!.Value,20)&&Near(result.PierShare!.Value,80),"Signed partition percentages of native total");
        var neg=Evaluate("EQX",roster,rows.Select(r=>r with{RawV2=-r.RawV2}).ToArray(),-100,step,sign);
        Need(Near(neg.Frames,-20)&&Near(neg.Piers,-80)&&Near(neg.FrameShare!.Value,20),"Negative direction remains signed");
        var res=Evaluate("EQX",roster,rows,90,step,sign);
        Need(res.FrameShare is null&&Near(res.Residual,10),"Non-closing shares suppressed, raw residual preserved");
        Need(Evaluate("EQX",roster,rows,0,step,sign).FrameShare is null,"Zero denominator held");
        Reject(()=>Evaluate("EQX",roster,rows.Take(2).ToArray(),100,step,sign));
        Reject(()=>Evaluate("EQX",roster,rows.Append(rows[0]).ToArray(),100,step,sign));
        Reject(()=>Evaluate("EQX",[roster[0],roster[1],roster[2] with{PhysicalIds=["frame:C1","area:A1"]}],rows,100,step,sign));
        Reject(()=>Evaluate("EQX",roster,rows.Select(r=>r.Owner=="C1"?r with{Case="EQY"}:r).ToArray(),100,step,sign));
        Reject(()=>Evaluate("EQX",roster,rows.Select(r=>r.Owner=="C1"?r with{Step=new("Max","0","")}:r).ToArray(),100,step,sign));
        Reject(()=>Evaluate("EQX",roster,rows,100,step,sign with{Basis=""}));
        Reject(()=>Evaluate("EQX",roster,rows,100,step,sign with{Frame=0}));
        Reject(()=>Evaluate("EQX",roster,rows.Select(r=>r.Owner=="C1"?r with{Axis2=.5}:r).ToArray(),100,step,sign));
        Need(Near(Project(new("R","Frame","EQX",step,30,40,.6,.8,1),sign),50),"Independent orthonormal angled-axis projection with both signed components");
        Console.WriteLine($"PASS {n} fresh concurrent signed shear partition checks.");
    }
}
