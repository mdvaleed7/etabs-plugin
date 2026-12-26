using System.Data;
using static CSiNET8PluginExample1.NamedMassPlanning;
internal static class NamedMassChecks
{
    internal static void Run()
    {
        int n=0;void Need(bool b,string msg){if(!b)throw new Exception(msg);n++;}
        void Reject(Action a){try{a();}catch(InvalidDataException){n++;return;}throw new Exception("Expected mass rejection");}
        var patterns=new Dictionary<string,double>{{"DEAD",1},{"SDL",0},{"LIVE",0}};
        DataTable Fixture()
        {
            var t=new DataTable();
            foreach(var c in new[]{"ETABS table","Name","Default","ElementMass","AddedMass","FromLoads","LoadPattern","Multiplier"})t.Columns.Add(c);
            t.Rows.Add("Mass Source Definitions","M1","Yes","No","Yes","Yes","DEAD","1");
            t.Rows.Add("Mass Source Definitions","M1","","","","","LIVE","0.25");
            t.Rows.Add("Mass Source Definitions","M2","No","Yes","Yes","Yes","SDL","1");return t;
        }
        var d=Read(Fixture(),patterns);
        Need(d.Length==2&&d[0].Default&&!d[1].Default&&d[0].Terms.Length==2&&d[0].Terms[1].Factor==.25,"Explicit named sources, flags and factors");
        var clone=d[1] with{Name="M3",Default=true,Evidence="review",Terms=ParseTerms("SDL=0.8; LIVE=0.25",patterns)};
        var proposed=Plan(d,"M2",clone,true);
        Need(proposed.After.Length==3&&proposed.After.Single(x=>x.Default).Name=="M3"&&d[0].Default,"Explicit default switch and original roster immutable");
        Need(Plan(d,"M1",d[0] with{Terms=ParseTerms("DEAD=1;LIVE=0.5",patterns)},false).After.Single(x=>x.Name=="M1").Terms[1].Factor==.5,"Edit exact source");
        Reject(()=>Plan(d,"M2",clone with{Name="M1"},true));
        Reject(()=>Plan(d,"M1",d[0] with{Default=false},false));
        Reject(()=>Plan(d,"M2",clone with{Terms=ParseTerms("DEAD=1",patterns)},true));
        Reject(()=>Plan(d,"M2",clone with{Terms=ParseTerms("SDL=1;SDL=0.2",patterns)},true));
        Reject(()=>ParseTerms("UNKNOWN=1",patterns));
        Reject(()=>Plan(d,"M2",clone with{Terms=ParseTerms("SDL=-1",patterns)},true));
        var blank=Fixture();blank.Rows[1]["Name"]="";Reject(()=>Read(blank,patterns));
        var missing=Fixture();missing.Columns.Remove("AddedMass");Reject(()=>Read(missing,patterns));
        var doubleDefault=Fixture();doubleDefault.Rows[2]["Default"]="Yes";Reject(()=>Read(doubleDefault,patterns));
        var conflicting=Fixture();conflicting.Rows[1]["ElementMass"]="Yes";Reject(()=>Read(conflicting,patterns));
        Need(Digest(d[0])==Digest(d[0] with{Terms=d[0].Terms.Reverse().ToArray()})&&Digest(d[0])!=Digest(d[0] with{Default=false}),"Canonical term ordering with default identity frozen");
        var overlap=d[0] with{Elements=true};Need(Review(overlap,false).Contains("NOT CHECKED"),"Observed duplicate self-mass risk explicit");
        Console.WriteLine($"PASS {n} fresh named mass-source planning checks.");
    }
}
