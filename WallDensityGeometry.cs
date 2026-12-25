using System.Windows;
using System.Windows.Media;
using Point = System.Windows.Point;
using Wall = CSiNET8PluginExample1.SeismicReviewEngine.Wall;

namespace CSiNET8PluginExample1;

internal static class WallDensityGeometry
{
    private const double Tolerance=1e-7;
    private static Geometry Combine(Geometry a,Geometry b,GeometryCombineMode mode)=>
        Geometry.Combine(a,b,mode,null,Tolerance,ToleranceType.Absolute);
    private static double Area(Geometry g)=>g.GetArea(Tolerance,ToleranceType.Absolute);

    private static Geometry Polygon((double X,double Y)[] points)
    {
        if(points.Length<3||points.Any(p=>!double.IsFinite(p.X)||!double.IsFinite(p.Y)))
            throw new InvalidDataException("Invalid plan polygon.");
        var g=new StreamGeometry{FillRule=FillRule.EvenOdd};
        using(var c=g.Open())
        {
            c.BeginFigure(new Point(points[0].X,points[0].Y),true,true);
            c.PolyLineTo(points.Skip(1).Select(p=>new Point(p.X,p.Y)).ToArray(),true,false);
        }
        g.Freeze();if(Area(g)<=Tolerance*Tolerance)throw new InvalidDataException("Degenerate plan polygon.");
        return g;
    }

    internal static double FloorArea(IEnumerable<((double X,double Y)[] Points,bool Opening)> polygons)
    {
        var all=polygons.ToArray();if(all.Length==0)return 0;
        if(all[0].Points.Length==0)throw new InvalidDataException("Empty plan polygon.");
        var origin=all[0].Points[0];
        var solids=new List<Geometry>();var holes=new List<Geometry>();
        foreach(var p in all)(p.Opening?holes:solids).Add(Polygon(p.Points.Select(q=>(q.X-origin.X,q.Y-origin.Y)).ToArray()));
        static Geometry Union(List<Geometry> parts)=>parts.Aggregate((Geometry)Geometry.Empty,(a,b)=>Combine(a,b,GeometryCombineMode.Union));
        return solids.Count==0?0:Area(Combine(Union(solids),Union(holes),GeometryCombineMode.Exclude));
    }

    internal static double[] OwnedAreas(Wall[] walls)
    {
        if(walls.Length==0)return [];
        double ox=walls[0].StartX,oy=walls[0].StartY;
        var shapes=walls.Select(w=>
        {
            double len=w.Length;if(!double.IsFinite(len)||len<=0||!double.IsFinite(w.Thickness)||w.Thickness<=0)
                throw new InvalidDataException("Invalid wall footprint.");
            double x=w.StartX-ox,y=w.StartY-oy,dx=-w.Dy/len*w.Thickness/2,dy=w.Dx/len*w.Thickness/2;
            return Polygon([(x+dx,y+dy),(x+w.Dx+dx,y+w.Dy+dy),(x+w.Dx-dx,y+w.Dy-dy),(x-dx,y-dy)]);
        }).ToArray();
        var owned=shapes.Select(Area).ToArray();
        for(int i=0;i<shapes.Length;i++)
        {
            var overlaps=new List<Geometry>();
            for(int j=0;j<i;j++)
            {
                if(!shapes[i].Bounds.IntersectsWith(shapes[j].Bounds))continue;
                var overlap=Combine(shapes[i],shapes[j],GeometryCombineMode.Intersect);double area=Area(overlap);
                if(area<=Tolerance*Tolerance)continue;
                if(overlaps.Any(p=>Area(Combine(p,overlap,GeometryCombineMode.Intersect))>Tolerance*Tolerance))
                    throw new InvalidDataException("Three or more wall footprints overlap. Review ownership manually.");
                overlaps.Add(overlap);owned[i]-=area/2;owned[j]-=area/2;
            }
        }
        // ponytail: split two-wall intersections equally; hold triple overlaps for an engineer.
        return owned;
    }
}
