using System.Data;
using System.Text.Json;
using static CSiNET8PluginExample1.ConnectedJointReview;
using static CSiNET8PluginExample1.ConnectedConfinementReview;
namespace CSiNET8PluginExample1;

/// <summary>Uniaxial nominal sectional strength only. Global X/Y refer to bending in the vertical frame plane.</summary>
internal static class AciColumnNominalReview
{
    internal const string Clauses="ACI 318-19 IN-LB 20.2.2, 22.2.1–3, 22.4.2, 18.7.4.1; 18.7.3.2 selected axial case";
    internal const double Fy=60000*ConnectedAciSmfReview.PsiToMPa,Es=29000000*ConnectedAciSmfReview.PsiToMPa;
    internal sealed record Bar(string Id,double X,double Y,double Area);
    internal sealed record Material(string End,string Member,string NativeEnd,double FcPsi,double MinCover,double MinClear,string Evidence);
    internal sealed record BarRow(string End,string Member,string NativeEnd,string Id,double X,double Y,double Area);
    internal sealed record Direction(string End,string Member,string NativeEnd,string Axis,string PositiveCompressionFace,string Evidence);
    internal sealed record Steel(string Id,double Distance,double Strain,double StressMPa,double NetForceKN,double ConcreteAreaMm2);
    internal sealed record Nominal(double NeutralAxisMm,double BlockDepthMm,double Beta,double AxialKN,double MomentKNm,double PoKN,double PmaxKN,Steel[] SteelRows);
    internal sealed record Transfer(JointCapture I,JointCapture J,DataTable Basis);
    private static InvalidDataException Bad(string m)=>new("ACI nominal column section NOT CHECKED: "+m);
    private static bool P(double x)=>double.IsFinite(x)&&x>0;
    private static bool V(string s)=>!string.IsNullOrWhiteSpace(s)&&!s.Any(char.IsControl);
    internal static Nominal Calculate(double wx,double wy,Bar[] bars,double fcPsi,double pu,string axis,string face,double cover,double clear,bool reviewed)
    {
        if(!reviewed||!P(wx)||!P(wy)||Math.Min(wx,wy)<304.8||Math.Min(wx,wy)/Math.Max(wx,wy)<.4||fcPsi<3000||fcPsi>10000||!double.IsFinite(fcPsi)||!double.IsFinite(pu)||pu<0||
            axis is not("X" or "Y")||face is not("+" or "-")||!P(cover)||!P(clear)||bars.Length is <4 or >200||bars.Select(x=>x.Id).Distinct().Count()!=bars.Length||
            bars.Any(x=>!V(x.Id)||!P(x.Area)||!double.IsFinite(x.X)||!double.IsFinite(x.Y)))throw Bad("reviewed ordinary normalweight rectangular tied SMF Grade60 section, actual bar coordinates/areas, uniaxial compression and bounded materials required.");
        double h=axis=="X"?wx:wy,b=axis=="X"?wy:wx,fc=fcPsi*ConnectedAciSmfReview.PsiToMPa;
        double ast=bars.Sum(x=>x.Area),ag=b*h;
        if(!P(ag)||!P(ast)||ast<.01*ag||ast>.06*ag)throw Bad("longitudinal steel area outside bounded ACI SMF range.");
        var rs=bars.Select(q=>Math.Sqrt(q.Area/Math.PI)).ToArray();
        for(int k=0;k<bars.Length;k++)
        {
            var q=bars[k];double r=rs[k];
            if(Math.Min(Math.Min(q.X,wx-q.X),Math.Min(q.Y,wy-q.Y))-r<cover-1e-7)throw Bad("actual bar outside reviewed clear cover: "+q.Id);
            for(int l=k+1;l<bars.Length;l++)if(double.Hypot(q.X-bars[l].X,q.Y-bars[l].Y)-r-rs[l]<clear-1e-7)throw Bad("actual bar overlap or insufficient reviewed clear distance.");
        }
        double po=(.85*fc*(ag-ast)+Fy*ast)/1000,pmax=.8*po;
        if(!P(po)||pu>=pmax)throw Bad("axial action at/above tied nominal compression cap; no extrapolation.");
        double beta=Math.Max(.65,.85-.05*Math.Max(0,fcPsi-4000)/1000);
        // Exclude the actual portion of each circular nominal steel area occupied by the concrete stress block.
        // This avoids a spurious discontinuity when the rectangular stress-block edge crosses a bar centroid.
        Nominal At(double c)
        {
            double a=Math.Min(h,beta*c),force=.85*fc*b*a/1000,mo=force*(h/2-a/2)/1000;
            var steel=new Steel[bars.Length];
            for(int k=0;k<bars.Length;k++)
            {
                var q=bars[k];double r=rs[k],u=axis=="X"?q.X:q.Y;double d=face=="-"?u:h-u;
                double strain=.003*(1-d/c),stress=Math.Clamp(Es*strain,-Fy,Fy),sf=stress*q.Area/1000;
                double z=Math.Clamp(a-d,-r,r),root=Math.Sqrt(Math.Max(0,r*r-z*z));
                double displaced=z<=-r?0:z>=r?q.Area:r*r*(Math.Asin(z/r)+Math.PI/2)+z*root;
                double first=d*displaced-(2d/3)*root*root*root; // integral of distance from compression face over left disk segment
                double cf=.85*fc*displaced/1000;
                force+=sf-cf;mo+=sf*(h/2-d)/1000-.85*fc*(h/2*displaced-first)/1e6;
                steel[k]=new(q.Id,d,strain,stress,sf-cf,displaced);
            }
            return new(c,a,beta,force,mo,po,pmax,steel);
        }
        double lo=h*1e-9,hi=h;var low=At(lo);var high=At(hi);
        while(high.AxialKN<pu&&hi<h*1e6){hi*=2;high=At(hi);}
        if(low.AxialKN>pu||high.AxialKN<pu)throw Bad("failed axial bracket.");
        Nominal result=high;
        for(int k=0;k<160;k++){double mid=(lo+hi)/2;result=At(mid);if(Math.Abs(result.AxialKN-pu)<=Math.Max(1e-7,pu*1e-10))break;if(result.AxialKN>pu)hi=mid;else lo=mid;}
        if(!P(result.MomentKNm)||!double.IsFinite(result.AxialKN)||Math.Abs(result.AxialKN-pu)>Math.Max(1e-6,pu*1e-9))throw Bad("unresolved axial equilibrium or nonpositive resistance for requested compression orientation.");
        return result;
    }
    internal static Transfer Apply(JointCapture i,JointCapture j,Section section,Material[] materials,BarRow[] bars,Direction[] directions,bool reviewed)
    {
        if(!reviewed||section.Axes.Length!=9||section.Axes.Any(x=>!double.IsFinite(x)))throw Bad("explicit local/global section and bar-face sign review required.");
        double wx=Math.Abs(section.Axes[1])*section.D+Math.Abs(section.Axes[2])*section.B,wy=Math.Abs(section.Axes[4])*section.D+Math.Abs(section.Axes[5])*section.B;
        var originals=new[]{i,j};var roster=originals.SelectMany(c=>c.Roster.Ends.Where(e=>e.Kind=="Column").Select(e=>(c.End,e.Id,e.NativeEnd))).ToHashSet();
        if(roster.Count!=4||materials.Length!=4||materials.Select(x=>(x.End,x.Member,x.NativeEnd)).Distinct().Count()!=4||!materials.Select(x=>(x.End,x.Member,x.NativeEnd)).ToHashSet().SetEquals(roster)||
           !bars.Select(x=>(x.End,x.Member,x.NativeEnd)).ToHashSet().SetEquals(roster)||directions.Length!=8||directions.Select(x=>(x.End,x.Member,x.NativeEnd,x.Axis)).Distinct().Count()!=8||
           !directions.Select(x=>(x.End,x.Member,x.NativeEnd,x.Axis)).ToHashSet().SetEquals(roster.SelectMany(r=>new[]{(r.End,r.Id,r.NativeEnd,"X"),(r.End,r.Id,r.NativeEnd,"Y")})))throw Bad("exact material, bar and both-direction roster for the four actual adjacent column ends required.");
        var basis=new DataTable("Calculated ACI column nominal strength source");basis.Columns.Add("Item");basis.Columns.Add("Evidence");
        basis.Rows.Add("Method",Clauses+" | no phi, no biaxial/slenderness/whole-case envelope; nominal moment at selected factored axial action");
        JointCapture Convert(JointCapture c)
        {
            _=ActionTable(c.Roster,c.Case,c.Actions);
            foreach(string axis in new[]{"X","Y"})
            {
                var pair=directions.Where(x=>x.End==c.End&&x.Axis==axis).ToArray();
                if(pair.Length!=2||pair[0].PositiveCompressionFace==pair[1].PositiveCompressionFace)throw Bad("opposite physical compression faces needed for adjacent columns resisting one common joint rotation.");
            }
            var caps=c.Capacities.ToArray();basis.Rows.Add(c.End+" original capture before calculated replacement",JsonSerializer.Serialize(c));
            foreach(var m in materials.Where(x=>x.End==c.End))
            {
                if(!V(m.Evidence))throw Bad("actual face material/geometry/rebar layout evidence missing.");
                var e=c.Roster.Ends.Single(x=>x.Id==m.Member&&x.NativeEnd==m.NativeEnd&&x.Kind=="Column");
                if(e.Section!=section.Property)throw Bad("adjacent column does not share actual assigned section property.");
                double pu=-c.Actions.Single(x=>x.Member==m.Member&&x.NativeEnd==m.NativeEnd).P;
                var ba=bars.Where(x=>x.End==m.End&&x.Member==m.Member&&x.NativeEnd==m.NativeEnd).Select(x=>new Bar(x.Id,x.X,x.Y,x.Area)).ToArray();
                basis.Rows.Add(c.End+" "+m.Member+" reviewed bar geometry",JsonSerializer.Serialize(new{m,GlobalWidthX=wx,GlobalWidthY=wy,Bars=ba,PuKN=pu}));
                foreach(var d in directions.Where(x=>x.End==m.End&&x.Member==m.Member&&x.NativeEnd==m.NativeEnd))
                {
                    if(d.PositiveCompressionFace is not("+" or "-")||!V(d.Evidence))throw Bad("explicit reviewed positive common-rotation mapping required.");
                    var pos=Calculate(wx,wy,ba,m.FcPsi,pu,d.Axis,d.PositiveCompressionFace,m.MinCover,m.MinClear,true);
                    var neg=Calculate(wx,wy,ba,m.FcPsi,pu,d.Axis,d.PositiveCompressionFace=="+"?"-":"+",m.MinCover,m.MinClear,true);
                    int k=Array.FindIndex(caps,x=>x.Member==m.Member&&x.NativeEnd==m.NativeEnd&&x.Axis==d.Axis);
                    if(k<0)throw Bad("matching captured nominal column row missing.");
                    var original=caps[k];caps[k]=original with{Positive=pos.MomentKNm,Negative=neg.MomentKNm,Evidence="Calculated bounded nominal section at selected captured Pu; "+d.Evidence+" | "+m.Evidence};
                    basis.Rows.Add(c.End+" "+m.Member+" "+d.Axis+" calculated capacities",JsonSerializer.Serialize(new{d,Original=original,Positive=pos,Negative=neg}));
                }
            }
            return c with{Capacities=caps};
        }
        var a=Convert(i);var b=Convert(j);return new(a,b,basis);
    }
}
