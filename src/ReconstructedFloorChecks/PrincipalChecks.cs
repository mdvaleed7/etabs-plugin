using CSiNET8PluginExample1;
using static CSiNET8PluginExample1.PrincipalDirectionReport;
internal static class PrincipalChecks
{
    internal static void Run()
    {
        int n=0;void Need(bool b,string msg){if(!b)throw new Exception(msg);n++;}
        void Reject(Action a){try{a();}catch(InvalidDataException){n++;return;}throw new Exception("Expected principal rejection");}
        var basis=new Basis("A<&.edb","24","kN_m_C",new string('A',64),"Modal<&","SRSS",.05,10,"Flat",1,1,"L1","2026-12-25T00:00:00Z");
        DirectionSweep.Mode[] modes=[new(1,1,Math.Cos(Math.PI/6),Math.Sin(Math.PI/6),1,.01)];
        var r=DirectionSweep.Calculate(modes,1,false,.05,10,3);
        Mode[] Inputs(DirectionSweep.Mode[] m,DirectionSweep.Result result)=>m.Select(v=>new Mode(v.Number,v.Period,v.X,v.Y,v.Rz,v.Mass,v.Ordinate(3),v.Angle,v.Reaction(result.Peak.Angle,3))).ToArray();
        Frozen Freeze(Basis b,DirectionSweep.Mode[] m,DirectionSweep.Result result)=>Capture(b,Inputs(m,result),result.Samples.Select(v=>new Sample(v.Angle,v.Reaction)),new(result.Peak.Angle,result.Peak.Reaction),new(result.Perpendicular.Angle,result.Perpendicular.Reaction),result.Spread,[new(-1,0,1,0,"Wall")]);
        var f=Freeze(basis,modes,r);
        Need(f.Distinct&&Math.Abs(f.Axis!.Value-30)<.011&&Math.Abs(f.Peak.Reaction-1)<1e-9,"Independent single-mode axis 30 degrees and normalized maximum");
        Need(Math.Abs(f.Perpendicular.Angle-120)<.011&&f.Perpendicular.Reaction<1e-9,"Independent perpendicular zero");
        var html=Html(f);
        Need(html.Contains("class='polar-response'")&&html.Contains("class='cartesian-response'")&&html.Contains("class='reviewed-axis'")&&html.Contains("Plan backdrop"),"Actual two vector charts and reviewed backdrop");
        Need(html.Contains("A&lt;&amp;.edb")&&html.Contains("Modal&lt;&amp;")&&!html.Contains("A<&.edb"),"Escaped provenance and exact case");
        Need(html.Contains("Modal input and derived indices")&&html.Contains("Angular sample series"),"Complete basis and samples");
        DirectionSweep.Mode[] equal=[new(1,1,1,0,1),new(2,1,0,1,1)];
        var e=DirectionSweep.Calculate(equal,2,true,.05,10,3);
        var circle=Freeze(basis with{Method="CQC",RequestedModes=2,AvailableModes=2},equal,e);
        Need(!circle.Distinct&&circle.Axis is null&&circle.Modes.All(m=>m.AtAxis is null),"Degenerate equal-period equal participation held");
        Need(!Html(circle).Contains("class='reviewed-axis'")&&Html(circle).Contains("no distinct principal direction"),"No misleading axis marker in degenerate plot");
        Reject(()=>Capture(basis,Inputs(modes,r),r.Samples.Take(10).Select(v=>new Sample(v.Angle,v.Reaction)),new(r.Peak.Angle,r.Peak.Reaction),new(r.Perpendicular.Angle,r.Perpendicular.Reaction),r.Spread,[]));
        Reject(()=>Capture(basis,Inputs(modes,r),r.Samples.Select(v=>new Sample(v.Angle,v.Reaction)),new(r.Peak.Angle,r.Peak.Reaction),new(r.Perpendicular.Angle,r.Perpendicular.Reaction),r.Spread,[]));
        Reject(()=>Freeze(basis with{ModelHash="UNKNOWN"},modes,r));
        Reject(()=>Freeze(basis with{AvailableModes=2,RequestedModes=2},modes,r));
        Need(f.Modes[0].X>0&&f.Modes[0].Y>0&&f.Modes[0].Rz==.01,"Signed input roster frozen");
        Console.WriteLine($"PASS {n} fresh principal-direction report checks.");
    }
}
