using CSiNET8PluginExample1;
using D=CSiNET8PluginExample1.DiaphragmEvidenceMath;
internal static class DiaphragmEvidenceChecks
{
    internal static void Run(){void T(bool b,string why){if(!b)throw new InvalidOperationException("Diaphragm evidence: "+why);}bool Near(double a,double b)=>Math.Abs(a-b)<1e-10;bool Held(Action f){try{f();return false;}catch(InvalidDataException){return true;}}
        D.Shell[] shells=[new("S1","A",["1","2","3","4"]),new("S2","A",["2","5","6","3"]),new("S3","B",["7","8","9","10"])];var p=D.Partitions(shells);T(p.Length==2&&p[0].EdgeConnected&&p[0].Members.Length==6&&p[1].Members.Length==4,"physical membership and shared-edge connectivity");
        var dis=D.Partitions([new("S1","A",["1","2","3","4"]),new("S2","A",["4","5","6","7"])]);T(!dis[0].EdgeConnected,"point-only contact not connected floor");
        T(Held(()=>D.Partitions([shells[0],new("S4","B",["2","11","12","3"])]))&&Held(()=>D.Partitions([shells[0],new("S4","A",["4","3","2","1"])])),"cross-diaphragm ownership and duplicate polygons rejected");
        D.SignedMotion[] nodes=[new("a",-2,-1,0,0),new("b",2,-1,0,0),new("c",-2,1,0,0),new("d",2,1,0,0)];string[] ids=nodes.Select(x=>x.Id).ToArray();var rigid=nodes.Select(x=>x with{Ux=3-.4*x.Y,Uy=-2+.4*x.X}).ToArray();var fit=D.Fit(rigid,ids);T(Near(fit.Tx,3)&&Near(fit.Ty,-2)&&Near(fit.TwistPerMetre,.4)&&Near(fit.RelativeResidual,0),"least-squares rigid translation and twist witness");
        var distorted=rigid.Select(x=>x.Id=="a"?x with{Ux=x.Ux+1}:x).ToArray();T(D.Fit(distorted,ids).RelativeResidual>.05,"distortion is visible, no claimed classification");
        T(Held(()=>D.Fit(rigid.Take(3).ToArray(),ids))&&Held(()=>D.Fit(nodes,ids))&&Held(()=>D.Fit(rigid.Select(x=>x with{Y=0}).ToArray(),ids)),"missing, zero-response and degenerate shape held");
        var motions=nodes.Select(q=>q with{Ux=q.Y<0?.002:.004}).ToArray();var pair=D.EdgeDrifts(motions,ids,true);T(pair.Length==2&&pair.All(r=>Near(r.MaxOverMin!.Value,2)&&Near(r.MaxOverAverage!.Value,4.0/3)&&Near(r.Width,2)),"matched concurrent opposing edges, actual ratio arithmetic");
        var zero=motions.Select(q=>q.Y<0?q with{Ux=0}:q).ToArray();T(D.EdgeDrifts(zero,ids,true).All(x=>x.MaxOverMin is null&&Near(x.MaxOverAverage!.Value,2)),"zero edge null max/min rather than infinity/pass");
        T(Held(()=>D.EdgeDrifts(motions.Take(3).ToArray(),ids,true))&&Held(()=>D.EdgeDrifts(motions.Select(q=>q.Id=="d"?q with{X=3}:q).ToArray(),ids,true)),"incomplete or unmatched edge station held");
        Console.WriteLine("9 independent diaphragm roster, rigid mode fit, concurrent edge witness and rejection groups OK (no native or code approval).");
    }
}
