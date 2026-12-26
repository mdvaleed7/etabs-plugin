using System.Data;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using CSiNET8PluginExample1;
using static CSiNET8PluginExample1.DetailEngine;
using static CSiNET8PluginExample1.BeamBendingReview;
using static CSiNET8PluginExample1.MixedBeamBbsReview;
using ML=CSiNET8PluginExample1.MultiLayerBeamReview;
internal static class MixedBeamBbsChecks
{
    internal static void Run()
    {
        int n=0;void Need(bool ok,string s){if(!ok)throw new Exception(s);n++;}
        void Reject(Action a){try{a();throw new Exception("Expected mixed BBS hold");}catch(InvalidDataException){n++;}}
        bool Near(double a,double b)=>Math.Abs(a-b)<1e-7;
        Station[] rows=[new(0,1000,300,150),new(1000,900,320,140),new(2000,500,850,210),new(3000,450,800,150),new(4000,600,300,200),new(5000,580,310,100)];
        BeamInput b=new("B1",300,650,5000,rows);var p=new ML.Policy(30,10,20,25,4,[16,20,25],[12,16,20],[new(0,3),new(300,4)],450,450,2,"Reviewed geometry");
        ML.Addition[] adds=[new(0,0,"Review"),new(0,0,"Review"),new(0,0,"Review")];var cage=new ML.Cage([[20,16,20]],[[16,20,16]],[[[12,12]],[],[]],[[],[[16]],[]]);
        Source source=new(b,p,adds,cage,"Model R<&>1");Supports supports=new("C1",400,false,"C2",600,false,50,50,[100,150,75],1,"Reviewed support and tie");
        var roster=MixedBeamBbsReview.Roster(source,supports);var bars=roster.Where(x=>x.Item.Role==Role.Main).ToArray();
        Need(bars.Length==9&&bars.Count(a=>a.Group=="Through")==6&&bars.Count(a=>a.Group=="Extra")==3&&bars.Select(a=>a.Item.Id).Distinct().Count()==9,"Exact individual bar ID/group roster");
        Need(bars.Where(a=>a.Group=="Through"&&a.Item.Dia==16).Count()==3&&bars.Any(a=>a.Layer==2&&a.Item.Dia==12&&a.Y.HasValue),"Mixed diameter actual layer");
        var planes=roster.Where(x=>x.Item.Role==Role.Hoop).SelectMany(x=>x.Stations).ToArray();
        Need(planes.Length==40&&planes.Distinct().Count()==40&&planes.Min()==250&&planes.Max()==4650,"40 independent stations and seam ownership");
        Need(roster.Where(x=>x.Item.Role==Role.Tie).Sum(x=>x.Item.Count)==40,"Separate tie counts");
        Input Main(double x=0,double y=0)=>new(Shape.Straight,x,y,0,0,0,0,0,0,0,0,0,0,0,0,false,"Reviewed tangent");
        Input Hoop(BarItem a)=>new(Shape.HookedHoop,0,0,0,a.Item.W!.Value,a.Item.H!.Value,20,60,135,15,50,135,15,50,0,false,"Reviewed hooks");
        Input Tie()=>new(Shape.HookedTie,0,0,400,0,0,0,0,90,15,50,-90,15,50,0,true,"Independent tie");
        Dictionary<string,Input> Inputs(BarItem[] r)=>r.ToDictionary(a=>a.Item.Id,a=>a.Item.Role==Role.Main?Main():a.Item.Role==Role.Hoop?Hoop(a):Tie());
        var inputs=Inputs(roster);var first=bars.First();inputs[first.Item.Id]=Main(100,100) with{Shape=Shape.OneBend,EndTurn=90,EndRadius=40,EndTail=100};
        var result=MixedBeamBbsReview.Build(source,supports,inputs,7850,true);var c=result.Cuts.Single(x=>x.Item.Id==first.Item.Id);
        Need(Near(c.Geometric,5300+20*Math.PI)&&Near(c.Kg,c.Geometric/1000*7850*Math.PI*.02*.02/4),"Independent mixed bar arc length and mass");
        Need(result.Schedule.Rows.Count==roster.Length+1&&result.Schedule.AsEnumerable().Count(x=>x["Diameter mm"]is int d&&d==12)==2,"Exact individual quantities");
        Need(result.Cuts.Where(a=>a.Item.Role==Role.Hoop).All(a=>a.Parts.Count(z=>z.Kind=="Bend")==6),"Analytic hoop corners/hooks");
        Need(result.Basis.AsEnumerable().Any(r=>r[0].Equals("Z1-HOOP native link stations"))&&MixedBeamBbsReview.Html(result).Contains("Model R&lt;&amp;&gt;1"),"Actual station and source provenance");
        Reject(()=>MixedBeamBbsReview.Build(source,supports,inputs.Where(x=>x.Key!=first.Item.Id).ToDictionary(x=>x.Key,x=>x.Value),7850,true));
        Reject(()=>MixedBeamBbsReview.Build(source,supports,inputs,7850,false));Reject(()=>MixedBeamBbsReview.Roster(source,supports with{FirstOffset=1000}));
        Reject(()=>MixedBeamBbsReview.Roster(source,supports with{IWidth=0}));var beyond=Inputs(roster);beyond[first.Item.Id]=Main(201,0);Reject(()=>MixedBeamBbsReview.Build(source,supports,beyond,7850,true));
        var overlap=source with{Cage=cage with{TopExtra=[[[12,12]],[[12,12]],[]]}};
        var ro=MixedBeamBbsReview.Roster(overlap,supports);var oi=Inputs(ro);var extra=ro.First(x=>x.Item.Id.StartsWith("Z1-T-E"));oi[extra.Item.Id]=Main(0,100);
        Reject(()=>MixedBeamBbsReview.Build(overlap,supports,oi,7850,true));
        var b2=b with{Mark="B2",Reversed=true};var s2=source with{Beam=b2};var su2=supports with{IName="C3",JName="C2"};
        var r2=MixedBeamBbsReview.Build(s2,su2,Inputs(MixedBeamBbsReview.Roster(s2,su2)),7850,true);
        var plan=new BeamDrawingPackage.Plan(source.Reference,"L1",new string('A',64),"kN_m_C","exact",[
            new("B1","NativeB1","Rect","J1","J2",0,0,5000,0,false),new("B2","NativeB2","Rect","J3","J2",10000,0,5000,0,true)]);
        using var ms=new MemoryStream();MixedBeamBbsReview.Package(ms,[result,r2],plan);ms.Position=0;using var zip=new ZipArchive(ms,ZipArchiveMode.Read,true);
        string Read(string path){using var e=zip.GetEntry(path)!.Open();using var sr=new StreamReader(e);return sr.ReadToEnd();}
        Need(zip.GetEntry("group-bbs.xlsx")!=null&&zip.GetEntry("member-02-bbs.xlsx")!=null&&Read("combined-mixed-detail.dxf").Contains("SECTION_EXTRA"),"Group workbook and actual mixed CAD");
        Need(Read("combined-mixed-detail.dxf").Contains("$INSUNITS\n70\n4")&&Read("combined-mixed-detail.dxf").Contains("Z1-T-E")&&Read("manifest.json").Contains("NativeB2"),"mm CAD and native plan");
        using var doc=JsonDocument.Parse(Read("manifest.json"));Need(doc.RootElement.GetProperty("Files").EnumerateArray().All(x=>{using var s=zip.GetEntry(x.GetProperty("Name").GetString()!)!.Open();return Convert.ToHexString(SHA256.HashData(s))==x.GetProperty("Sha256").GetString();}),"Grouped package hash closure");
        Reject(()=>MixedBeamBbsReview.Package(new MemoryStream(),[result,r2],null));
        Reject(()=>MixedBeamBbsReview.Package(new MemoryStream(),[result,r2],plan,true));
        var straight=MixedBeamBbsReview.Build(source,supports,Inputs(roster),7850,true);
        using var full=new MemoryStream();MixedBeamBbsReview.Package(full,[straight,r2],plan,true);
        full.Position=0;using var both=new ZipArchive(full,ZipArchiveMode.Read,true);
        using var content=both.GetEntry("group-bbs.xlsx")!.Open();using var workbook=new MemoryStream();content.CopyTo(workbook);workbook.Position=0;
        using var sheets=new ZipArchive(workbook,ZipArchiveMode.Read);
        using var xml=new StreamReader(sheets.GetEntry("xl/worksheets/sheet1.xml")!.Open());
        var sheet=xml.ReadToEnd();
        Need(sheet.Contains("10000")&&sheet.Contains("B1/TH-")&&sheet.Contains("B2/TH-"),"10 m through cuts and reversed bar trace");
        Reject(()=>MixedBeamBbsReview.Package(new MemoryStream(),[straight,r2],plan with{Spans=[plan.Spans[0],plan.Spans[1] with{Xi=5000,Yi=5000}]},true));
        var badSupport=su2 with{JWidth=400};var bad=MixedBeamBbsReview.Build(s2,badSupport,Inputs(MixedBeamBbsReview.Roster(s2,badSupport)),7850,true);
        Reject(()=>MixedBeamBbsReview.Package(new MemoryStream(),[result,bad],plan));Reject(()=>MixedBeamBbsReview.Package(new MemoryStream(),[result,r2],plan with{Source="Stale"}));
        if(Environment.GetEnvironmentVariable("HELPER_MIXED_BBS_WITNESS") is {Length:>0} path)File.WriteAllBytes(path,ms.ToArray());
        int old=n;
        // Independently reviewed geometric witnesses, not code-prescribed embed/lap lengths.
        BeamInput cb=new("C1B",600,650,5000,[new(0,50,50,50),new(2500,50,50,50),new(5000,50,50,50)]);
        var cp=p with{Cover=30};var cc=new ML.Cage([[20,20]],[[20,20]],[[],[],[]],[[],[],[]]);
        var cs=new Source(cb,cp,adds,cc,source.Reference);
        var csa=new Supports("A",400,false,"B",600,false,50,50,[100,150,75],0,"Reviewed supports");
        var csb=csa with{IName="B",IWidth=600,JName="C",JWidth=400};
        MemberSheet Sheet(Source src,Supports sup)
        {
            var roster=MixedBeamBbsReview.Roster(src,sup);
            var ins=Inputs(roster);
            foreach(var t in roster.Where(x=>x.Group=="Through"))ins[t.Item.Id]=Main(100,100);
            // Larger cage hoop geometry needs reviewed hook envelope; same bend radius is independently explicit.
            return MixedBeamBbsReview.Build(src,sup,ins,7850,true);
        }
        var c1=Sheet(cs,csa);var c2=Sheet(cs with{Beam=cb with{Mark="C2B"}},csb);
        var line=new BeamDrawingPackage.Plan(cs.Reference,"L1",new string('B',64),"kN_m_C","exact",[
            new("C1B","C1Native","Rect","JA","JB",0,0,5000,0,false),
            new("C2B","C2Native","Rect","JB","JC",5000,0,10000,0,false)]);
        BeamContinuityReview.Rule[] limits=[new(20,250,250,150,12000,"Independent synthetic geometry limits; not code",4800,5200)];
        var joined=BeamContinuityReview.Build([c1,c2],line,limits,[],false,50,"Reviewed identical local section axes and elevation",true);
        Need(joined.Through.Length==4&&joined.Through.All(x=>x.Replaces.Length==2&&Near(x.X1-x.X0,10200)),"Four independent continuous exact-lane stock pieces, two source IDs each");
        Need(Near(joined.Through.Sum(x=>x.Kg),4*10.2*7850*Math.PI*.02*.02/4),"Independent continuous geometric mass (no double-counting internal extensions)");
        Need(joined.Register.Rows.Count==4&&joined.Svg.Contains("CHAIN-001")&&joined.Basis.AsEnumerable().Any(x=>x[0].Equals("Source plan")),"Alternative schedule, exact provenance, longitudinal drawing");
        Reject(()=>BeamContinuityReview.Build([c1,c2],line,[limits[0] with{Stock=9000}],[],false,50,"Review",true));
        Reject(()=>BeamContinuityReview.Build([c1,c2],line,[limits[0] with{IEmbed=350}],[],false,50,"Review",true));
        Reject(()=>BeamContinuityReview.Build([c1,c2],line,limits,[],false,150,"Review",true));
        Reject(()=>BeamContinuityReview.Build([c1,c2],line with{Spans=[line.Spans[0],line.Spans[1] with{Xj=5000,Yj=5000}]},limits,[],false,50,"Review",true));
        Reject(()=>BeamContinuityReview.Build([c1,c2],line with{Source="Other"},limits,[],false,50,"Review",true));
        Reject(()=>BeamContinuityReview.Build([c1,c2],line,limits,[],false,50,"Review",false));
        var shifted=Sheet(cs with{Beam=cb with{Mark="C2B"},Policy=cp with{Cover=90}},csb);
        var left=c1.Roster.Where(x=>x.Group=="Through").ToArray();var right=shifted.Roster.Where(x=>x.Group=="Through").ToArray();
        var pairs=left.Zip(right).Select(x=>new BeamContinuityReview.Pair("C1B/"+x.First.Item.Id,"C2B/"+x.Second.Item.Id)).ToArray();
        var lapped=BeamContinuityReview.Build([c1,shifted],line,[limits[0] with{Stock=6000}],pairs,true,50,"Reviewed aligned physical section coordinate system and distinct straight offset paths",true);
        Need(lapped.Through.Length==8&&lapped.Through.All(x=>Near(x.X1-x.X0,5200))&&lapped.Basis.AsEnumerable().Count(x=>x[0].ToString()!.StartsWith("Lap "))==4,"Existing offset lap paths, 200 mm overlapping straight lengths and individual IDs retained");
        Need(Near(lapped.Through.Sum(x=>x.Kg),8*5.2*7850*Math.PI*.02*.02/4),"Independent lap geometry quantity");
        Reject(()=>BeamContinuityReview.Build([c1,shifted],line,[limits[0] with{Lap=250}],pairs,true,50,"Review",true));
        Reject(()=>BeamContinuityReview.Build([c1,shifted],line,[limits[0] with{AllowedLapFrom=5100}],pairs,true,50,"Review",true));
        Reject(()=>BeamContinuityReview.Build([c1,shifted],line,[limits[0] with{AllowedLapFrom=null}],pairs,true,50,"Review",true));
        Reject(()=>BeamContinuityReview.Build([c1,shifted],line,limits,pairs.Skip(1).ToArray(),true,50,"Review",true));
        Reject(()=>BeamContinuityReview.Build([c1,c2],line,limits,pairs,true,50,"Review",true)); // same-lane overlap collision
        Reject(()=>BeamContinuityReview.Build([c1,shifted],line,limits,[],false,50,"Review",true)); // differing lanes cannot be silently merged
        Console.WriteLine($"PASS {n-old} new continuous straight chain and reviewed lap geometry checks.");
        int aciOld=n;
        var ai=new BeamAciDevelopmentReview.Input(20,6,4000,50,50,null,"Reviewed ACI 318-19(22) ordinary full-yield tension test");
        var al=BeamAciDevelopmentReview.Calculate(ai,false,true);
        // Independent hand witness: 3/40 * 60000 * 1.3 / (sqrt(4000) * 2.5) = 36.99865 d.
        Need(Near(al.I,739.972972479401)&&Near(al.J,739.972972479401)&&al.Lap==null,"Independent ACI full-yield lengths, capped confinement ratio");
        var capped=BeamAciDevelopmentReview.Calculate(ai with{ICb=90},false,true);Need(Near(capped.I,al.I),"No unlimited cb benefit");
        var lapCalc=BeamAciDevelopmentReview.Calculate(ai with{LapCb=30},true,true);
        Need(Near(lapCalc.Lap!.Value,al.I*2.5/1.5*1.3)&&Near(lapCalc.NoncontactLimit!.Value,152.4),"Independent Class B lap factor and 6in noncontact limit");
        Reject(()=>BeamAciDevelopmentReview.Calculate(ai,false,false));
        Reject(()=>BeamAciDevelopmentReview.Calculate(ai with{BarNumber=7},false,true));
        Reject(()=>BeamAciDevelopmentReview.Calculate(ai with{FcPsi=10001},false,true));
        Reject(()=>BeamAciDevelopmentReview.Calculate(ai with{ICb=19},false,true));
        Reject(()=>BeamAciDevelopmentReview.Calculate(ai,true,true));
        Reject(()=>BeamAciDevelopmentReview.CheckAndAppend(joined,limits,[],[ai],false,true)); // original geometric limits insufficient
        var wide1=csa with{IWidth=2000,JWidth=2000};var wide2=csb with{IWidth=2000,JWidth=2000};
        MemberSheet Wide(Source src,Supports sup)
        {
            var ro=MixedBeamBbsReview.Roster(src,sup);var ins=Inputs(ro);
            foreach(var q in ro.Where(x=>x.Group=="Through"))ins[q.Item.Id]=Main(900,900);
            return MixedBeamBbsReview.Build(src,sup,ins,7850,true);
        }
        var w1=Wide(cs,wide1);var w2=Wide(cs with{Beam=cb with{Mark="C2B"}},wide2);
        BeamContinuityReview.Rule[] aciRules=[new(20,800,800,1700,13000,"Reviewed limits",4000,6000)];
        var ccOption=BeamContinuityReview.Build([w1,w2],line,aciRules,[],false,50,"Review",true);
        BeamAciDevelopmentReview.CheckAndAppend(ccOption,aciRules,[],[ai],false,true);
        Need(ccOption.Basis.AsEnumerable().Any(r=>r[0].Equals("ACI reviewed T20"))&&ccOption.Through.Length==4,"Actual through geometry plus ACI length review retained");
        var ws=Wide(cs with{Beam=cb with{Mark="C2B"},Policy=cp with{Cover=90}},wide2);
        var lOption=BeamContinuityReview.Build([w1,ws],line,aciRules,pairs,true,50,"Review",true);
        BeamAciDevelopmentReview.CheckAndAppend(lOption,aciRules,pairs,[ai with{LapCb=30}],true,true);
        Need(lOption.Through.Length==8&&lOption.Basis.AsEnumerable().Any(r=>r[0].Equals("ACI unresolved")),"Actual Class B lap and bounded source evidence");
        Reject(()=>BeamAciDevelopmentReview.CheckAndAppend(lOption,aciRules,pairs,[ai with{LapCb=100}],true,true));
        Reject(()=>BeamAciDevelopmentReview.CheckAndAppend(ccOption,aciRules,[],[],false,true));
        Reject(()=>BeamAciDevelopmentReview.CheckAndAppend(ccOption,aciRules,[],[ai,ai],false,true));
        Console.WriteLine($"PASS {n-aciOld} independent bounded ACI development and continuity checks.");

        Console.WriteLine($"PASS {n} fresh mixed individual BBS and grouped package checks.");
    }
}
