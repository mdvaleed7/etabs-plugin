using CSiNET8PluginExample1;
using P=CSiNET8PluginExample1.GeometricTopologyAnalyzer.Point;
internal static class SecondaryBeamChecks
{
    static P A(string id,double x,double y,double z=3)=>new(id,x,y,z);
    static void Check(bool ok,string why){if(!ok)throw new Exception(why);}
    static void Reject(Action action){try{action();}catch(InvalidDataException){return;}throw new Exception("Expected rejected duplicate or malformed geometry.");}
    internal static void Run()
    {
        // Exact physical roof connectivity from saved disposable ULS text snapshot
        // SHA C2CCC4E82295A0BE4A50F1017D046BC10CE9CB32B2E10A872AA6BCF37A043B64.
        P a=A("1",0,0),b=A("2",3,0),c=A("3",3,7),d=A("4",0,7);
        (string Name,P I,P J)[] qa=[("B1",a,b),("B2",b,c),("B3",d,c),("B4",a,d)];
        Check(GeometricTopologyAnalyzer.SecondaryEnds(qa,new HashSet<string>{"1","2","3","4"}).Count==0,"Exact QA all four direct column-column beams primary; none secondary");
        P i=A("I",0,0),j=A("J",0,4),l=A("L",-3,0),r=A("R",3,0),t=A("T",-3,4),u=A("U",3,4),mid=A("Q",-1,0);
        // One supporting primary deliberately split again between anchor and secondary.
        (string Name,P I,P J)[] positive=[("L1",l,mid),("L2",mid,i),("R1",i,r),("L3",t,j),("R2",j,u),("Secondary",i,j)];
        var anchors=new HashSet<string>{"L","R","T","U"};
        var expected=new HashSet<(string,string)>{("Secondary","I"),("Secondary","J")};
        Check(GeometricTopologyAnalyzer.SecondaryEnds(positive,anchors).SetEquals(expected),"Only whole secondary on both anchored primary lines");
        Check(GeometricTopologyAnalyzer.SecondaryEnds(positive,new HashSet<string>{"L","R","T"}).Count==0,"Missing one primary anchor held");
        Check(GeometricTopologyAnalyzer.SecondaryEnds(positive,new HashSet<string>{"L","R","T","U","J"}).SetEquals([("Secondary","I")]),"Mixed beam-column support: only applicable I end");
        Check(GeometricTopologyAnalyzer.SecondaryEnds(positive,anchors,new HashSet<string>{"J"}).Count==0,"Wall/upper-column-only/transfer/restraint ambiguity held");
        Check(GeometricTopologyAnalyzer.SecondaryEnds(positive,anchors,new HashSet<string>{"Q"}).Count==0,"Uncertain split support path held");
        var disconnected=positive.Select(q=>q.Name=="R2" ? (q.Name,A("J-DISCONNECTED",0,4),q.J):q).ToArray();
        Check(GeometricTopologyAnalyzer.SecondaryEnds(disconnected,anchors).Count==0,"Coincident disconnected joint not treated as support");
        var crossing=positive.Where(q=>q.Name!="L3"&&q.Name!="R2").Append(("Cross",t,u)).ToArray();
        Check(GeometricTopologyAnalyzer.SecondaryEnds(crossing,anchors).Count==0,"Geometric crossing without shared joint not support");
        var continuation=positive.Append(("Through",j,A("V",0,6))).ToArray();
        Check(GeometricTopologyAnalyzer.SecondaryEnds(continuation,anchors).Count==0,"Collinear continuation of candidate is ambiguous primary/transfer");
        var sloped=positive.Select(q=>q.Name=="Secondary"?(q.Name,q.I,A("J",0,4,3.1)):q).ToArray();
        Reject(()=>GeometricTopologyAnalyzer.SecondaryEnds(sloped,anchors)); // contradictory shared joint
        Reject(()=>GeometricTopologyAnalyzer.SecondaryEnds(positive.Append(("Copy",i,j)),anchors));
        Reject(()=>GeometricTopologyAnalyzer.SecondaryEnds(positive.Append(("Secondary",l,r)),anchors));
        var other=positive.Select(q=>("Upper-"+q.Name,A("Upper-"+q.I.Id,q.I.X,q.I.Y,6),A("Upper-"+q.J.Id,q.J.X,q.J.Y,6))).ToArray();
        Check(GeometricTopologyAnalyzer.SecondaryEnds(positive.Concat(other),anchors).SetEquals(expected),"No borrowing supports across storeys");
        Check(GeometricTopologyAnalyzer.SecondaryEnds(qa, new HashSet<string>()).Count==0,"Unanchored orthogonal ring cannot be presumed primary-secondary");
        Check(qa.All(q=>!GeometricTopologyAnalyzer.IsCandidate(new HashSet<(string,string)>(),q.Name)),"Candidate-only filter displays zero exact primary beams");
        Check(positive.Where(p=>GeometricTopologyAnalyzer.IsCandidate(expected,p.Name)).Select(p=>p.Name).SequenceEqual(new[]{"Secondary"})&&
            GeometricTopologyAnalyzer.IsCandidate(new HashSet<(string,string)>{("Secondary","I")},"Secondary"),"Candidate-only grid accepts single valid I/J end");
        // Mixed reversed local I/J and opposite direct wall/column terminal.
        var reversed=positive.Select(p=>p.Name=="Secondary"?(p.Name,p.J,p.I):p).ToArray();
        Check(GeometricTopologyAnalyzer.SecondaryEnds(reversed,new HashSet<string>{"L","R","T","U","J"}).SetEquals([("Secondary","J")]),"Reversed local I/J maps only applicable J end");
        Check(GeometricTopologyAnalyzer.SecondaryEnds(positive,anchors,null,new HashSet<string>{"J"}).SetEquals([("Secondary","I")]),"Direct wall terminal may preserve opposite beam-supported candidate only");
        var split=positive.Where(q=>q.Name!="Secondary").Append(("S1",i,A("K",0,2))).Append(("S2",A("K",0,2),j));
        Check(GeometricTopologyAnalyzer.SecondaryEnds(split,anchors).SetEquals([("S1","I"),("S2","J")]),"Continuous member split: only physical line terminal ends, not internal joint");
        var reasons=GeometricTopologyAnalyzer.SecondaryEvidence(positive,anchors);
        Check(reasons[("Secondary","I")].Joint=="I"&&new HashSet<string>{reasons[("Secondary","I")].AnchorA,reasons[("Secondary","I")].AnchorB}.SetEquals(["L","R"]),"Exact end joint and traced primary anchors");
        Console.WriteLine("PASS 20 per-end secondary candidate, saved QA, positive and adverse topology, candidate-view and reason guards.");
    }
}