using CSiNET8PluginExample1;
using M=CSiNET8PluginExample1.MeshDesignerEngine;
internal static class MeshDesignerChecks
{
    static void Check(bool ok,string why){if(!ok)throw new Exception(why);}
    static void Reject(Action action,string why){try{action();}catch(ArgumentException){return;}catch(InvalidDataException){return;}throw new Exception("Expected rejection: "+why);}
    static M.Point P(string id,double x,double y,double z=0)=>new(id,new(x,y,z));
    static M.Shell Shell(string id,string kind,M.Point[] p)=>new(id,id,"QA",""+kind,"SEC",0,false,p);
    static M.ModelStamp Stamp()=>new(@"C:\QA\MESH_NOT_FOR_CONSTRUCTION.EDB",new string('A',64),"24.0.0","kN_m_C",true);
    static M.Request Request()=>new(.5,.01,20,4096,[],[],[],[]);
    sealed class Port(M.Scope scope) : M.IReadPort
    {
        public int StampReads,ScopeReads;public bool ChangeStamp,ChangeScope;
        public M.ModelStamp Stamp(){StampReads++;return ChangeStamp&&StampReads>=3?MeshDesignerChecks.Stamp() with{Units="N_mm_C"}:MeshDesignerChecks.Stamp();}
        public M.Scope Read(string id){ScopeReads++;return ChangeScope&&ScopeReads>=2?scope with{NativeStatus="CHANGED"}:scope;}
    }
    static M.Scope Floor()
    {
        var a=P("A",0,0);var b=P("B",4,0);var c=P("C",4,3);var d=P("D",0,3);
        var i=P("I",1,1);var j=P("J",2,1);var k=P("K",2,2);var l=P("L",1,2);
        var s=Shell("S1","Floor",[a,b,c,d]);var h=Shell("H1","Opening",[i,j,k,l]);
        M.Element El(string id,M.Point[] ps)=>new(id,"S1","SEC",ps);
        M.Point n(string id,double x,double y)=>P(id,x,y);
        // Four rectangular ring regions preserving a 1 m2 void. Native nodes may differ from object point identities.
        var e=new[]{El("N1",[n("a",0,0),n("b",4,0),n("e",4,1),n("f",0,1)]),
            El("N2",[n("g",0,2),n("h",4,2),n("c",4,3),n("d",0,3)]),
            El("N3",[n("f",0,1),n("i",1,1),n("l",1,2),n("g",0,2)]),
            El("N4",[n("j",2,1),n("e",4,1),n("h",4,2),n("k",2,2)])};
        return new(s,[a,b,c,d,i,j,k,l],[h],e,[],"synthetic actual mesh observation");
    }
    public static int Run()
    {
        int n=0;
        void Test(string key,Action a){a();Console.WriteLine("OK "+key);n++;}
        try{
            Test("read-only port + exact repeat identity",()=>{
                var p=new Port(Floor());var c=M.ReadVerified(p,"S1");Check(p.StampReads==3&&p.ScopeReads==2,"Read sequence");
                Check(c.Model.Path==Stamp().Path&&c.ScopeSha256.Length==64,"Exact snapshot fingerprint");
                Check(typeof(M.IReadPort).GetMethods().Select(x=>x.Name).Order().SequenceEqual(new[]{"Read","Stamp"}),"Read-only contract");
                Reject(()=>M.ReadVerified(new Port(Floor()){ChangeStamp=true},"S1"),"changed units");
                Reject(()=>M.ReadVerified(new Port(Floor()){ChangeScope=true},"S1"),"changed scope");
                Reject(()=>M.ReadVerified(new Port(Floor()),"S2"),"wrong object");});
            Test("floor opening and actual area",()=>{
                var r=M.Plan(M.ReadVerified(new Port(Floor()),"S1"),Request() with{ProtectedU=[2.5],BandsU=[new(2,3,.25)]});
                Check(Math.Abs(r.Plan.SolidAreaM2-11)<1e-9&&Math.Abs(r.Plan.VoidAreaM2-1)<1e-9,"Area/void");
                Check(r.Plan.U.Contains(2.5),"Protected exact line");
                Check(r.Plan.Cells.SelectMany(c=>c.Corners).Any(p=>p.SourceJoint=="A"),"Source corner retained");
                Check(r.Native is {Elements:4}&&r.Native.Status.StartsWith("NATIVE_AREA_MATCH_ONLY"),"Actual ring area");
                Check(r.Status.Contains("PREVIEW_ONLY"),"No design PASS");});
            Test("vertical wall opening and local U/V",()=>{
                var f=Floor();M.Point Wall(M.Point p)=>p with{P=new(p.P.X,0,p.P.Y)};
                var w=f with{Shell=f.Shell with{Type="Wall",Boundary=f.Shell.Boundary.Select(Wall).ToArray()},
                    Points=f.Points.Select(Wall).ToArray(),Openings=f.Openings.Select(h=>h with{Boundary=h.Boundary.Select(Wall).ToArray()}).ToArray(),
                    Elements=f.Elements.Select(el=>el with{Boundary=el.Boundary.Select(Wall).ToArray()}).ToArray()};
                var r=M.Plan(M.ReadVerified(new Port(w),"S1"),Request());
                Check(Math.Abs(r.Plan.SolidAreaM2-11)<1e-9&&r.Native is {Elements:4},"Vertical wall area/readback");});
            Test("reject stale native parent and opening overlap",()=>{
                var f=Floor();var bad=f with{Elements=[f.Elements[0] with{ObjectId="S2"}]};
                Reject(()=>M.Plan(M.ReadVerified(new Port(bad),"S1"),Request()),"native parent");
                var e=new M.Element("FULL","S1","SEC",f.Shell.Boundary);bad=f with{Elements=[e]};
                Reject(()=>M.Plan(M.ReadVerified(new Port(bad),"S1"),Request()),"native element overlapping opening");});
            Test("reject nonrectangular and coincident physical joints",()=>{
                var f=Floor();var q=f.Shell.Boundary.ToArray();q[2]=q[2] with{P=new(3.5,3,0)};
                Reject(()=>M.Plan(M.ReadVerified(new Port(f with{Shell=f.Shell with{Boundary=q}}),"S1"),Request()),"skewed shell");
                Reject(()=>M.Plan(M.ReadVerified(new Port(f with{Points=f.Points.Append(P("Other",0,0)).ToArray()}),"S1"),Request()),"distinct coincident points");});
            Test("missing native mesh not claimed; allow geometric preview only",()=>{
                var f=Floor() with{Elements=[],NativeStatus="NOT_CHECKED"};
                var r=M.Plan(M.ReadVerified(new Port(f),"S1"),Request());Check(r.Native==null&&r.Plan.Cells.Count>0&&r.Status.Contains("PREVIEW_ONLY"),"Unsolved model preview only");});
            Test("manual rectangle and opening without a model",()=>{
                var p=M.PreviewRectangle(4,3,(1,2,1,2),Request());
                Check(Math.Abs(p.SolidAreaM2-11)<1e-9&&Math.Abs(p.VoidAreaM2-1)<1e-9,"Manual area conservation");
                var cells=MeshDesignerStudioForm.Cells(p);
                Check(cells.Rows.Count==p.Cells.Count&&Math.Abs(cells.Rows.Cast<System.Data.DataRow>().Sum(r=>((double)r[2]-(double)r[1])*((double)r[4]-(double)r[3]))-11)<1e-9,"Export excludes voids");
                Reject(()=>M.PreviewRectangle(4,3,(0,2,1,2),Request()),"boundary opening");
                Reject(()=>M.PreviewRectangle(double.NaN,3,null,Request()),"nonfinite dimension");});
            const string etabs=@"C:\Program Files\Computers and Structures\ETABS 24";
            bool installed=Directory.Exists(etabs);
            if(installed)Test("installed ETABS24 mesh assignment schemas",()=>MeshAssignmentMetadata.VerifyInstalledXml(Path.Combine(etabs,"Table and Field Keys.xml")));
            else Console.WriteLine("NOT CHECKED installed ETABS24 mesh assignment schemas: ETABS 24 is not on this computer");
            Test("four pinned mesh assignment schemas reject drift",()=>{
                foreach(var item in MeshAssignmentMetadata.Expected){
                    Check(MeshAssignmentMetadata.Match(item.Key,item.Value.Version,item.Value.Fields),"Pinned schema matches");
                    Check(!MeshAssignmentMetadata.Match(item.Key,item.Value.Version+1,item.Value.Fields),"Reject version drift");
                }
            });
            Test("archived native zero-count mapping replay and full roster guards",NativeMeshRosterChecks.Run);
            Test("GUI constructs without a host and has no Apply button",()=>{
                using var f=new MeshDesignerStudioForm(null!);
                IEnumerable<System.Windows.Forms.Control> Walk(System.Windows.Forms.Control c)=>new[]{c}.Concat(c.Controls.Cast<System.Windows.Forms.Control>().SelectMany(Walk));
                var buttons=Walk(f).OfType<System.Windows.Forms.Button>().Select(b=>b.Text).ToArray();
                Check(buttons.Order().SequenceEqual(new[]{"Reload area IDs","Use ETABS selection","Preview dimensions","Read model + preview","Copy U/V sizes","Export preview cells + basis…"}.Order()),"Only read-only controls");
            });
            Console.WriteLine($"{n} mesh checks passed{(installed?"":", 1 NOT CHECKED")}; no ETABS host attached.");return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}
