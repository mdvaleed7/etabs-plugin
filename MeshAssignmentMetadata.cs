using System.Xml.Linq;
namespace CSiNET8PluginExample1;
/// <summary>ETABS 24 installed Table and Field Keys.xml evidence only, not permission to write.</summary>
internal static class MeshAssignmentMetadata
{
    internal sealed record Schema(int Version,string[] Fields);
    internal static readonly IReadOnlyDictionary<string,Schema> Expected=new Dictionary<string,Schema>(StringComparer.Ordinal){
        ["Analysis Options - Automatic Mesh Settings for Floors"]=new(1,["MeshOpt","Localized","MergeJoints","MaxMeshSize"]),
        ["Analysis Options - Automatic Rectangular Mesh Options for Walls"]=new(1,["MaxMeshSize"]),
        ["Area Assignments - Floor Auto Mesh Options"]=new(1,["Story","Label","UniqueName","MeshOption","N1","N2","AtBeams","AtWalls","AtGrids","Submesh","SubmeshSize","Restraints"]),
        ["Area Assignments - Wall Auto Mesh Options"]=new(2,["Story","Label","UniqueName","MeshOption","Nv","Nh","Restraints"])
    };
    internal static bool Match(string key,int version,IReadOnlyList<string> fields)=>
        !Expected.TryGetValue(key,out var s)||(version==s.Version&&fields.SequenceEqual(s.Fields,StringComparer.Ordinal));
    internal static void VerifyInstalledXml(string path)
    {
        // Installed vendor file can contain malformed entities in unrelated tables.
        // Isolate exact table blocks and parse only the four known mesh definitions.
        // This does NOT validate or repair the complete XML file.
        var found=new Dictionary<string,int>(StringComparer.Ordinal);var block=new List<string>();bool inTable=false;
        foreach(string line in File.ReadLines(path)){
            string trim=line.Trim();
            if(trim=="<table>"){
                if(inTable)throw new InvalidDataException("Nested vendor table marker.");
                inTable=true;block.Clear();
            }
            if(!inTable)continue;
            if(block.Count>20000)throw new InvalidDataException("Oversized vendor table block.");
            block.Add(line);
            if(trim!="</table>")continue;
            inTable=false;
            foreach(var (key,expected) in Expected){
                if(!block.Any(x=>x.Trim()=="<tkey>"+key+"</tkey>"))continue;
                var t=XElement.Parse(string.Join(Environment.NewLine,block));
                found[key]=found.GetValueOrDefault(key)+1;
                if(found[key]!=1||(string?)t.Element("tkey")!=key||(int?)t.Element("tversion")!=expected.Version||
                    !t.Elements("field").Select(f=>(string?)f.Element("fkey")??"").SequenceEqual(expected.Fields,StringComparer.Ordinal))
                    throw new InvalidDataException("Installed table schema differs or duplicate: "+key);
            }
        }
        if(inTable||found.Count!=Expected.Count)throw new InvalidDataException("Missing or incomplete installed mesh table block.");
    }
}
