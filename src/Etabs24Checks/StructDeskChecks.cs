using CSiNET8PluginExample1;
using static CSiNET8PluginExample1.SeismicConstructionPlans;
using static CSiNET8PluginExample1.EccentricityWriteForm;

internal static class StructDeskChecks
{
    internal static int Run()
    {
        int checks=0;
        void Check(bool ok,string label){if(!ok)throw new InvalidOperationException(label);checks++;}
        void Near(double actual,double expected,string label)=>Check(Math.Abs(actual-expected)<1e-8*Math.Max(1,Math.Abs(expected)),label);
        void Reject(System.Action action,string label)
        {
            try{action();}catch(InvalidDataException){checks++;return;}throw new InvalidOperationException(label);
        }
        try
        {
            Floor[] floors=[new("L1",3,100,1,2,0,0,10,20,"J1"),new("L2",6,100,1,2,0,0,10,20,"J2")];
            var loads=StaticForces(floors,100,80,"EQ",_ => (0,0));
            // Wi hi² gives 1:4. X offsets are 4 m and 1 m, Y offsets 2 m and 0.5 m.
            Near(loads.Single(x=>x.Pattern=="EQX1"&&x.Story=="L1").Fx,20,"first floor share");
            Near(loads.Where(x=>x.Pattern=="EQX1").Sum(x=>x.Fx),100,"X base shear closure");
            Near(loads.Single(x=>x.Pattern=="EQX1"&&x.Story=="L2").Mz,-320,"X torsion sign");
            Near(loads.Single(x=>x.Pattern=="EQX2"&&x.Story=="L1").Mz,-20,"second X eccentricity");
            Near(loads.Single(x=>x.Pattern=="EQY1"&&x.Story=="L1").Mz,32,"Y torsion sign");
            Near(loads.Where(x=>x.Pattern=="EQY2").Sum(x=>x.Fy),80,"Y base shear closure");
            Reject(()=>StaticForces([floors[0],floors[0]],100,80,"EQ",_ =>(0,0)),"duplicate floors");
            Reject(()=>StaticForces([floors[0] with{Weight=double.NaN}],100,80,"EQ",_ =>(0,0)),"invalid weight");
            Stage[] stages=[new("G1",7,3,["DEAD"],[1]),new("G2",14,7,["DEAD","SDL"],[1,.5])];
            ValidateStages(stages);checks++;
            Reject(()=>ValidateStages([stages[0],stages[0]]),"overlapping stages");
            Reject(()=>ValidateStages([stages[0] with{Factors=[double.NaN]}]),"invalid load factor");
            ValidateStages([stages[0],stages[1] with{LaterLoads=[new("G1","FINISH",1)]}]);checks++;
            Reject(()=>ValidateStages([stages[0] with{LaterLoads=[new("G2","FINISH",1)]}]),"future group load");
            var t=new Table(1,["Name","Story","Diaph","Ecc","Other"],["","","","mm",""],
                [true,true,true,true,true],[["EQ","L1","D1","25","keep"],["NEW","","","0","keep2"]]);
            var map=new Mapping(0,1,2,3);
            var merged=Merge(t,map,[new("EQ","L1","D1",.05),new("NEW","L2","D2",.1)],MetresPerUnit("mm"));
            Check(merged[0][3]=="50"&&merged[0][4]=="keep"&&merged[1][1]=="L2"&&merged[1][3]=="100"&&
                t.Rows[0][3]=="25","preserved table fields and input");
            Reject(()=>Merge(t,map,[new("EQ","L2","D2",.1)],.001),"do not replace a different overwrite");
            var native=new Table(1,["Name","OverStory","OverDiaph","OverEcc","R"],["","","","mm",""],
                [true,true,true,true,true],[["EQ","L1","D1","25","5"]]);
            var multi=Merge(native,map,[new("EQ","L2","D2",.1),new("EQ","L3","D3",.2)],.001);
            Check(multi.Length==3&&multi[0][3]=="25"&&multi[1][3]=="100"&&multi[2][3]=="200"&&
                multi.All(r=>r[4]=="5"),"multiple native diaphragm overwrites preserve definition");
            Reject(()=>Merge(t,map,[new("EQ","L1","D1",.1),new("eq","L1","D1",.2)],.001),"duplicate edits");
            Reject(()=>Merge(t,map,[new("EQ","L1","D1",.1)],0),"invalid units");
            var straight=BarScheduleForm.Measure(16,"1000","",7850);
            Near(straight.Length,1000,"straight length");Near(straight.Mass,Math.PI*64*1000*1e-9*7850,"steel mass");
            var bent=BarScheduleForm.Measure(16,"500,500","40@90",7850);
            Near(bent.Length,1000+20*Math.PI,"quarter-circle centreline length");
            Reject(()=>BarScheduleForm.Measure(16,"1000","40@181",7850),"invalid bend");
            var joint=new JointDetailForm.Set("B1",16,2,[JointDetailForm.ParsePoint("0,0,0"),
                JointDetailForm.ParsePoint("100,0,0")],JointDetailForm.ParsePoint("0,50,0"));
            var segments=JointDetailForm.Segments(joint).ToArray();
            Check(segments.Length==2&&segments[1].A.Y==50&&segments[1].B.X==100,"repeated joint bars");
            Reject(()=>JointDetailForm.ParsePoint("0,NaN,0"),"invalid joint coordinate");
            var forms=new System.Windows.Forms.Form[]{new NativeSeismicForm(null!),new SeismicWriteForm(null!),
                new EccentricityWriteForm(null!),new StagedConstructionForm(null!),new DetailPlanForm(null!),
                new BarScheduleForm(),new JointDetailForm("test")};
            try{foreach(var form in forms)Check(form.Controls.Count>0,"workflow form initializes offline");}
            finally{foreach(var form in forms)form.Dispose();}
            Console.WriteLine($"PASS {checks} seismic, stage, overwrite and BBS checks; no ETABS attachment.");return 0;
        }
        catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}
