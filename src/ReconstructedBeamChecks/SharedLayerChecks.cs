using System.Data;
using CSiNET8PluginExample1;
using static CSiNET8PluginExample1.DetailEngine;
using static CSiNET8PluginExample1.MultiLayerBeamReview;
using BR=CSiNET8PluginExample1.BeamBendingReview;
using MR=CSiNET8PluginExample1.MixedBeamBbsReview;
internal static class SharedLayerChecks
{
    internal static void Run()
    {
        int n=0;void Need(bool ok,string text){if(!ok)throw new Exception(text);n++;}
        void Reject(Action action){try{action();throw new Exception("Expected reviewed layer hold");}catch(InvalidDataException){n++;}}
        bool Near(double x,double y)=>Math.Abs(x-y)<1e-7;
        Station[] rows=[new(0,900,600,100),new(1000,900,600,100),new(2000,600,600,100),new(3000,600,600,100),new(4000,600,600,100),new(5000,600,600,100)];
        BeamInput beam=new("Shared",300,400,5000,rows);
        var p=new Policy(30,10,25,25,3,[20],[20,25],[new(0,3),new(400,5)],600,600,2,"Reviewed constraints",true,[new(0,1),new(500,2)]);
        Addition[] a=[new(0,0,"Reviewed zero"),new(0,0,"Reviewed zero"),new(0,0,"Reviewed zero")];
        var c=new MultiLayerBeamReview.Cage([[20,20]],[[20,20]],[[],[],[]],[[],[],[]],[[20],[],[]],[[],[],[]]);
        var review=Build(beam,p,a,c,"Reviewed source",true);var first=review.Sections[0];var shared=first.Bars.Single(b=>b.Shared);
        Need(shared.Face=="Top"&&shared.Layer==1&&Near(shared.Y,150)&&Near(shared.Z,350),"Shared bar fits exact central gap in fixed through layer");
        Need(first.Bars.Where(b=>b.Face=="Top"&&!b.Shared).Select(b=>b.Y).SequenceEqual([50d,250d])&&review.Sections.All(s=>s.Bars.Where(b=>b.Face=="Top"&&b.Group=="Through").SequenceEqual(first.Bars.Where(b=>b.Face=="Top"&&b.Group=="Through"))),"Through positions and IDs identical across all zones");
        Need(Near(first.TopArea,3*Math.PI*100)&&Near(first.TopHeight,20)&&LayerCap(p,400)==1&&LayerCap(p,500)==2,"Independent same-layer area, depth threshold and no added layer");
        Need(review.Register.AsEnumerable().Any(r=>r["Shared last through layer"].Equals("Yes"))&&Html(review).Contains("data-shared='true'"),"Exact shared evidence and drawing marker");
        Reject(()=>Build(beam,p with{AllowShared=false},a,c,"Source",true));
        Reject(()=>Build(beam,p with{Limits=[new(0,2)]},a,c,"Source",true));
        Reject(()=>Build(beam,p,a,c with{TopShared=[[20,20],[],[]]},"Source",true));
        Reject(()=>Build(beam,p,a,c with{TopExtra=[[[20]],[],[]]},"Source",true));
        Reject(()=>Build(beam,p with{DepthLimits=[new(10,1)]},a,c,"Source",true));
        var larger=Build(beam,p,a,c with{TopShared=[[25],[],[]]},"Source",true);
        Need(Near(larger.Sections[0].TopHeight,25)&&Near(larger.Sections[0].Bars.Single(b=>b.Shared).Z,347.5)&&larger.Sections[0].Bars.Where(b=>b.Group=="Through").SequenceEqual(first.Bars.Where(b=>b.Group=="Through")),"Larger shared diameter increases actual layer height without moving through");
        var auto=Auto(beam,p with{ExtraDiam=[20]},a);
        var ar=Build(beam,p with{ExtraDiam=[20]},a,auto,"Source",true);
        Need(ar.Sections[0].Bars.Any(b=>b.Shared)&&auto.TopThrough[0].Length==2&&ar.Sections[0].Bars.Where(b=>b.Face=="Top").All(b=>b.Layer==1),"Automatic bounded selection actual combined same-layer placement with cap one");
        var profile=new MixedLayerProfile.Profile("Project preferences",3,true,[20],[20,25],p.Limits,p.DepthLimits!,"Reviewed reference, not code");
        var payload=MixedLayerProfile.Write(profile);var round=MixedLayerProfile.Read(payload);
        Need(round.Widths.SequenceEqual(profile.Widths)&&round.Depths.SequenceEqual(profile.Depths)&&round.AllowShared&&round.ThroughDiam.SequenceEqual(profile.ThroughDiam),"Persistent profile exact roundtrip");
        Reject(()=>MixedLayerProfile.Read(payload.Replace("Project preferences","Altered profile")));
        Reject(()=>MixedLayerProfile.Read(payload.Replace("\"Version\": 1","\"Version\": 2")));
        Reject(()=>MixedLayerProfile.Write(profile with{Widths=[new(0,3),new(0,4)]}));
        Reject(()=>MixedLayerProfile.Write(profile with{Depths=[new(0,0)]}));Reject(()=>MixedLayerProfile.Write(profile with{ExtraDiam=[20,20]}));Reject(()=>MixedLayerProfile.Write(profile with{Evidence=""}));
        var src=new MR.Source(beam,p,a,c,"Reviewed source");var support=new MR.Supports("I",400,false,"J",400,false,50,50,[100,150,100],0,"review");
        var roster=MR.Roster(src,support);var item=roster.Single(r=>r.Item.Id=="Z1-T-S-L01-B01");
        Need(item.Group=="Shared extra"&&item.Layer==1&&Near(item.Y!.Value,150)&&item.Item.Dia==20,"BBS exact shared ID and position distinct from fixed through");
        var specs=roster.ToDictionary(r=>r.Item.Id,r=>r.Item.Role==BR.Role.Main?new BR.Input(BR.Shape.Straight,0,0,0,0,0,0,0,0,0,0,0,0,0,0,false,"reviewed individual shape"):
            new BR.Input(BR.Shape.HookedHoop,0,0,0,r.Item.W!.Value,r.Item.H!.Value,20,60,135,15,50,135,15,50,0,false,"reviewed hoop"));
        var bbs=MR.Build(src,support,specs,7850,true);Need(bbs.Cuts.Any(r=>r.Item.Id==item.Item.Id&&Near(r.Geometric,1250))&&MR.SectionSvg(bbs,0).Contains("Z1-T-S-L01-B01"),"Shared bar cut and section use same exact per-bar ID");
        Console.WriteLine($"PASS {n} fresh shared-layer selection, persistent profile and BBS identity checks.");
    }
}
