using CSiNET8PluginExample1;
using static CSiNET8PluginExample1.GroupedActionImport;
using static CSiNET8PluginExample1.GroupedConfinementReview;
internal static class GroupedActionImportChecks
{
    private sealed class Port(Observation first,Observation? second=null):IReadPort
    {
        internal int Reads;
        public Observation Read(Target[] targets,Mapping[] map,string[] cases)=>++Reads==1?first:second??first;
    }
    internal static void Run()
    {
        int n=0;void Need(bool x,string s){if(!x)throw new Exception(s);n++;}
        void Reject(System.Action a){try{a();throw new Exception("Expected exact action hold");}catch(InvalidDataException){n++;}}
        Target[] t=[new("C1","L1","Column",500,600,"G1"),new("C2","L1","Column",500,600,"G2"),new("W1","L1","WallPier",3000,300,"W")];
        Mapping[] m=[new("C1","F1",["frame:F1"],"Reviewed C1 map"),new("C2","F2",["frame:F2"],"Reviewed reversed axes"),new("W1","PierA",["area:A","area:B"],"Reviewed exact whole-pier map")];
        Entity[] e=[new("C1","F1","L1","Column",["frame:F1"],500,600,3000,true,[0,1,0,0,0,1,1,0,0],"F1 actual"),
            new("C2","F2","L1","Column",["frame:F2"],500,600,3000,false,[0,1,0,0,0,-1,-1,0,0],"F2 native reversed"),
            new("W1","PierA","L1","WallPier",["area:A","area:B"],3000,300,0,true,[30],"Exact pier angle and areas")];
        var cases=new[]{new CaseState("ULS1",true,true,true),new CaseState("ULS2",true,true,true)};
        Key[] keys=cases.SelectMany(c=>new[]{"Bottom","Top"}.Select(st=>new Key(c.Name,"Single Value/0",st))).ToArray();
        var rows=e.SelectMany((x,i)=>keys.Select((k,j)=>
        {
            bool bottom=k.Station=="Bottom";double? station=x.Kind=="Column"?(bottom==x.IAtBottom?0:3000):null;
            return new Raw(x.Member,x.NativeId,k.Case,"Single Value",0,k.Station,station,x.Kind=="Column"?"E"+i:"PierForce single static",-(100+i*10+j),20+i+j,-30-j,40,-50-i,60+j);
        })).ToArray();
        var src=new Observation("Exact saved source",new string('A',64),true,cases,e,rows);
        var p=new Port(src);var r=ReadVerified(p,t,m,keys,true);
        Need(p.Reads==2&&r.Actions.Length==12&&r.Keys.Length==4,"Repeated exact source, two cases × two physical stations × three members");
        var reversed=r.Actions.Single(a=>a.Member=="C2"&&a.Key.Case=="ULS1"&&a.Key.Station=="Bottom");
        Need(reversed.P==-110&&reversed.V2==21&&reversed.V3==-30&&reversed.Basis.Contains("\"NativeLocation\":\"J\"")&&reversed.Basis.Contains("\"StationMm\":3000"),"Reversed native J maps physical Bottom without sign change, full original vector");
        var wall=r.Actions.Single(a=>a.Member=="W1"&&a.Key.Case=="ULS2"&&a.Key.Station=="Top");
        Need(wall.P==-123&&wall.M3==63&&wall.Basis.Contains("area:A")&&wall.Basis.Contains("PierForce single static"),"Exact physical pier source, original concurrent action values");
        Need(KeysTsv(r).Split(Environment.NewLine).Length==4&&ActionsTsv(r).Split(Environment.NewLine).All(s=>s.Split('\t').Length==11)&&r.Actions.All(a=>a.Basis.Contains(r.Digest)), "Existing grouped action input schema and immutable provenance digest");
        Reject(()=>ReadVerified(new Port(src),t,m,keys,false));
        Reject(()=>ReadVerified(new Port(src with{Locked=false}),t,m,keys,true));
        Reject(()=>ReadVerified(new Port(src with{Cases=[cases[0] with{Selected=false},cases[1]]}),t,m,keys,true));
        Reject(()=>ReadVerified(new Port(src with{Cases=[cases[0] with{LinearStatic=false},cases[1]]}),t,m,keys,true));
        Reject(()=>ReadVerified(new Port(src with{Cases=[cases[0] with{Finished=false},cases[1]]}),t,m,keys,true));
        Reject(()=>ReadVerified(new Port(src),t,m,[keys[0] with{Step="Max"}],true));
        Reject(()=>ReadVerified(new Port(src with{Rows=rows.Skip(1).ToArray()}),t,m,keys,true));
        Reject(()=>ReadVerified(new Port(src with{Rows=[..rows,rows[0]]}),t,m,keys,true));
        Reject(()=>ReadVerified(new Port(src with{Rows=[rows[0] with{Step=1},..rows.Skip(1)]}),t,m,keys,true));
        Reject(()=>ReadVerified(new Port(src,src with{Rows=[rows[0] with{P=999},..rows.Skip(1)]}),t,m,keys,true));
        Reject(()=>ReadVerified(new Port(src with{Entities=[e[0] with{Width=510},..e.Skip(1)]}),t,m,keys,true));
        Reject(()=>ReadVerified(new Port(src with{Entities=[e[0] with{Story="Other"},..e.Skip(1)]}),t,m,keys,true));
        Reject(()=>ReadVerified(new Port(src),[t[0],t[1] with{GroupSignature="G1"},t[2]],m,keys,true));
        Reject(()=>ReadVerified(new Port(src),t,[m[0],m[1],m[2] with{PhysicalIds=["area:A"]}],keys,true));
        Reject(()=>ReadVerified(new Port(src with{Entities=[e[0],e[1] with{PhysicalIds=["frame:F1"]},e[2]]}),t,[m[0],m[1] with{PhysicalIds=["frame:F1"]},m[2]],keys,true));
        Reject(()=>ValidateGroupAxes([t[0],t[1] with{GroupSignature="G1"},t[2]],r.Source.Entities));
        Reject(()=>ValidateGroupAxes([t[0] with{Width=550},t[1],t[2]],r.Source.Entities));
        Console.WriteLine($"PASS {n} new exact grouped native action import read-only contract checks.");
    }
}
