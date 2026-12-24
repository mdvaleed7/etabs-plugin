using System.IO;
using System.Text.Json;
using CSiNET8PluginExample1;
using M=CSiNET8PluginExample1.MeshDesignerEngine;
internal static class NativeMeshRosterChecks
{
    static void Need(bool x,string why){if(!x)throw new Exception(why);}
    static void Reject(Action run,string why){try{run();}catch(InvalidDataException){return;}throw new Exception("Expected fail-closed: "+why);}
    static JsonElement[] Read(string file)=>File.ReadLines(Path.Combine(AppContext.BaseDirectory,"MeshWitness",file)).Where(s=>s.TrimStart().StartsWith("{")).Select(s=>{
        using var d=JsonDocument.Parse(s);return d.RootElement.Clone();}).ToArray();
    static string S(JsonElement e,string key)=>e.GetProperty(key).GetString()!;
    static string[] Strs(JsonElement e)=>e.EnumerateArray().Select(x=>x.GetString()!).ToArray();
    static int Int(JsonElement e,string key)=>e.GetProperty(key).GetInt32();
    static JsonElement Source(JsonElement[] all,string source)=>all.Single(e=>e.TryGetProperty("source",out var p)&&p.GetString()==source);
    internal static void Run()
    {
        var raw=Read("ETABS24_ZERO_COUNT_RAW_WITNESS.jsonl");
        var source=Read("ETABS24_ZERO_COUNT_SOURCE_WITNESS.jsonl");
        var metadata=Source(raw,"Metadata");var display=Source(raw,"Display");var global=Source(raw,"AreaElm.GetNameList");
        Need(Int(metadata,"meta")==0&&Int(metadata,"v")==1&&Strs(metadata.GetProperty("fk")).SequenceEqual(NativeMeshRoster.Fields)&&
             metadata.GetProperty("imp").EnumerateArray().All(x=>!x.GetBoolean()),"Archived mapping metadata.");
        Need(Int(global,"rc")==0&&Int(global,"ne")==5968&&Int(global,"length")==5968&&
             Int(display,"tr")==0&&Int(display,"nr")==5968&&Int(display,"length")==5968*9,"Recorded native global count/table shape.");
        // The archived global roster contains a sample and complete counts, NOT all global IDs or all rows.
        // Replay the actual selected 17 rows and typed coordinates; exercise full-global rejection with a constructed small complete roster separately.
        var allRows=new List<string[]>();var selections=new List<(M.Shell Shell,string[] Names,string[][] Rows)>();
        foreach(var id in new[]{"S_01_00_00","W_01_BackstayPerimeterWall_000"}){
            var shell=JsonSerializer.Deserialize<M.Shell>(source.Single(e=>S(e,"selected")==id).GetProperty("Shell").GetRawText())!;
            var get=raw.Single(e=>e.TryGetProperty("source",out var k)&&k.GetString()=="AreaObj.GetElm"&&S(e,"id")==id);
            Need(Int(get,"rc")==0&&Int(get,"count")==0,"Witnessed zero-count success.");
            var ids=Strs(get.GetProperty("names"));Need(Int(get,"length")==ids.Length,"Archived names complete.");
            var t=raw.Single(e=>e.TryGetProperty("source",out var p)&&p.GetString()=="TableScoped"&&S(e,"id")==id);
            var rows=t.GetProperty("rows").EnumerateArray().Select(Strs).ToArray();
            Need(Int(t,"count")==rows.Length,"Archived selected mapping complete.");
            var verified=NativeMeshRoster.VerifyTarget(shell,ids,rows);allRows.AddRange(rows);selections.Add((shell,ids,rows));
            var el=raw.Where(e=>e.TryGetProperty("source",out var k)&&k.GetString()=="TypedElement"&&S(e,"obj")==id).Select(e=>{
                Need(Int(e,"a")==0&&Int(e,"b")==0&&Int(e,"c")==0,"Typed native calls succeeded");
                string name=S(e,"e"),parent=S(e,"obj"),property=S(e,"prop");var corners=Strs(e.GetProperty("pn"));
                Need(Int(e,"no")==corners.Length,"Typed native corner roster shape");NativeMeshRoster.VerifyTyped(verified,name,parent,property,shell,corners);
                var pts=e.GetProperty("coords").EnumerateArray().Select(c=>{
                    Need(Int(c,"r")==0,"Point coordinate read succeeded");
                    return new M.Point(S(c,"pt"),new(c.GetProperty("x").GetDouble(),c.GetProperty("y").GetDouble(),c.GetProperty("z").GetDouble()));
                }).ToArray();
                Need(pts.Select(p=>p.Id).SequenceEqual(corners),"Point coordinate order and identity match.");
                return new M.Element(name,parent,property,pts);
            }).ToArray();
            Need(el.Select(e=>e.Id).ToHashSet().SetEquals(ids),"All actual native selected elements present.");
            var c=new M.Capture(new(@"C:\QA\MESH_NOT_FOR_CONSTRUCTION.EDB",new string('A',64),"24.0.0","kN_m_C",true),
                new(shell,shell.Boundary,[],el,[],"archived native selected element replay"),"offline");
            var preview=M.Plan(c,new(1,.005,50,4096,[],[],[],[]));
            bool floor=id.StartsWith("S_",StringComparison.Ordinal);double area=floor?16:12.8;
            Need(preview.Native is not null&&Math.Abs(preview.Native.AreaM2-area)<1e-9&&preview.Native.Elements==(floor?16:1)&&
                 preview.Native.Nodes==(floor?25:4)&&preview.Native.Status.StartsWith("NATIVE_AREA_MATCH_ONLY"),"Exact archived native element geometry.");
            Need(preview.Plan.Cells.Count==16,"Geometric preview count retained.");
        }
        Need(allRows.Count==17,"All observed target rows present.");
        var names=allRows.Select(r=>r[1]).ToArray();var flattened=allRows.SelectMany(r=>r).ToArray();
        var a=selections[0];var fields=NativeMeshRoster.Fields;bool[] nonimportable=new bool[fields.Length];
        NativeMeshRoster.Resolution Resolve(int reported,string[] rawNames,int globalCount,string[] globalNames,int tableVersion,string[] keys,bool[] imports,int count,string[] values)=>
            NativeMeshRoster.ResolveZero(a.Shell,reported,rawNames,globalCount,globalNames,1,fields,imports,tableVersion,keys,count,values);
        Need(Resolve(0,a.Names,17,names,1,fields,nonimportable,17,flattened).Ids.Length==16,"Constructed complete-global corroboration.");
        Reject(()=>Resolve(1,a.Names,17,names,1,fields,nonimportable,17,flattened),"nonzero declared mismatch");
        Reject(()=>Resolve(0,a.Names,18,names,1,fields,nonimportable,17,flattened),"partial global roster");
        Reject(()=>Resolve(0,a.Names,17,names,2,fields,nonimportable,17,flattened),"display schema version");
        Reject(()=>Resolve(0,a.Names,17,names,1,fields.Reverse().ToArray(),nonimportable,17,flattened),"display field order");
        Reject(()=>Resolve(0,a.Names,17,names,1,fields,Enumerable.Repeat(true,9).ToArray(),17,flattened),"unexpected importable fields");
        var bad=flattened.ToArray();bad[9+1]=bad[1];Reject(()=>Resolve(0,a.Names,17,names,1,fields,nonimportable,17,bad),"duplicate mapping row identity");
        bad=flattened.ToArray();bad[0]="OtherStory";Reject(()=>Resolve(0,a.Names,17,names,1,fields,nonimportable,17,bad),"wrong physical source story");
        Reject(()=>Resolve(0,a.Names.Skip(1).ToArray(),17,names,1,fields,nonimportable,17,flattened),"partial GetElm names");
        var resolved=NativeMeshRoster.VerifyTarget(a.Shell,a.Names,a.Rows);var eid=resolved.Ids[0];var corners=resolved.Corners[eid];
        Reject(()=>NativeMeshRoster.VerifyTyped(resolved,eid,a.Shell.Id,"OTHER",a.Shell,corners),"typed property mismatch");
        Reject(()=>NativeMeshRoster.VerifyTyped(resolved,eid,a.Shell.Id,a.Shell.Property,a.Shell,corners.Reverse().ToArray()),"typed corner order mismatch");
        Console.WriteLine("Archived zero-count 17 native elements / floor 16 m2, wall 12.8 m2; full-global guards exercised on constructed 17-row roster only.");
    }
}
