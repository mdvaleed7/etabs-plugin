using System.Globalization;
using System.Net;
using System.Text;
namespace CSiNET8PluginExample1;
internal static class PrincipalDirectionReport
{
    internal sealed record Sample(double Angle,double Reaction);
    internal sealed record Mode(int Number,double Period,double X,double Y,double? Rz,double Mass,double Sa,double? Axis,double? AtAxis);
    internal sealed record PlanLine(double X1,double Y1,double X2,double Y2,string Kind);
    internal sealed record Basis(string Model,string Version,string Units,string ModelHash,string ModalCase,string Method,double Damping,double Increment,
        string Spectrum,int RequestedModes,int AvailableModes,string Story,string Captured);
    internal sealed record Frozen(Basis Basis,Mode[] Modes,Sample[] Samples,Sample Peak,Sample Perpendicular,double Spread,PlanLine[] Plan,bool Distinct)
    {
        public double? Axis=>Distinct?Peak.Angle:null;
    }
    private static bool Fin(double x)=>double.IsFinite(x);
    private static InvalidDataException Bad(string text)=>new("Principal direction NOT CHECKED: "+text);
    public static Frozen Capture(Basis b,IEnumerable<Mode> modes,IEnumerable<Sample> samples,Sample peak,Sample normal,double spread,IEnumerable<PlanLine> plan)
    {
        var m=modes.ToArray();var s=samples.ToArray();var p=plan.ToArray();
        if(new[]{b.Model,b.Version,b.Units,b.ModalCase,b.Method,b.Spectrum,b.Captured}.Any(string.IsNullOrWhiteSpace)||
            b.ModelHash.Length!=64||!b.ModelHash.All(Uri.IsHexDigit)||!Fin(b.Increment)||b.Increment is <.1 or >10||!Fin(b.Damping)||b.Damping is <.001 or >.999||
            b.RequestedModes<1||b.AvailableModes<1||m.Length!=Math.Min(b.RequestedModes,b.AvailableModes)||
            m.Where((v,i)=>v.Number!=i+1||!new[]{v.Period,v.X,v.Y,v.Mass,v.Sa}.All(Fin)||v.Period<=0||v.Mass<=0||v.Sa<0||
                v.Rz.HasValue&&!Fin(v.Rz.Value)||v.Axis.HasValue&&!Fin(v.Axis.Value)||v.AtAxis.HasValue&&(!Fin(v.AtAxis.Value)||v.AtAxis.Value<0)).Any())
            throw Bad("invalid model basis or incomplete modal roster.");
        int expected=(int)Math.Ceiling(180/b.Increment)+1;
        if(s.Length!=expected||s.Where((v,i)=>!Fin(v.Angle)||!Fin(v.Reaction)||v.Reaction<0||Math.Abs(v.Angle-Math.Min(180,i*b.Increment))>1e-7).Any()||
            !Fin(peak.Angle)||peak.Angle<0||peak.Angle>180||!Fin(peak.Reaction)||peak.Reaction<=0||
            !Fin(normal.Angle)||normal.Angle<0||normal.Angle>=180||!Fin(normal.Reaction)||normal.Reaction<0||
            Math.Abs(normal.Angle-(peak.Angle+90)%180)>1e-7||s.Any(v=>v.Reaction>peak.Reaction*(1+1e-9))||normal.Reaction>peak.Reaction*(1+1e-9)||
            Math.Abs(s[0].Reaction-s[^1].Reaction)>peak.Reaction*1e-7||!Fin(spread)||spread<0||spread>1||
            Math.Abs(spread-(1-s.Min(x=>x.Reaction)/peak.Reaction))>1e-7||
            p.Any(v=>!new[]{v.X1,v.Y1,v.X2,v.Y2}.All(Fin)||new[]{v.X1,v.Y1,v.X2,v.Y2}.Any(x=>Math.Abs(x)>1.001)||v.Kind is not("Floor" or "Beam" or "Column" or "Wall")))
            throw Bad("invalid/missing angular sample grid, response symmetry, spread or reviewed plan.");
        if(b.Story!="None"&&p.Length==0)throw Bad("selected plan geometry unavailable.");
        bool distinct=spread>=.005;
        if(distinct&&m.Any(v=>!v.AtAxis.HasValue))throw Bad("per-mode refined-axis evidence unavailable.");
        if(!distinct)m=m.Select(v=>v with{AtAxis=null}).ToArray();
        return new(b,m,s,peak,normal,spread,p,distinct);
    }
    private static string H(string? s)=>WebUtility.HtmlEncode(s??"");
    private static string N(double x)=>x.ToString("G12",CultureInfo.InvariantCulture);
    public static string Html(Frozen f)
    {
        var b=f.Basis;
        var html=new StringBuilder("""
        <!doctype html><html lang="en"><meta charset="utf-8"><title>Principal direction review</title>
        <style>body{font:14px Arial,sans-serif;color:#18324a;max-width:1100px;margin:20px auto}h1,h2{color:#145179}svg{max-width:100%;height:auto}th,td{border:1px solid #c2d0d9;padding:5px;text-align:left}table{border-collapse:collapse;width:100%}td{overflow-wrap:anywhere}section{break-inside:avoid}button{padding:10px}@media print{button{display:none}table{font-size:10px}thead{display:table-header-group}}</style>
        <button onclick="window.print()">Print / Save as PDF</button><h1>Principal direction — engineering review</h1>
        """);
        html.Append($"<p><b>NOT FOR DESIGN.</b> Relative modal reaction index only; actual code seismic force, completeness and allowable drift NOT CHECKED. {(f.Distinct?"Directional ranking only.":"NOT CHECKED: no distinct principal direction (spread &lt; 0.5%); axis withheld.")}</p>");
        html.Append($"<p>Model {H(b.Model)}; ETABS {H(b.Version)}; units {H(b.Units)}; saved SHA256 {H(b.ModelHash)}; captured {H(b.Captured)} UTC. Saved digest does not certify unsaved edits.</p>");
        html.Append($"<p>Modal case {H(b.ModalCase)}; {f.Modes.Length} used / {b.AvailableModes} available / requested {b.RequestedModes}; {H(b.Method)}; correlation damping {N(b.Damping)}; spectrum {H(b.Spectrum)}; grid {N(b.Increment)}° CCW from global +X; sampled spread {N(f.Spread*100)}%.</p>");
        double max=f.Peak.Reaction;double PX(double a,double r)=>205+145*r/max*Math.Cos(a*Math.PI/180);double PY(double a,double r)=>185-145*r/max*Math.Sin(a*Math.PI/180);
        double CX(double a)=>488+a*2.65;double CY(double r)=>330-280*r/max;
        html.Append("<section><h2>Polar and Cartesian response</h2><svg viewBox='0 0 1000 380' role='img' aria-label='Polar and Cartesian relative response'>");
        for(int i=1;i<=4;i++)html.Append($"<circle cx='205' cy='185' r='{N(145*i/4d)}' fill='none' stroke='#c4d3dd'/>");
        for(int a=0;a<360;a+=30)html.Append($"<line x1='205' y1='185' x2='{N(PX(a,max))}' y2='{N(PY(a,max))}' stroke='#dce6eb'/><text x='{N(205+165*Math.Cos(a*Math.PI/180))}' y='{N(185-165*Math.Sin(a*Math.PI/180))}' text-anchor='middle'>{a}°</text>");
        var polar=f.Samples.Concat(f.Samples.Skip(1).Select(s=>s with{Angle=s.Angle+180})).ToArray();
        html.Append("<polyline class='polar-response' fill='none' stroke='#147d82' stroke-width='2.4' points='");
        foreach(var s in polar)html.Append($"{N(PX(s.Angle,s.Reaction))},{N(PY(s.Angle,s.Reaction))} ");
        html.Append("'/>");
        for(int i=0;i<=4;i++){double y=CY(max*i/4);html.Append($"<line x1='488' y1='{N(y)}' x2='965' y2='{N(y)}' stroke='#dce6eb'/><text x='482' y='{N(y)}' text-anchor='end'>{N(max*i/4)}</text>");}
        for(int a=0;a<=180;a+=30)html.Append($"<line x1='{N(CX(a))}' y1='50' x2='{N(CX(a))}' y2='330' stroke='#dce6eb'/><text x='{N(CX(a))}' y='350' text-anchor='middle'>{a}°</text>");
        html.Append("<polyline class='cartesian-response' fill='none' stroke='#147d82' stroke-width='2.4' points='");
        foreach(var s in f.Samples)html.Append($"{N(CX(s.Angle))},{N(CY(s.Reaction))} ");
        html.Append("'/>");
        if(f.Distinct)
        {
            foreach(var (s,color) in new[]{(f.Peak,"#d97706"),(f.Perpendicular,"#315ea0")})
                html.Append($"<line class='reviewed-axis' x1='{N(PX(s.Angle+180,max))}' y1='{N(PY(s.Angle+180,max))}' x2='{N(PX(s.Angle,max))}' y2='{N(PY(s.Angle,max))}' stroke='{color}' stroke-width='2'/><circle cx='{N(CX(s.Angle))}' cy='{N(CY(s.Reaction))}' r='5' fill='{color}'/>");
        }
        html.Append("</svg></section>");
        html.Append(f.Distinct?$"<p>Peak {N(f.Peak.Angle)}° index {N(f.Peak.Reaction)}; perpendicular {N(f.Perpendicular.Angle)}° index {N(f.Perpendicular.Reaction)}.</p>":$"<p>Maximum index {N(max)}; direction and perpendicular classification withheld.</p>");
        if(f.Plan.Length>0)
        {
            html.Append($"<section><h2>Plan backdrop — {H(b.Story)} (normalized, not a scaled drawing)</h2><svg viewBox='0 0 400 400' role='img'>");
            foreach(var l in f.Plan){string color=l.Kind=="Wall"?"#334155":l.Kind=="Beam"?"#8898aa":"#cad5df";html.Append(l.Kind=="Column"?$"<rect x='{N(200+165*l.X1-2)}' y='{N(200+165*l.Y1-2)}' width='4' height='4' fill='#334155'/>":$"<line x1='{N(200+165*l.X1)}' y1='{N(200+165*l.Y1)}' x2='{N(200+165*l.X2)}' y2='{N(200+165*l.Y2)}' stroke='{color}'/>");}
            if(f.Distinct)foreach(var a in new[]{f.Peak.Angle,f.Perpendicular.Angle}){double dx=165*Math.Cos(a*Math.PI/180),dy=165*Math.Sin(a*Math.PI/180);html.Append($"<line x1='{N(200-dx)}' y1='{N(200+dy)}' x2='{N(200+dx)}' y2='{N(200-dy)}' stroke='#d97706'/>");}
            html.Append("</svg></section>");
        }
        html.Append("<h2>Modal input and derived indices</h2><table><thead><tr><th>Mode</th><th>T s</th><th>Signed X</th><th>Signed Y</th><th>Rz</th><th>Mass (model basis)</th><th>Sa/g</th><th>Mode direction °</th><th>Index at peak</th></tr></thead><tbody>");
        string Maybe(double? v)=>v.HasValue?N(v.Value):"NOT CHECKED";
        foreach(var m in f.Modes)html.Append($"<tr><td>{m.Number}</td><td>{N(m.Period)}</td><td>{N(m.X)}</td><td>{N(m.Y)}</td><td>{Maybe(m.Rz)}</td><td>{N(m.Mass)}</td><td>{N(m.Sa)}</td><td>{Maybe(m.Axis)}</td><td>{Maybe(m.AtAxis)}</td></tr>");
        html.Append("</tbody></table><h2>Angular sample series</h2><table><thead><tr><th>Angle °</th><th>Relative index</th></tr></thead><tbody>");
        foreach(var s in f.Samples)html.Append($"<tr><td>{N(s.Angle)}</td><td>{N(s.Reaction)}</td></tr>");
        return html.Append("</tbody></table></html>").ToString();
    }
}
