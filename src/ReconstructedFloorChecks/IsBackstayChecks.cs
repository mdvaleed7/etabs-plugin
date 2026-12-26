using System.Data;
using CSiNET8PluginExample1;
using static CSiNET8PluginExample1.IsBackstayBoundPlan;
internal static class IsBackstayChecks
{
    internal static void Run()
    {
        int n=0;void Need(bool b,string s){if(!b)throw new Exception(s);n++;}
        void Reject(Action a){try{a();throw new Exception("Expected held backstay scope");}catch(InvalidDataException){n++;}}
        Story[] stories=[new("B2",-6),new("B1",-3),new("G",0),new("P1",4),new("P2",8),new("T1",12)];
        double[] oneShell=Enumerable.Repeat(1d,10).ToArray(),oneFrame=Enumerable.Repeat(1d,8).ToArray();
        double[] diaphragm=[1,1,.9,.7,.7,.6,.8,.9,.85,.95],towerWall=[1,.7,.8,.9,.9,.6,.8,.9,.9,.95],wall=[1,.7,.8,.9,.9,.6,.8,.9,.85,.95],beam=[1,.8,.9,.4,.35,.35,.85,.95];
        Member[] roster=[
            new("Dtop","Slab","BackstayDiaphragm","P1","P1","ShellThin",oneShell,diaphragm,["F11","F22"],["M11","M22"],"Reviewed actual connected diaphragm"),
            new("Dbase","Slab","BackstayDiaphragm","G","G","ShellThin",oneShell,diaphragm,["F11","F22"],["M11","M22"],"Reviewed lower active diaphragm"),
            new("PW","Wall","BackstayPerimeterWall","B2","P1","ShellThick",oneShell,wall,["F22"],["F22","M22"],"Reviewed perimeter wall in-plane flexure and area same target independently reviewed"),
            new("TW","Wall","TowerDirect","B2","P2","ShellThin",oneShell,towerWall,[],[],"Tower core direct path through podium"),
            new("PD","Slab","PodiumOther","P2","P2","ShellThin",oneShell,diaphragm,[],[],"Podium above active backstay"),
            new("TB","Beam","TowerDirect","T1","T1","Frame",oneFrame,beam,[],[],"Tower frame unaffected")
        ];
        var input=new Input(new string('A',64),"P2","P1","Independent complete reviewed baseline roster","2023 base reference adopted review, 2025 Amd1 pending","Reviewed common podium direct/backstay load path and all local geometry",stories,roster,true);
        var result=Build(input);
        Need(result.Members.Count(x=>x.Target)==3&&result.Register.Rows.Count==6,"Exact active top/below roster distinct from tower and other podium");
        var d=result.Members.Single(x=>x.Source.Id=="Dtop");
        Need(d.Upper.SequenceEqual(new[]{.5,.5,.9,.5,.5,.6,.8,.9,.85,.95})&&d.Lower.SequenceEqual(new[]{.15,.15,.9,.15,.15,.6,.8,.9,.85,.95}),"Independent base Table6 mapped A/I targets only and all shear/twist/mass/weight unchanged");
        var w=result.Members.Single(x=>x.Source.Id=="PW");
        Need(w.Upper[1]==.5&&w.Lower[1]==.15&&w.Upper[4]==.5&&w.Lower[4]==.15&&w.Upper[0]==1,"Reviewed overlapping wall area/in-plane inertia mapping uses equal bound once; other direction retained.");
        Need(result.Members.Where(x=>!x.Target).All(x=>x.Baseline.SequenceEqual(x.Upper)&&x.Baseline.SequenceEqual(x.Lower))&&roster[0].Object.SequenceEqual(diaphragm),"Tower/direct lower elements and ordinary podium preserve exact source effective factors");
        Need(result.Basis.AsEnumerable().Any(x=>x[0].Equals("Exact reviewed membership and factors"))&&result.Register.AsEnumerable().All(x=>x["Qualification"].ToString()!.StartsWith("NOT CHECKED")),"Export-ready exact scope evidence without code or solver pass.");
        Reject(()=>Build(input with{BackstayTop="T1"}));
        Reject(()=>Build(input with{Members=[roster[0] with{LowerStory="P2",UpperStory="P2"},..roster.Skip(1)]}));
        Reject(()=>Build(input with{Members=[..roster.Take(2),roster[2] with{UpperStory="P2"},..roster.Skip(3)]})); // wall crosses active boundary
        Reject(()=>Build(input with{Members=[roster[0] with{Category="Beam",ElementType="Frame",Section=oneFrame,Object=beam},..roster.Skip(1)]}));
        Reject(()=>Build(input with{Members=[roster[0] with{ElementType="Membrane"},..roster.Skip(1)]}));
        Reject(()=>Build(input with{Members=[roster[0] with{InertiaDofs=["M12"]},..roster.Skip(1)]}));
        Reject(()=>Build(input with{Members=[roster[0] with{AreaDofs=["F11","F11"]},..roster.Skip(1)]}));
        Reject(()=>Build(input with{Members=[..roster.Take(3),roster[3] with{AreaDofs=["F22"]},..roster.Skip(4)]})); // tower target not permitted
        Reject(()=>Build(input with{Members=[..roster.Take(4),roster[4] with{UpperStory="T1",LowerStory="T1"},roster[5]]}));
        Reject(()=>Build(input with{Members=[..roster.Skip(1)]})); // no exact active top diaphragm
        Reject(()=>Build(input with{Members=[roster[0],..roster.Skip(1),roster[0]]}));
        double[] reduced=oneShell.ToArray();reduced[3]=.7;Reject(()=>Build(input with{Members=[roster[0] with{Section=reduced},..roster.Skip(1)]}));
        Reject(()=>Build(input with{Reviewed=false}));
        Console.WriteLine($"PASS {n} new reviewed IS podium/backstay upper/lower scope checks.");
    }
}
