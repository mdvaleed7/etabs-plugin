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
            var settings=new ConstructionSequence.Settings(7,3,0,2,5,2,.25,7,"After completion","DEAD","SDL","LIVE",[30]);
            var sequence=ConstructionSequence.Build(["L1","L2"],"TEST",settings);
            Check(sequence.Select(r=>r.Day).SequenceEqual(new[]{0,3,7,10,19,21,30}),"construction event days");
            Check(sequence[0].Group=="TEST_S001_V"&&sequence[1].Part=="H"&&sequence[4].Earlier.Length==2&&
                sequence[5].Earlier.Length==4&&sequence[6].Group=="","finish and occupancy operations");
            Near(sequence[4].Duration,2,"duration to occupancy");
            var follow=ConstructionSequence.Build(["L1","L2"],"TEST",settings with{Mode="Follow frame",FinishLag=0});
            Check(follow[1].Loads.Contains("SDL=1")&&follow[3].Loads.Contains("SDL=1"),"finish with slab");
            var batch=ConstructionSequence.Build(["L1","L2"],"TEST",settings with{Mode="Batches",FinishLag=1});
            Check(batch.Single(r=>r.Day==17).Earlier.Length==2,"batched finishes");
            ValidateStages([new("G1",7,1,[],[]),new("",7,1,[],[],[new("G1","SDL",1)]),
                new("",7,1,[],[])]);checks++;
            Reject(()=>ConstructionSequence.Build(["L1"],"TEST",settings with{VerticalLead=7}),"invalid pour timing");
            var transform=new PlanUnderlay(0,[],10,10,0,0,0,10,0,0,10,0,"test").Transform();
            Near(transform.A,0,"rotated image scale");Near(transform.B,1,"rotated image angle");
            Near(transform.Tx,0,"image origin X");Near(transform.Ty,0,"image origin Y");
            var fields=new[]{"Material","TimeType","TimeE","EFact","TimeCreep","CreepFact","TimeShrink","ShrinkFact","CreepType"};
            var concrete=new Table(1,fields,new string[fields.Length],Enumerable.Repeat(true,fields.Length).ToArray(),
                [new[]{"C1","None","No","1","No","1","No","1","Other"},new[]{"C2","None","No","1","No","1","No","1","Other"}]);
            var changed=TimeMaterialForm.ChangeConcrete(concrete,["C1"]);
            Check(changed[0][1]=="CEB-FIP 2010"&&changed[0][8]=="Full Integration"&&changed[1][1]=="None"&&
                concrete.Rows[0][1]=="None","material edits preserve other rows and input");
            var ceb=new Table(1,["Material","RelHumid","ShrinkStart","CementType"],["","","",""],
                [true,true,true,true],[["C1","60","3","42.5N"]]);
            var cb=TimeMaterialForm.ChangeCeb(ceb,["C1","C2"],70,7,"42.5R");
            Check(cb.Length==2&&cb[0][1]=="70"&&cb[1][3]=="42.5R"&&ceb.Rows[0][1]=="60","CEB table edits");
            Reject(()=>TimeMaterialForm.ChangeCeb(ceb,["C1"],double.NaN,7,"42.5N"),"invalid humidity");
            var terms=new[]{new StagedCombinationForm.Term(ETABSv1.eCNameType.LoadCase,"D",1.2),
                new StagedCombinationForm.Term(ETABSv1.eCNameType.LoadCase,"L",1.2),
                new StagedCombinationForm.Term(ETABSv1.eCNameType.LoadCase,"EQ",.3)};
            var converted=StagedCombinationForm.ConvertTerms(terms,new HashSet<string>{"D"},new HashSet<string>{"L"},"TD",.25)!;
            Near(converted.Single(t=>t.Name=="TD").Factor,1.2,"staged dead factor");
            Near(converted.Single(t=>t.Name=="L").Factor,.9,"remaining live factor");
            Near(converted.Single(t=>t.Name=="EQ").Factor,.3,"lateral factor retained");
            Check(StagedCombinationForm.ConvertTerms([terms[0] with{Factor=.9}],new HashSet<string>{"D"},new HashSet<string>(),"TD",.25)==null,
                "uplift combination retained");
            Check(StagedCombinationForm.ConvertTerms([terms[0],new(ETABSv1.eCNameType.LoadCase,"D2",1.5)],
                new HashSet<string>{"D","D2"},new HashSet<string>(),"TD",0)==null,"unequal dead factors rejected");
            string[] massFields=["Name","IncLateral","IncVertical","LumpMass","SourceSelf","SourceAdded","SourceLoads",
                "MoveMass","RatioX","RatioY","LoadPattern","Multiplier","IsDefault","GUID"];
            var mass=new Table(1,massFields,new string[14],Enumerable.Repeat(true,14).ToArray(),
                [["M1","Yes","No","Yes","Yes","No","Yes","No","0.05","0.05","LIVE","0.25","Yes","id"]]);
            var massRows=NamedMassSourceForm.Merge(mass,"M1","M2",
                [["M1","Yes","No","Yes","Yes","No","Yes","No","0.05","0.05","LIVE","0.5"]],["LIVE"],true);
            Check(massRows.Length==2&&massRows[0][12]=="No"&&massRows[1][12]=="Yes"&&massRows[1][13]==""&&
                mass.Rows[0][12]=="Yes","named mass copy and default preservation");
            Reject(()=>NamedMassSourceForm.Merge(mass,"M1","M2",
                [["M1","Yes","No","Yes","Yes","No","Yes","No","0.05","0.05","BAD","0.5"]],["LIVE"]),"unknown mass pattern");
            var panel=new FloorLoadDiagramExporter.Panel("A",[(0,0),(1000,0),(1000,1000)],
                [new("DL","Global",10,5,"DL")],false,[]);
            var low=new FloorLoadDiagramExporter.Sheet("L1",[panel],3000);
            var high=new FloorLoadDiagramExporter.Sheet("L2",[panel with{Name="B"}],6000);
            low.Lines.Add(new("F1",0,0,1000,0,""));high.Lines.Add(new("F2",0,0,1000,0,""));
            Check(FloorLoadDiagramExporter.GroupSheets([low,high]).Count==1,"typical floor grouping ignores object names");
            var local=new FloorLoadDiagramExporter.Sheet("L3",[panel with{Loads=[new("DL","Local",3,5,"DL")]}],9000);
            Check(FloorLoadDiagramExporter.GroupSheets([low,high,local]).Count==2,"local load axes prevent grouping");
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
                new BarScheduleForm(),new JointDetailForm("test"),new TimeMaterialForm(null!),new StagedGeometryForm(null!),
                new ConstructionSequenceDialog(),new PlanUnderlayForm([]),new StagedCombinationForm(null!),new NamedMassSourceForm(null!)};
            try{foreach(var form in forms)Check(form.Controls.Count>0,"workflow form initializes offline");}
            finally{foreach(var form in forms)form.Dispose();}
            Console.WriteLine($"PASS {checks} seismic, stage, overwrite and BBS checks; no ETABS attachment.");return 0;
        }
        catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}
