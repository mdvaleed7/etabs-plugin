using System.Data;
using CSiNET8PluginExample1;
using static CSiNET8PluginExample1.SeismicReviewEngine;
internal static class RecoveryMergeChecks { internal static void Run(){int n=0;void Check(bool ok,string msg){if(!ok)throw new Exception(msg);n++;} bool GeometryNear(double a,double b)=>Math.Abs(a-b)<1e-6;
        var square=new (double X,double Y)[]{(0,0),(2,0),(2,2),(0,2)};
        var shifted=new (double X,double Y)[]{(1,0),(3,0),(3,2),(1,2)};
        var hole=new (double X,double Y)[]{(1,0),(2,0),(2,1),(1,1)};
        Check(GeometryNear(CSiNET8PluginExample1.WallDensityGeometry.FloorArea([(square,false),(shifted,false),(hole,true)]),5),
            "overlapping floors unioned before opening subtraction");
        var crossed=new Wall[]{new("X",4,0,.2,-2,0),new("Y",0,2,.2,0,0)};
        var owned=CSiNET8PluginExample1.WallDensityGeometry.OwnedAreas(crossed);
        Check(GeometryNear(owned[0],.79)&&GeometryNear(owned[1],.39),"centered wall overlap shared once");
        try{CSiNET8PluginExample1.WallDensityGeometry.OwnedAreas([crossed[0],crossed[1],crossed[0] with{Name="Duplicate"}]);
            Check(false,"triple overlap accepted");}catch(InvalidDataException){n++;}
        var shear=CSiNET8PluginExample1.SignedShearPartition.Sum("EQ","0",15,[new("C1",false,"EQ","0",40),
            new("C2",false,"EQ","0",-10),new("P1",true,"EQ","0",-15)]);
        Check(shear==(30d,-15d,15d,0d)&&CSiNET8PluginExample1.SignedShearPartition.BottomFrame(10,5,.6,.8,1)==-10,
            "signed concurrent shear and bottom face projection");
        try{CSiNET8PluginExample1.SignedShearPartition.Sum("EQ","0",15,[new("C1",false,"EQ","1",15)]);
            Check(false,"different shear step accepted");}catch(InvalidDataException){n++;}
        try{CSiNET8PluginExample1.SignedShearPartition.Sum("EQ","0",15,[new("C1",false,"EQ","0",10),new("c1",false,"EQ","0",5)]);
            Check(false,"duplicate shear member accepted");}catch(InvalidDataException){n++;}
        string[] massFields=["Name","IsDefault","IncLateral","IncVertical","LumpMass","SourceSelf","SourceAdded","SourceLoads","MoveMass","RatioX","RatioY","LoadPattern","Multiplier"];
        string[][] massRows=[["M1","Yes","Yes","No","Yes","Yes","No","Yes","No","1","1","DEAD","1"],
            ["M2","No","Yes","No","Yes","No","No","Yes","No","1","1","LIVE","0.25"]];
        var massReview=CSiNET8PluginExample1.NamedMassReview.Review(massFields,massRows,new Dictionary<string,double>{{"DEAD",1},{"LIVE",0}});
        Check(massReview.Rows[0]["Review"].ToString()!.Contains("overlaps")&&massReview.Rows[1]["Review"].ToString()=="Observed only",
            "named mass self-weight overlap and separate factors");
        try{CSiNET8PluginExample1.NamedMassReview.Review(massFields,[massRows[0],massRows[0]],new Dictionary<string,double>{{"DEAD",1}});
            Check(false,"duplicate mass term accepted");}catch(InvalidDataException){n++;}

        var nativeTable=new DataTable();
        nativeTable.Columns.Add("ETABS table");
        foreach(string c in massFields)nativeTable.Columns.Add(c);
        foreach(string[] row in massRows)nativeTable.Rows.Add(new[]{"Mass Source Definitions"}.Concat(row).ToArray());
        var native=NamedMassPlanning.Read(nativeTable,new Dictionary<string,double>{{"DEAD",1},{"LIVE",0}});
        Check(native.Length==2&&native[0].Elements&&native[1].NativeOptions.Contains("ratiox=1"),"native schema recognized");
        var digest=NamedMassPlanning.Digest(native[1]);
        nativeTable.Rows[1]["RatioX"]="2";
        var changed=NamedMassPlanning.Read(nativeTable,new Dictionary<string,double>{{"DEAD",1},{"LIVE",0}});
        Check(digest!=NamedMassPlanning.Digest(changed[1]),"native option participates in spectrum identity");
        var clone=changed[1] with{Name="M3",NativeOptions=""};
        Check(NamedMassPlanning.Plan(changed,"M2",clone,true).After.Single(x=>x.Name=="M3").NativeOptions==changed[1].NativeOptions,"native options preserved rather than reset");
        nativeTable.Columns.Remove("RatioY");
        try{NamedMassPlanning.Read(nativeTable,new Dictionary<string,double>{{"DEAD",1},{"LIVE",0}});Check(false,"partial native options accepted");}catch(InvalidDataException){n++;}
Console.WriteLine($"PASS {n} recovery-branch and integrated source checks.");}}
