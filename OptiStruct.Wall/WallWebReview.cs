using System.Data;
using System.Globalization;
using System.Net;
using System.Text;
using static CSiNET8PluginExample1.MixedPerimeterReview;
namespace CSiNET8PluginExample1;
internal static class WallWebReview
{
    internal sealed record Wall(string Mark,double Length,double Thickness,double Height,double Left,double Right);
    internal sealed record Web(double Cover,double MinimumClear,int VerticalDia,int HorizontalDia,double VerticalPitch,double HorizontalPitch,
        double VerticalEdgeOffset,double VerticalEndOffset,double HorizontalEndOffset,double HorizontalEdgeOffset,double VerticalFaceOffset,double HorizontalFaceOffset,
        double Density,Cut VerticalCut,Cut HorizontalCut,string Source,bool Reviewed);
    internal sealed record Bar(string Role,int Dia,double X,double Y,double Z,double X2,double Y2,double Z2);
    internal sealed record Result(Wall Geometry,MixedPerimeterReview.Result Left,MixedPerimeterReview.Result Right,Web Inputs,Bar[] WebBars,DataTable Schedule,DataTable Basis);
    private static InvalidDataException Bad(string s)=>new("Wall web NOT CHECKED: "+s);
    private static bool Valid(string s)=>!string.IsNullOrWhiteSpace(s)&&!s.Any(char.IsControl);
    private static bool Fin(double d)=>double.IsFinite(d);
    private static double[] Stations(double start,double end,double pitch)
    {
        if(!Fin(start)||!Fin(end)||!Fin(pitch)||pitch<=0||end<=start||Math.Ceiling((end-start)/pitch)>1000)throw Bad("invalid or excessive web station range.");
        int intervals=(int)Math.Ceiling((end-start)/pitch);return Enumerable.Range(0,intervals+1).Select(i=>start+(end-start)*i/intervals).ToArray();
    }
    private static void Cage(Wall g,MixedPerimeterReview.Result c,double width)
    {
        if(c.Geometry.Kind!="WallBoundary"||c.Geometry.Width!=width||c.Geometry.Depth!=g.Thickness||c.Geometry.Height!=g.Height||
            c.Points.Length<4||c.Levels.Length==0||c.Points.Any(p=>!Fin(p.X)||!Fin(p.Y)||p.X-p.D/2d<0||p.X+p.D/2d>width||p.Y-p.D/2d<0||p.Y+p.D/2d>g.Thickness))throw Bad("boundary reviewed geometry does not match actual wall length/thickness/height.");
    }
    public static Result Build(Wall g,MixedPerimeterReview.Result left,MixedPerimeterReview.Result right,Web w)
    {
        if(!w.Reviewed||!Valid(g.Mark)||!Valid(w.Source)||!new[]{g.Length,g.Thickness,g.Height,g.Left,g.Right,w.Cover,w.MinimumClear,w.VerticalPitch,w.HorizontalPitch,
            w.VerticalEdgeOffset,w.VerticalEndOffset,w.HorizontalEndOffset,w.HorizontalEdgeOffset,w.VerticalFaceOffset,w.HorizontalFaceOffset,w.Density}.All(Fin)||
            g.Length<=0||g.Thickness<=0||g.Height<=0||g.Left<=0||g.Right<=0||g.Left+g.Right>=g.Length||w.Cover<0||w.MinimumClear<=0||w.Density<=0||w.Density>20000||
            !new[]{8,10,12,16,20,25,32}.Contains(w.VerticalDia)||!new[]{8,10,12,16,20,25,32}.Contains(w.HorizontalDia))throw Bad("explicit wall, web, boundary and source review required.");
        Cage(g,left,g.Left);Cage(g,right,g.Right);
        if(left.Geometry.Mark==right.Geometry.Mark)throw Bad("distinct independently reviewed left and right cage identities required.");
        double rv=w.VerticalDia/2d,rh=w.HorizontalDia/2d,ve=w.VerticalEdgeOffset,he=w.HorizontalEdgeOffset,
            vz=w.VerticalEndOffset,hz=w.HorizontalEndOffset,vf=w.VerticalFaceOffset,hf=w.HorizontalFaceOffset;
        if(ve<rv+w.MinimumClear||he<rh+w.MinimumClear||vz<w.Cover+rv||hz<w.Cover+rh||vf<w.Cover+rv||hf<w.Cover+rh||
            g.Thickness-2*vf<2*rv+w.MinimumClear||g.Thickness-2*hf<2*rh+w.MinimumClear||
            Math.Abs(vf-hf)<rv+rh-1e-7||g.Thickness-vf-hf<rv+rh-1e-7)
            throw Bad("face cover, end cover, web/boundary margin or opposed/perpendicular curtain separation inadequate.");
        // Each web bar is confined to the web-only region; no guessed embedment in either boundary.
        double x1=g.Left+he,x2=g.Length-g.Right-he;
        if(x2<=x1||2*vz>=g.Height)throw Bad("horizontal run or vertical elevation does not fit.");
        var xs=Stations(g.Left+ve,g.Length-g.Right-ve,w.VerticalPitch);
        var zs=Stations(hz,g.Height-hz,w.HorizontalPitch);
        if(xs.Zip(xs.Skip(1)).Any(p=>p.Second-p.First-w.VerticalDia<w.MinimumClear-1e-7)||
           zs.Zip(zs.Skip(1)).Any(p=>p.Second-p.First-w.HorizontalDia<w.MinimumClear-1e-7))throw Bad("actual station clear spacing is below reviewed minimum.");
        if(xs.Length+zs.Length>1000)throw Bad("web roster exceeds bounded review.");
        List<Bar> bars=[];
        foreach(var y in new[]{vf,g.Thickness-vf})foreach(var x in xs)
            bars.Add(new("Vertical",w.VerticalDia,x,y,vz,x,y,g.Height-vz));
        foreach(var y in new[]{hf,g.Thickness-hf})foreach(var z in zs)
            bars.Add(new("Horizontal",w.HorizontalDia,x1,y,z,x2,y,z));
        // Boundary bars have physical section positions. The web clearance margin is conservative across the virtual boundary plane.
        foreach(var c in new[]{(C:left,Offset:0d),(C:right,Offset:g.Length-g.Right)})
        foreach(var bp in c.C.Points)
        {
            foreach(var b in bars.Where(b=>b.Role=="Vertical"))
                if(double.Hypot(b.X-bp.X-c.Offset,b.Y-bp.Y)-(b.Dia+bp.D)/2d<w.MinimumClear-1e-7)throw Bad("web vertical bar and boundary cage bar clash.");
            foreach(var b in bars.Where(b=>b.Role=="Horizontal"))
            {
                double bx=bp.X+c.Offset;double dx=bx-Math.Clamp(bx,b.X,b.X2);
                if(double.Hypot(dx,b.Y-bp.Y)-(b.Dia+bp.D)/2d<w.MinimumClear-1e-7)throw Bad("web horizontal bar endpoint and boundary cage bar clash.");
            }
        }
        var schedule=new DataTable("Wall boundary and double-curtain reviewed quantity groups");
        foreach(string s in new[]{"Zone","Mark","Role","Diameter mm","Count","Nominal centreline each mm","Reviewed cut each mm","Reviewed total length m","Reviewed mass kg","Review / cut basis"})schedule.Columns.Add(s,typeof(object));
        foreach(var group in new[]{(Name:"Left",C:left),(Name:"Right",C:right)})
        foreach(DataRow row in group.C.Schedule.Rows)
            if(row["Mark"].ToString()!="TOTAL")schedule.Rows.Add(group.Name,row["Mark"],row["Role"],row["Diameter mm"],row["Count"],row["Nominal centreline mm"],row["Reviewed cut each mm"],row["Reviewed total length m"],row["Reviewed mass kg"],row["Review / cut basis"]);
        void Add(string role,int dia,int count,double nominal,Cut cut)
        {
            if(cut.Length.HasValue&&(!Fin(cut.Length.Value)||cut.Length.Value<nominal-1e-7||!Valid(cut.Evidence)))throw Bad("reviewed web cut and source required; cut cannot be shorter than drawn centreline.");
            double? m=cut.Length*count/1000,kg=m*w.Density*Math.PI*Math.Pow(dia/1000d,2)/4;
            if(m.HasValue&&(!Fin(m.Value)||!Fin(kg!.Value)))throw Bad("nonfinite web quantity.");
            schedule.Rows.Add("Web",role,role+" — two faces",dia,count,nominal,cut.Length,m,kg,cut.Length.HasValue?"Reviewed cut: "+cut.Evidence:"Nominal only; cut / mass NOT CHECKED");
        }
        Add("Vertical",w.VerticalDia,2*xs.Length,g.Height-2*vz,w.VerticalCut);Add("Horizontal",w.HorizontalDia,2*zs.Length,x2-x1,w.HorizontalCut);
        var known=schedule.AsEnumerable().Where(x=>!x.IsNull("Reviewed mass kg")).ToArray();int missing=schedule.Rows.Count-known.Length;
        schedule.Rows.Add("TOTAL","Review subtotal",null,null,null,null,null,known.Length==0?null:known.Sum(x=>Convert.ToDouble(x["Reviewed total length m"])),known.Length==0?null:known.Sum(x=>Convert.ToDouble(x["Reviewed mass kg"])),missing==0?"All listed cuts reviewed; no fabrication approval.":$"{missing} missing cut groups: partial only.");
        var basis=new DataTable("Full wall geometry and independent cage provenance");basis.Columns.Add("Item");basis.Columns.Add("Value");
        basis.Rows.Add("Source",w.Source);basis.Rows.Add("Wall",g.Mark+" | "+g.Length+" x "+g.Thickness+" x "+g.Height+" mm");
        basis.Rows.Add("Boundary widths",g.Left+" / "+g.Right+" mm");basis.Rows.Add("Web clear width",g.Length-g.Left-g.Right);
        basis.Rows.Add("Web input",System.Text.Json.JsonSerializer.Serialize(w));
        basis.Rows.Add("Vertical x stations",string.Join(", ",xs.Select(N)));basis.Rows.Add("Horizontal z stations",string.Join(", ",zs.Select(N)));
        basis.Rows.Add("Actual vertical/horizontal pitch",N(xs[1]-xs[0])+" / "+N(zs[1]-zs[0])+" mm");
        foreach(var group in new[]{(Name:"Left",C:left),(Name:"Right",C:right)})foreach(DataRow row in group.C.Basis.Rows)basis.Rows.Add(group.Name+" | "+row[0],row[1]);
        basis.Rows.Add("Scope","Two independent boundary cages and double web curtains. Horizontal and vertical drawn runs stop before cage and wall ends. No anchorage/development, overlap, hooks, cross-tie restraint, web/cage connection, wall shear/strength, confinement code or construction approval. Reviewed cut lengths may include extensions not drawn; not automatically inferred.");
        return new(g,left,right,w,bars.ToArray(),schedule,basis);
    }
    internal sealed record Stroke(string Layer,double X,double Y,double X2,double Y2,bool Circle=false,double Radius=0);
    public static Stroke[] Drawing(Result r)
    {
        var g=r.Geometry;List<Stroke> lines=[];double elevation=g.Thickness+Math.Max(300,g.Thickness);
        void L(string l,double x,double y,double xx,double yy)=>lines.Add(new(l,x,y,xx,yy));
        void Box(string l,double x,double y,double w,double h){L(l,x,y,x+w,y);L(l,x+w,y,x+w,y+h);L(l,x+w,y+h,x,y+h);L(l,x,y+h,x,y);}
        void C(string l,double x,double y,double dia)=>lines.Add(new(l,x,y,x,y,true,dia/2));
        Box("SECTION",0,0,g.Length,g.Thickness);Box("ELEVATION",0,elevation,g.Length,g.Height);
        foreach(var b in new[]{(Name:"LEFT",C:r.Left,Offset:0d),(Name:"RIGHT",C:r.Right,Offset:g.Length-g.Right)})
        {
            var d=b.C.Geometry;double inset=d.HoopCover+d.Hoop/2d;double x=b.Offset;
            Box(b.Name+"_HOOP",x+inset,inset,d.Width-2*inset,g.Thickness-2*inset);
            foreach(var tie in b.C.Ties){var p=b.C.Points[tie.A];var q=b.C.Points[tie.B];L(b.Name+"_TIE",x+p.X,p.Y,x+q.X,q.Y);}
            foreach(var p in b.C.Points){C(b.Name+"_BAR",x+p.X,p.Y,p.D);L(b.Name+"_VERT",x+p.X,elevation,x+p.X,elevation+g.Height);}
            foreach(double z in b.C.Levels)L(b.Name+"_HOOP_LEVEL",x+inset,elevation+z,x+d.Width-inset,elevation+z);
            double seam=b.Name=="LEFT"?g.Left:g.Length-g.Right;L("BOUNDARY_LIMIT",seam,0,seam,g.Thickness);L("BOUNDARY_LIMIT",seam,elevation,seam,elevation+g.Height);
        }
        foreach(var bar in r.WebBars)
        {
            string side=bar.Y<g.Thickness/2?"NEAR":"FAR";
            if(bar.Role=="Vertical"){C("WEB_V_"+side,bar.X,bar.Y,bar.Dia);L("WEB_V_"+side,bar.X,elevation+bar.Z,bar.X2,elevation+bar.Z2);}
            else L("WEB_H_"+side,bar.X,elevation+bar.Z,bar.X2,elevation+bar.Z2);
        }
        foreach(var bar in r.WebBars.Where(b=>b.Role=="Horizontal").GroupBy(b=>b.Y).Select(b=>b.First()))L("WEB_H_PROJECTED",bar.X,bar.Y,bar.X2,bar.Y2);
        // Geometric dimension witnesses (mm) outside actual wall section and elevation.
        void DimH(double a,double b,double y){L("DIM",a,y,b,y);L("DIM",a,y-12,a,y+12);L("DIM",b,y-12,b,y+12);}
        void DimV(double a,double b,double x){L("DIM",x,a,x,b);L("DIM",x-12,a,x+12,a);L("DIM",x-12,b,x+12,b);}
        DimH(0,g.Length,-80);DimH(0,g.Left,g.Thickness+60);DimH(g.Left,g.Length-g.Right,g.Thickness+60);DimH(g.Length-g.Right,g.Length,g.Thickness+60);
        DimV(0,g.Thickness,-65);DimV(elevation,elevation+g.Height,g.Length+65);
        return lines.ToArray();
    }
    internal sealed record Note(double X,double Y,string Text);
    public static Note[] Dimensions(Result r)
    {
        var g=r.Geometry;double h=g.Thickness+Math.Max(300,g.Thickness);
        return [new(g.Length/2,-115,N(g.Length)+" mm"),new(g.Left/2,g.Thickness+83,N(g.Left)),new((g.Left+g.Length-g.Right)/2,g.Thickness+83,N(g.Length-g.Left-g.Right)),new(g.Length-g.Right/2,g.Thickness+83,N(g.Right)),
            new(-80,g.Thickness/2,N(g.Thickness)),new(g.Length+85,h+g.Height/2,N(g.Height))];
    }
    private static string N(double d)=>d.ToString("G17",CultureInfo.InvariantCulture);
    private static string H(string s)=>WebUtility.HtmlEncode(s);
    public static string Svg(Result r)
    {
        var g=r.Geometry;double pad=260,height=g.Height+g.Thickness+Math.Max(300,g.Thickness);
        var b=new StringBuilder($"<svg xmlns='http://www.w3.org/2000/svg' viewBox='{N(-pad)} {N(-pad)} {N(g.Length+2*pad)} {N(height+2*pad)}'><title>{H(g.Mark)} section / elevation — NOT FOR CONSTRUCTION</title><g transform='translate(0 {N(height)}) scale(1 -1)'>");
        foreach(var l in Drawing(r)){string color=l.Layer.StartsWith("LEFT")?"#96422b":l.Layer.StartsWith("RIGHT")?"#71559b":l.Layer.StartsWith("WEB")?"#237a98":"#374851";string dash=l.Layer.EndsWith("FAR")?" stroke-dasharray='12 8'":"";
            if(l.Circle)b.Append($"<circle data-role='{l.Layer}' cx='{N(l.X)}' cy='{N(l.Y)}' r='{N(l.Radius)}' fill='{color}'/>");
            else b.Append($"<line data-role='{l.Layer}' x1='{N(l.X)}' y1='{N(l.Y)}' x2='{N(l.X2)}' y2='{N(l.Y2)}' stroke='{color}' vector-effect='non-scaling-stroke'{dash}/>");}
        b.Append("</g>");foreach(var note in Dimensions(r))b.Append($"<text data-role='dimension' x='{N(note.X)}' y='{N(height-note.Y)}' font-size='27' text-anchor='middle'>{H(note.Text)}</text>");
        return b.Append($"<text x='0' y='{N(-60)}' font-size='38'>{H(g.Mark)} — NOT FOR CONSTRUCTION</text><text x='0' y='{N(height-g.Thickness-45)}' font-size='30'>Section: left / web / right; elevation above; coincident projections overlap</text></svg>").ToString();
    }
    public static string Dxf(Result r)
    {
        var b=new StringBuilder();void P(int c,object v)=>b.Append(FormattableString.Invariant($"{c}\n{v}\n"));
        P(0,"SECTION");P(2,"HEADER");P(9,"$ACADVER");P(1,"AC1021");P(9,"$INSUNITS");P(70,4);P(0,"ENDSEC");P(0,"SECTION");P(2,"ENTITIES");
        foreach(var l in Drawing(r)){P(0,l.Circle?"CIRCLE":"LINE");P(8,l.Layer);P(10,l.X);P(20,l.Y);P(30,0);if(l.Circle)P(40,l.Radius);else{P(11,l.X2);P(21,l.Y2);P(31,0);}}
        foreach(var note in Dimensions(r)){P(0,"TEXT");P(8,"DIM_NOTE");P(10,note.X);P(20,note.Y);P(30,0);P(40,25);P(1,note.Text);}
        P(0,"TEXT");P(8,"NOTE");P(10,0);P(20,-180);P(30,0);P(40,25);P(1,r.Geometry.Mark+" - NOT FOR CONSTRUCTION - geometry only; web anchorage held");P(0,"ENDSEC");P(0,"EOF");return b.ToString();
    }
    public static string Html(Result r)
    {
        var b=new StringBuilder("<!doctype html><html><meta charset='utf-8'><title>Wall review</title><style>svg{width:100%;max-height:900px}table{border-collapse:collapse;width:100%}td,th{border:1px solid #aab;padding:4px}</style><h1>Two-boundary wall and web — NOT FOR CONSTRUCTION</h1>");
        b.Append(Svg(r));using var writer=new StringWriter(b,CultureInfo.InvariantCulture);foreach(var table in new[]{r.Schedule,r.Basis})ScheduleExport.WriteReportTable(writer,table.TableName,ScheduleExport.Rows(table),"Reviewed geometry / cut quantities only.");return b.Append("</html>").ToString();
    }
}
