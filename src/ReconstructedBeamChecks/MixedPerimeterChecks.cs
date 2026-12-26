using System.Data;
using System.Xml.Linq;
using static CSiNET8PluginExample1.MixedPerimeterReview;
internal static class MixedPerimeterChecks
{
    internal static void Run()
    {
        int n=0;void Need(bool b,string note){if(!b)throw new Exception(note);n++;}
        void Reject(Action a){try{a();}catch(InvalidDataException){n++;return;}throw new Exception("Expected mixed perimeter rejection");}
        bool Near(double a,double b)=>Math.Abs(a-b)<1e-7;
        var g=new Geometry("C<&>1","Column",600,500,3,4,8,35,10,3000,500,100,200,false);
        int[] bars=[25,16,20,25,16,20,25,16,20,25];
        var cage=Positions(g,bars);var cut=new Cut(null,"");var settings=new Settings("Drawing R<&>1",25,35,50,50,7850,
            bars.Select((d,i)=>i==0?new Cut(3150,"reviewed cut"):cut).ToArray(),new(2100,"reviewed hoop cut"),Enumerable.Repeat(cut,cage.Ties).ToArray(),true);
        var r=Build(g,bars,settings);
        Need(r.Points.Length==10&&r.Points.Select(b=>b.D).SequenceEqual(bars),"Actual clockwise per-bar diameters retained");
        Need(Near(r.Points[0].X,57.5)&&Near(r.Points[0].Y,57.5)&&Near(r.Points[1].Y,53),"Independent mixed corner/face actual geometry");
        Need(Near(r.Area,bars.Sum(d=>Math.PI*d*d/4))&&Near(r.MinMainCover,45),"Mixed actual steel area and closest cover");
        var independent=r.Points.SelectMany((a,i)=>r.Points.Skip(i+1).Select(b=>double.Hypot(a.X-b.X,a.Y-b.Y)-(a.D+b.D)/2d)).Min();
        Need(Near(r.MinClear,independent)&&r.MinClear>=25,"Independent all-pair spacing");
        Need(r.Levels.Length==21&&r.Levels[0]==50&&r.Levels[^1]==2950&&r.Levels.Distinct().Count()==21&&r.Levels.Count(x=>x==500)==1&&r.Levels.Count(x=>x==2500)==1,"Independent end and mid hoop counts, no duplicate seam");
        Need(Near(r.EndSpacing,90)&&Near(r.MidSpacing,200),"Actual end/middle pitches");
        Need(Near((double)r.Schedule.Rows[0]["Reviewed mass kg"],3.15*7850*Math.PI*.025*.025/4),"Independent manually reviewed main mass");
        Need((int)r.Schedule.AsEnumerable().Single(x=>x["Role"].Equals("Outer hoop"))["Count"]==21,"Quantity count from actual hoop stations");
        Need(r.Schedule.Rows[1].IsNull("Reviewed mass kg")&&r.Schedule.Rows[^1]["Review / cut basis"].ToString()!.Contains("not total"),"Missing cut length not fabricated; known subtotal only");
        XNamespace svg="http://www.w3.org/2000/svg";var doc=XDocument.Parse(Svg(r));
        Need(doc.Descendants(svg+"circle").Count(e=>(string?)e.Attribute("data-role")=="bar")==10&&doc.Descendants(svg+"line").Count(e=>(string?)e.Attribute("data-role")=="hoop-plane")==21,"Actual vector section/elevation positions");
        Need(Dxf(r).Contains("$INSUNITS\n70\n4")&&Html(r).Contains("Drawing R&lt;&amp;&gt;1"),"Actual mm DXF and escaped reviewed source");
        Reject(()=>Build(g,bars,settings with{Reviewed=false}));
        Reject(()=>Build(g,bars,settings with{MinClear=r.MinClear+.01}));
        Reject(()=>Build(g,bars,settings with{FirstOffset=20}));
        Reject(()=>Build(g,bars,settings with{FirstOffset=150}));
        Reject(()=>Build(g,bars,settings with{MainCuts=[new(2990,"invalid shorter than nominal"),..settings.MainCuts.Skip(1)]}));
        Reject(()=>Build(g,bars,settings with{HoopCut=new(1100,"")}));
        Reject(()=>Build(g,bars,settings with{TieCuts=[]}));
        var circ=g with{Kind="CircularColumn",Width=600,Depth=600,RoundCount=12};
        int[] roundBars=Enumerable.Range(0,12).Select(i=>i%2==0?25:16).ToArray();
        var round=Build(circ,roundBars,settings with{MainCuts=Enumerable.Repeat(cut,12).ToArray(),TieCuts=[]});
        Need(round.Points.Length==12&&Near(round.MinMainCover,45)&&round.Ties.Length==0&&round.MinClear>=25,"Mixed circular section actual radial cover");
        var wall=Build(g with{Kind="WallBoundary"},bars,settings);
        Need(wall.Geometry.Kind=="WallBoundary"&&Near(wall.Area,r.Area),"Individual wall boundary cage independent geometry");
        if(Environment.GetEnvironmentVariable("HELPER_CAGE_WITNESS") is {Length:>0} witness)File.WriteAllText(witness,Dxf(r));
        Console.WriteLine($"PASS {n} fresh mixed perimeter column/wall-boundary checks.");
    }
}
