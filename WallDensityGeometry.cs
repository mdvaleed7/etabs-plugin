using Wall = CSiNET8PluginExample1.SeismicReviewEngine.Wall;

namespace CSiNET8PluginExample1;

// Compatibility facade for the recovery checklist. Both paths use the single
// source-linked straight-polygon sweep and independent shoelace closure.
internal static class WallDensityGeometry
{
    internal static double FloorArea(IEnumerable<((double X,double Y)[] Points,bool Opening)> polygons)
    {
        var records=polygons.Select((p,i)=>new FloorAreaGeometry.Polygon("Floor_"+i,p.Opening,
            p.Points.Select(q=>new FloorAreaGeometry.P(q.X,q.Y)).ToArray())).ToArray();
        return records.Length==0?0:FloorAreaGeometry.Floor(records).NetArea;
    }
    internal static double[] OwnedAreas(Wall[] walls)
    {
        var review=FloorAreaGeometry.Walls(walls.Select(w=>new FloorAreaGeometry.Run(w.Name,w.StartX,w.StartY,w.Dx,w.Dy,w.Thickness)).ToArray());
        if(review.MaxOwners>2)throw new InvalidDataException("Three or more wall footprints overlap. Review ownership manually.");
        return review.Rows.Select(r=>r.Owned).ToArray();
    }
}
