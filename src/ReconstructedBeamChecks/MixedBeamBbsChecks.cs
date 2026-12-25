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
        Console.WriteLine($"PASS {n} fresh mixed individual BBS and grouped package checks.");
    }
}
