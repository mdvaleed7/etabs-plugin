using M=CSiNET8PluginExample1.MeshDesignerEngine;
namespace CSiNET8PluginExample1;
/// <summary>ETABS24 zero-count GetElm workaround, permitted only with independent exact full mapping and typed readback.</summary>
internal static class NativeMeshRoster
{
    internal const string TableKey="Objects and Elements - Areas";
    internal static readonly string[] Fields=["Story","ElmName","ObjType","ObjLabel","ObjName","ElmJt1","ElmJt2","ElmJt3","ElmJt4"];
    internal sealed record Resolution(string[] Ids,IReadOnlyDictionary<string,string[]> Corners);
    private static void Need(bool x,string why){if(!x)throw new InvalidDataException(why);}
    internal static bool Names(string[]? ids,int count,int cap)=>ids is not null&&count>=0&&count<=cap&&ids.Length==count&&
        ids.All(n=>!string.IsNullOrWhiteSpace(n))&&ids.Distinct(StringComparer.Ordinal).Count()==count;

    internal static Resolution ResolveZero(M.Shell shell,int reportedCount,string[] rawNames,
        int globalCount,string[] globalNames,int metadataVersion,string[] metadataFields,bool[] importable,
        int displayVersion,string[] displayFields,int records,string[] data)
    {
        Need(reportedCount==0&&rawNames is {Length:>0}&&Names(rawNames,rawNames.Length,4096),
            "Only witnessed zero-count/nonempty exact GetElm output is eligible.");
        Need(metadataVersion==1&&displayVersion==1&&Fields.SequenceEqual(metadataFields,StringComparer.Ordinal)&&
             Fields.SequenceEqual(displayFields,StringComparer.Ordinal)&&importable.Length==Fields.Length&&importable.All(x=>!x),
            "Independent native element mapping schema/version/importability mismatch.");
        Need(globalCount>0&&Names(globalNames,globalCount,50000)&&records==globalCount&&data.LongLength==(long)records*Fields.Length,
            "Independent native global roster/table incomplete.");
        var global=new HashSet<string>(globalNames,StringComparer.Ordinal);var seen=new HashSet<string>(StringComparer.Ordinal);
        var target=new List<string[]>();
        for(int i=0;i<records;i++){
            int offset=i*Fields.Length;string element=data[offset+1],source=data[offset+4];
            Need(!string.IsNullOrWhiteSpace(element)&&global.Contains(element)&&seen.Add(element)&&!string.IsNullOrWhiteSpace(source),
                "Independent table has unknown/duplicate element or unidentified source object.");
            if(source==shell.Id)target.Add(data.Skip(offset).Take(Fields.Length).ToArray());
        }
        Need(seen.SetEquals(global),"Independent mapping does not cover native global roster.");
        return VerifyTarget(shell,rawNames,target);
    }

    // This selected-scope verifier is separately replayed against the exact archived native floor/wall rows.
    // Production zero-count recovery must FIRST pass ResolveZero's full global schema/coverage gate.
    internal static Resolution VerifyTarget(M.Shell shell,string[] rawNames,IReadOnlyList<string[]> rows)
    {
        Need(rawNames is {Length:>0}&&Names(rawNames,rawNames.Length,4096)&&rows.Count==rawNames.Length,
            "Selected native mapping count differs from raw GetElm identities.");
        var map=new Dictionary<string,string[]>(StringComparer.Ordinal);
        foreach(var r in rows){
            Need(r is {Length:9}&&r[0]==shell.Story&&r[2]==shell.Type&&r[3]==shell.Label&&r[4]==shell.Id&&
                 !string.IsNullOrWhiteSpace(r[1]),"Independent mapping story/label/type/source identity differs.");
            // Witnessed quadrilaterals; allow a triangle only when fourth field is actually blank.
            var pts=string.IsNullOrWhiteSpace(r[8])?r[5..8]:r[5..9];
            Need(Names(pts,pts.Length,4)&&pts.Length is 3 or 4&&map.TryAdd(r[1],pts),
                "Independent mapping has invalid/duplicate corner or element IDs.");
        }
        Need(map.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(rawNames),"Independent target mapping element names differ from raw GetElm.");
        return new(rawNames.Order(StringComparer.Ordinal).ToArray(),map);
    }
    internal static void VerifyTyped(Resolution resolution,string id,string parent,string property,M.Shell shell,string[] corners)
    {
        Need(parent==shell.Id&&property==shell.Property&&resolution.Corners.TryGetValue(id,out var expected)&&
             expected.SequenceEqual(corners,StringComparer.Ordinal),"Typed source/property/ordered connectivity disagrees with independent mapping.");
    }
}
