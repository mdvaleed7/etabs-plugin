using System.Data;
using System.Xml.Linq;
using CSiNET8PluginExample1;
using static CSiNET8PluginExample1.WallWebReview;
internal static class WallWebChecks
{
    internal static void Run()
    {
        int n=0;
        void Need(bool test,string message){if(!test)throw new Exception(message);n++;}
        void Reject(Action action){try{action();throw new Exception("Expected wall hold.");}catch(InvalidDataException){n++;}}
        bool Near(double a,double b)=>Math.Abs(a-b)<1e-7;
        MixedPerimeterReview.Result Cage(string mark,double width,int offset)
        {
            var geom=new MixedPerimeterReview.Geometry(mark,"WallBoundary",width,300,4,3,0,40,10,3000,600,100,150,false);
            int[] dia=Enumerable.Range(0,10).Select(i=>(i+offset)%2==0?20:16).ToArray();var layout=MixedPerimeterReview.Positions(geom,dia);
            var c=new MixedPerimeterReview.Cut(null,"");
            return MixedPerimeterReview.Build(geom,dia,new("Reviewed "+mark,25,40,55,55,7850,Enumerable.Repeat(c,dia.Length).ToArray(),c,Enumerable.Repeat(c,layout.Ties).ToArray(),true));
        }
        var g=new Wall("W<&>1",3000,300,3000,500,650);var left=Cage("Left",500,0);var right=Cage("Right",650,1);
        var w=new Web(40,25,16,12,180,200,60,55,55,60,70,46,7850,new(3000,"Reviewed vertical cut"),new(1900,"Reviewed horizontal cut"),"Wall drawing<&>1",true);
        var r=Build(g,left,right,w);var vertical=r.WebBars.Where(b=>b.Role=="Vertical").ToArray();var horizontal=r.WebBars.Where(b=>b.Role=="Horizontal").ToArray();
        {
            var rPair=Build(g with{Mark="W2"},left,right,w);
            var pairMembers=new GroupedConfinementReview.Member[]{new(g.Mark,"L1","M30","X","R1",left,r),new("W2","L2","M30","X","R2",left,rPair)};
            var stored=GroupedConfinementReview.SavedMember.From(pairMembers[0]);
            var roundTrip=System.Text.Json.JsonSerializer.Deserialize<GroupedConfinementReview.SavedMember>(System.Text.Json.JsonSerializer.Serialize(stored))!.Restore();
            Need(roundTrip.Wall?.Inputs==w&&roundTrip.Wall.Right.Geometry==right.Geometry,"Reload full wall inputs and separate right cage");
            var propagated=GroupedConfinementReview.Propagate(pairMembers,g.Mark,["W2"]);
            Need(propagated[1].Wall!.Inputs.VerticalCut.Length==null&&propagated[1].Wall!.Right.Inputs.MainCuts.All(c=>c.Length==null),"Clear both web and boundary cuts after propagation");
            var groups=GroupedConfinementReview.Build(pairMembers,[],[],"Reviewed wall pair",true);
            Need(groups.Groups.Length==1&&groups.Quantities.AsEnumerable().Where(q=>q["Bar"].Equals("Web / Vertical")).Sum(q=>(int)q["Count"])==44,"Grouped wall includes both web curtains per member");
            var alternate=Build(g with{Mark="W2"},left,Cage("Other",650,0),w);
            Need(GroupedConfinementReview.Signature(pairMembers[0])!=GroupedConfinementReview.Signature(pairMembers[1] with{Wall=alternate}),"Different second boundary rejected");
        }
        Need(vertical.Length==22&&horizontal.Length==32,"Independent two-face bar counts");
        Need(vertical.Select(b=>b.Y).Distinct().SequenceEqual(new[]{70d,230d})&&horizontal.Select(b=>b.Y).Distinct().SequenceEqual(new[]{46d,254d}),"Exact separated face layers");
        Need(vertical.Min(b=>b.X)==560&&vertical.Max(b=>b.X)==2290&&vertical.All(b=>b.Z==55&&b.Z2==2945),"Independent web vertical coordinates");
        Need(horizontal.All(b=>b.X==560&&b.X2==2290)&&horizontal.Min(b=>b.Z)==55&&horizontal.Max(b=>b.Z)==2945,"Independent horizontal coordinates");
        Need(Near(vertical[1].X-vertical[0].X,173)&&Near(horizontal[1].Z-horizontal[0].Z,2890d/15),"Independent actual pitch");
        var vr=r.Schedule.AsEnumerable().Single(row=>row["Zone"].Equals("Web")&&row["Mark"].Equals("Vertical"));
        var hr=r.Schedule.AsEnumerable().Single(row=>row["Zone"].Equals("Web")&&row["Mark"].Equals("Horizontal"));
        Need(Near(Convert.ToDouble(vr["Nominal centreline each mm"]),2890)&&Near(Convert.ToDouble(hr["Nominal centreline each mm"]),1730),"Physical nominal lengths");
        Need(Near(Convert.ToDouble(vr["Reviewed total length m"]),66)&&Near(Convert.ToDouble(hr["Reviewed total length m"]),60.8),"Reviewed group cut lengths independent");
        Need(Near(Convert.ToDouble(vr["Reviewed mass kg"]),66*7850*Math.PI*.016*.016/4)&&Near(Convert.ToDouble(hr["Reviewed mass kg"]),60.8*7850*Math.PI*.012*.012/4),"Independent group masses");
        Need(r.Schedule.Rows[^1]["Review / cut basis"].ToString()!.Contains("partial")&&r.Schedule.AsEnumerable().Count(row=>row["Zone"].Equals("Left"))==left.Schedule.Rows.Count-1&&r.Schedule.AsEnumerable().Count(row=>row["Zone"].Equals("Right"))==right.Schedule.Rows.Count-1,"Separate boundary registers; partial subtotal");
        var drawing=Drawing(r);Need(drawing.Count(l=>l.Layer=="LEFT_BAR"&&l.Circle)==10&&drawing.Count(l=>l.Layer=="RIGHT_BAR"&&l.Circle)==10&&drawing.Count(l=>l.Layer.StartsWith("WEB_V")&&l.Circle)==22,"Actual vector section bars");
        Need(drawing.Count(l=>l.Layer=="LEFT_HOOP_LEVEL")==left.Levels.Length&&drawing.Count(l=>l.Layer=="RIGHT_HOOP_LEVEL")==right.Levels.Length&&drawing.Count(l=>l.Layer.StartsWith("WEB_H_")&&l.Layer!="WEB_H_PROJECTED")==32,"Actual elevation planes/curtains");
        XNamespace svg="http://www.w3.org/2000/svg";Need(XDocument.Parse(Svg(r)).Descendants(svg+"circle").Count()==42&&Dxf(r).Contains("$INSUNITS\n70\n4")&&Html(r).Contains("Wall drawing&lt;&amp;&gt;1"),"SVG, DXF and review provenance HTML");
        Need(Dimensions(r).Length==6&&Dimensions(r).Any(note=>note.Text=="3000 mm")&&Dimensions(r).Any(note=>note.Text=="1850")&&Dxf(r).Contains("DIM_NOTE"),"Actual wall dimension witnesses exported");
        Reject(()=>Build(g,left,right,w with{Reviewed=false}));Reject(()=>Build(g,left,left,w));Reject(()=>Build(g with{Thickness=320},left,right,w));
        Reject(()=>Build(g,left,right,w with{VerticalFaceOffset=45}));Reject(()=>Build(g,left,right,w with{VerticalFaceOffset=53}));
        Reject(()=>Build(g,left,right,w with{VerticalPitch=30}));Reject(()=>Build(g,left,right,w with{HorizontalPitch=30}));
        Reject(()=>Build(g,left,right,w with{VerticalEdgeOffset=10}));Reject(()=>Build(g,left,right,w with{HorizontalEndOffset=20}));
        Reject(()=>Build(g,left,right,w with{HorizontalCut=new(1600,"short")}));Reject(()=>Build(g,left,right,w with{VerticalCut=new(3100,"")}));
        var m=Build(g,left,right,w with{VerticalCut=new(null,"")});Need(m.Schedule.AsEnumerable().Single(row=>row["Zone"].Equals("Web")&&row["Mark"].Equals("Vertical")).IsNull("Reviewed mass kg"),"Missing cuts do not fabricate mass");
        if(Environment.GetEnvironmentVariable("HELPER_WALL_WITNESS") is {Length:>0} path)File.WriteAllText(path,Dxf(r));
        int old=n;
        var r2=Build(g with{Mark="W2"},Cage("W2L",500,0),Cage("W2R",650,1),w with{Source="W2 independent",VerticalCut=new(3100,"W2 reviewed longer cut")});
        var r3=Build(g with{Mark="W3"},Cage("W3L",500,0),Cage("W3R",650,1),w with{Source="W3 independent",VerticalPitch=150});
        var r4=Build(g with{Mark="W4"},Cage("W4L",500,1),Cage("W4R",650,1),w with{Source="W4 independent"});
        WallAssemblyGroupReview.WallMember M(WallWebReview.Result v)=>new(v.Geometry.Mark,"Story","M30 Fe500","Local wall 2/3",v.Inputs.Source,v);
        var members=new[]{M(r),M(r2),M(r3),M(r4)};
        Need(WallAssemblyGroupReview.Signature(members[0])==WallAssemblyGroupReview.Signature(members[1])&&WallAssemblyGroupReview.Signature(members[0])!=WallAssemblyGroupReview.Signature(members[2])&&WallAssemblyGroupReview.Signature(members[0])!=WallAssemblyGroupReview.Signature(members[3]),"Exact full-wall geometry/web/boundary signature, differing individual cuts still grouped");
        GroupedConfinementReview.Key[] k=[new("ULS","Single","Bottom"),new("ULS2","Single","Top")];
        var a=members.SelectMany((m,i)=>k.Select((key,j)=>new GroupedConfinementReview.Action(m.Id,key,i<2&&j==0?-800:100+i+j,20+i,30+j,10,-100+i,50+10*i+j,"Source "+m.Id))).ToArray();
        var grouped=WallAssemblyGroupReview.Build(members,k,a,"Reviewed full assembly basis",true);
        Need(grouped.Groups.Length==3&&grouped.Groups[0].Members.Length==2&&grouped.Register.Rows.Count==4&&grouped.Actions.Rows.Count==8,"Exact whole-wall groups and all original concurrent actions");
        var min=grouped.Envelope.AsEnumerable().Where(x=>x["Group"].Equals("W001")&&x["Component"].Equals("P")&&x["Sense"].Equals("Min")).ToArray();
        Need(min.Length==2&&min.All(x=>Convert.ToDouble(x["Value"])==-800)&&min.Select(x=>Convert.ToDouble(x["V2 kN"])).Order().SequenceEqual(new[]{20d,21d}),"Tied signed extrema retain distinct actual concurrent vectors");
        var q=grouped.Quantities.AsEnumerable().Single(x=>x["Group"].Equals("W001")&&x["Member"].Equals("GROUP SUBTOTAL"));
        Need(Near(Convert.ToDouble(q["Reviewed length m"]),22*3+32*1.9+22*3.1+32*1.9)&&q["Review basis"].ToString()!.Contains("partial"),"Independent per-wall cut quantity sum, missing boundary cuts remain partial");
        Need(WallAssemblyGroupReview.Build(members,[],[],"Geometry only",true).Envelope.AsEnumerable().All(x=>x["Source"].ToString()!.Contains("NOT CHECKED")),"No inferred actions for geometry only");
        Reject(()=>WallAssemblyGroupReview.Build(members,k,a.Skip(1).ToArray(),"Basis",true));
        Reject(()=>WallAssemblyGroupReview.Build(members,k,[..a,a[0]],"Basis",true));
        Reject(()=>WallAssemblyGroupReview.Build(members,k,a,"Basis",false));
        Reject(()=>WallAssemblyGroupReview.Build([members[0],members[0]],[],[],"Basis",true));
        Reject(()=>WallAssemblyGroupReview.Build([members[0] with{Wall=r with{WebBars=r.WebBars.Skip(1).ToArray()}}],[],[],"Basis",true));
        using var zipBytes=new MemoryStream();WallAssemblyGroupReview.Package(zipBytes,grouped);zipBytes.Position=0;
        using var zip=new System.IO.Compression.ZipArchive(zipBytes,System.IO.Compression.ZipArchiveMode.Read,true);
        string Read(string name){using var sr=new StreamReader(zip.GetEntry(name)!.Open());return sr.ReadToEnd();}
        Need(zip.Entries.Count==11&&Read("W001-section-elevation.dxf").Contains("$INSUNITS\n70\n4")&&Read("index.html").Contains("W&lt;&amp;&gt;1"),"Representative full-wall CAD/SVG and exact grouped review report");
        using var manifest=System.Text.Json.JsonDocument.Parse(Read("manifest.json"));
        Need(manifest.RootElement.GetProperty("Files").EnumerateArray().All(x=>{using var z=zip.GetEntry(x.GetProperty("Name").GetString()!)!.Open();return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(z))==x.GetProperty("Sha256").GetString();}),"Whole-wall export hashes");
        Console.WriteLine($"PASS {n-old} new exact whole-wall assembly grouping checks.");
        Console.WriteLine($"PASS {n} fresh full wall/boundary/web checks.");
    }
}
