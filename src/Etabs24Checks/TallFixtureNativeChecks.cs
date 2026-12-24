using System.Data;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using CSiNET8PluginExample1;
using ETABSv1;

/// <summary>Disposable test only. Generator owns a pre-saved empty model, writes no original file, never solves.</summary>
internal static class TallFixtureNativeChecks
{
    internal const string PlanSha="00AB6B209FADE612A7C99A19877568552EEB0DC9CB6DC58ADB67B3589DC58109";
    private static string Hash(string path){using var s=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(s));}
    private static void Need(bool ok,string reason){if(!ok)throw new InvalidDataException(reason);}
    private static void C(int code,string op)=>Need(code==0,op+" returned "+code);
    private static bool Eq(double a,double b,double tolerance=1e-7)=>double.IsFinite(a)&&double.IsFinite(b)&&Math.Abs(a-b)<=tolerance;
    private static string S(JsonElement x,string k)=>x.GetProperty(k).GetString()??"";
    private static string[] Strings(JsonElement e)=>e.EnumerateArray().Select(x=>x.GetString()??"").ToArray();
    private static double[] Values(JsonElement e)=>e.EnumerateArray().Select(x=>x.GetDouble()).ToArray();
    private static JsonElement[] Items(JsonElement x,string k)=>x.GetProperty(k).EnumerateArray().ToArray();
    private static string Material(JsonElement plan)=>S(plan.GetProperty("material"),"name");
    private static bool QAPath(string path)=>Path.GetFileNameWithoutExtension(path).Contains("NOT_FOR_CONSTRUCTION",StringComparison.OrdinalIgnoreCase)&&Path.GetExtension(path).Equals(".edb",StringComparison.OrdinalIgnoreCase);
    private static bool NamedSet(string[] actual,string[] expected)=>actual.Length==expected.Length&&actual.Distinct(StringComparer.Ordinal).Count()==actual.Length&&new HashSet<string>(actual,StringComparer.Ordinal).SetEquals(expected);
    private static string Diaphragm(int floor)=>$"QA_DIAPH_{floor:00}";
    private static int Floor(string id)=>int.Parse(id.Split('_')[1],System.Globalization.CultureInfo.InvariantCulture);
    private static bool Cyclic(string[] want,string[] actual)=>actual.Length==want.Length&&Enumerable.Range(0,want.Length).Any(i=>want.SequenceEqual(actual.Skip(i).Concat(actual.Take(i))));
    private static void SingleCase(cSapModel m,string name){
        int n=0;string[] types=[],names=[];double[] scale=[];
        C(m.LoadCases.StaticLinear.GetLoads(name,ref n,ref types,ref names,ref scale),"Read case "+name);
        Need(n==1&&types.SequenceEqual(new[]{"Load"})&&names.SequenceEqual(new[]{name})&&scale.Length==1&&Eq(scale[0],1),"Static case mismatch "+name);
    }
    private sealed record Host(Process Process,cOAPI App,cSapModel Model,string Path,string Sha,long Started)
    {
        internal void Guard(bool locked)
        {
            Need(!Process.HasExited&&Process.StartTime.ToUniversalTime().Ticks==Started&&
                Model.GetModelFilename(true).Equals(Path,StringComparison.OrdinalIgnoreCase)&&Model.GetPresentUnits()==eUnits.kN_m_C&&Model.GetModelIsLocked()==locked,
                "Exact disposable host identity/units/lock changed.");
            Need(Hash(Path).Equals(Sha,StringComparison.OrdinalIgnoreCase),"Saved model changed; stop.");
        }
    }
    private static Host Bind(string pidText,string ticks,string path,string sha,bool locked)
    {
        Need(int.TryParse(pidText,out int pid)&&long.TryParse(ticks,out _),"Invalid PID/ticks.");
        long expected=long.Parse(ticks);path=Path.GetFullPath(path);
        Need(QAPath(path)&&File.Exists(path)&&Hash(path).Equals(sha,StringComparison.OrdinalIgnoreCase),"Require exact saved QA file and matching SHA.");
        var p=Process.GetProcessById(pid);
        Need(p.ProcessName=="ETABS"&&p.MainModule?.FileVersionInfo.ProductMajorPart==24&&p.StartTime.ToUniversalTime().Ticks==expected,"ETABS 24 process identity mismatch.");
        cHelper helper=new Helper(); var app=helper.GetObjectProcess("CSI.ETABS.API.ETABSObject",pid)??throw new InvalidDataException("Cannot attach to exact QA process.");
        var h=new Host(p,app,app.SapModel,path,sha,expected);h.Guard(locked);return h;
    }
    private static JsonDocument Plan(string file){Need(Hash(file)==PlanSha,"Exact fixture manifest SHA mismatch.");return JsonDocument.Parse(File.ReadAllText(file));}
    private static void Blank(cSapModel m,JsonElement p)
    {
        Need(m.PointObj.Count()==0&&m.FrameObj.Count()==0&&m.AreaObj.Count()==0,"Only an empty saved disposable QA model is authorized.");
        int n=0;string[] ids=[];
        C(m.PropMaterial.GetNameList(ref n,ref ids),"Read existing materials");Need(!ids.Contains(Material(p),StringComparer.OrdinalIgnoreCase),"Fixture material exists.");
        C(m.PropFrame.GetNameList(ref n,ref ids),"Read frame properties");Need(!ids.Any(x=>x.StartsWith("QA_",StringComparison.OrdinalIgnoreCase)),"QA frame property already exists.");
        C(m.PropArea.GetNameList(ref n,ref ids),"Read area properties");Need(!ids.Any(x=>x.StartsWith("QA_",StringComparison.OrdinalIgnoreCase)),"QA area property already exists.");
        C(m.LoadPatterns.GetNameList(ref n,ref ids),"Read existing patterns");Need(!ids.Any(x=>x.StartsWith("QA_",StringComparison.OrdinalIgnoreCase)),"QA pattern exists.");
        C(m.LoadCases.GetNameList(ref n,ref ids),"Read existing cases");Need(!ids.Any(x=>x.StartsWith("QA_",StringComparison.OrdinalIgnoreCase)),"QA case exists.");
        C(m.Diaphragm.GetNameList(ref n,ref ids),"Read existing diaphragms");Need(!ids.Any(x=>x.StartsWith("QA_",StringComparison.OrdinalIgnoreCase)),"QA diaphragm exists.");
    }

    internal static int Generate(string[] argv)
    {
        if(argv.Length!=7){Console.Error.WriteLine("Usage --tall-fixture-generate PID StartUtcTicks SavedEmptyQA.EDB BlankSHA PlanJson NewQA.EDB");return 2;}
        bool writeStarted=false;
        try
        {
            using var pd=Plan(argv[5]);var p=pd.RootElement;var h=Bind(argv[1],argv[2],argv[3],argv[4],false);var m=h.Model;
            string output=Path.GetFullPath(argv[6]);Need(QAPath(output)&&!File.Exists(output)&&
              Path.GetDirectoryName(output)!.Equals(Path.GetDirectoryName(h.Path),StringComparison.OrdinalIgnoreCase)&&!output.Equals(h.Path,StringComparison.OrdinalIgnoreCase),"New QA EDB must not exist and must be beside original empty QA model.");
            Blank(m,p);h.Guard(false);
            // Every mutation is in the explicitly approved, still empty, saved QA instance. No initialize/unlock/solve.
            writeStarted=true;
            var stories=Items(p,"stories");string[] names=stories.Select(x=>S(x,"name")).ToArray(),similar=names.Select(_=>"None").ToArray();
            double[] heights=stories.Select(x=>x.GetProperty("height_m").GetDouble()).ToArray(),spliceHeight=names.Select(_=>0d).ToArray();
            bool[] master=names.Select(_=>false).ToArray(),splice=names.Select(_=>false).ToArray();int[] color=names.Select(_=>-1).ToArray();
            C(m.Story.SetStories_2(0,stories.Length,ref names,ref heights,ref master,ref similar,ref splice,ref spliceHeight,ref color),"Create QA story roster");
            ReadStories(m,p);
            var mat=p.GetProperty("material");string material=Material(p);
            C(m.PropMaterial.SetMaterial(material,eMatType.Concrete),"Create synthetic material");
            C(m.PropMaterial.SetMPIsotropic(material,mat.GetProperty("E_kPa").GetDouble(),mat.GetProperty("nu").GetDouble(),0.00001),"Set elastic material");
            C(m.PropMaterial.SetWeightAndMass(material,1,mat.GetProperty("unit_weight_kN_m3").GetDouble()),"Set unit weight (synthetic)");
            foreach(var e in p.GetProperty("sections").EnumerateObject()){
                var val=e.Value;string kind=S(val,"kind");
                if(kind=="ConcreteRectangle")C(m.PropFrame.SetRectangle(e.Name,material,val.GetProperty("h_m").GetDouble(),val.GetProperty("b_m").GetDouble()),"Set frame "+e.Name);
                else if(kind=="ThinShellSlab")C(m.PropArea.SetSlab(e.Name,eSlabType.Slab,eShellType.ShellThin,material,val.GetProperty("t_m").GetDouble()),"Set slab "+e.Name);
                else if(kind=="ThinShellWall")C(m.PropArea.SetWall(e.Name,eWallPropType.Specified,eShellType.ShellThin,material,val.GetProperty("t_m").GetDouble()),"Set wall "+e.Name);
                else throw new InvalidDataException("Unsupported fixture section.");
            }
            for(int k=1;k<=stories.Length;k++)C(m.Diaphragm.SetDiaphragm(Diaphragm(k),true),"Create semirigid "+Diaphragm(k));
            ReadProps(m,p);h.Guard(false);
            foreach(var q in Items(p,"points")){
                string id=S(q,"id"),newName="";var v=Values(q.GetProperty("xyz_m"));
                C(m.PointObj.AddCartesian(v[0],v[1],v[2],ref newName,id,"Global",false,0),"Add point "+id);
                Need(newName==id,"ETABS changed exact point identity "+id+" => "+newName);
                if(q.GetProperty("fixed_base").GetBoolean()){
                    bool[] restraint=[true,true,true,true,true,true];
                    C(m.PointObj.SetRestraint(id,ref restraint,eItemType.Objects),"Fix QA base point "+id);
                }
            }
            foreach(var q in Items(p,"frames")){
                string id=S(q,"id"),newName="";var v=Strings(q.GetProperty("points"));
                C(m.FrameObj.AddByPoint(v[0],v[1],ref newName,S(q,"section"),id),"Add frame "+id);Need(newName==id,"ETABS changed frame identity "+id);
            }
            foreach(var q in Items(p,"areas")){
                string id=S(q,"id"),newName="";var v=Strings(q.GetProperty("points"));
                C(m.AreaObj.AddByPoint(v.Length,ref v,ref newName,S(q,"section"),id),"Add shell "+id);Need(newName==id,"ETABS changed shell identity "+id);
                if(S(q,"section") is "QA_SLAB" or "QA_PODIUM")C(m.AreaObj.SetDiaphragm(id,Diaphragm(Floor(id))),"Set semirigid floor diaphragm "+id);
            }
            foreach(var v in p.GetProperty("expected_single_case_equilibrium").EnumerateObject()){
                string name=v.Name;
                C(m.LoadPatterns.Add(name,name=="QA_MASS"?eLoadPatternType.Dead:eLoadPatternType.Other,0,false),"Create numerical QA pattern "+name);
                C(m.LoadCases.StaticLinear.SetCase(name),"Create numerical linear case "+name);
                string[] type=["Load"],pat=[name];double[] scale=[1];C(m.LoadCases.StaticLinear.SetLoads(name,1,ref type,ref pat,ref scale),"Set static case "+name);SingleCase(m,name);
            }
            foreach(var q in Items(p,"loads")){
                var vals=Values(q.GetProperty("force_kN"));double[] force=[vals[0],vals[1],vals[2],0,0,0];
                C(m.PointObj.SetLoadForce(S(q,"point"),S(q,"pattern"),ref force,true,"Global",eItemType.Objects),"Apply numerical point force");
            }
            bool elements=false,added=false,loads=true;string[] pats=["QA_MASS"];double[] factors=[1];
            C(m.PropMaterial.SetMassSource_1(ref elements,ref added,ref loads,1,ref pats,ref factors),"Set load-only QA mass source");
            C(m.LoadCases.ModalEigen.SetCase("QA_MODAL"),"Create QA eigen modal case");
            C(m.LoadCases.ModalEigen.SetNumberModes("QA_MODAL",60,12),"Set mode limits");
            // Deliberately no unverified response-spectrum writer, no current design-code parameters, no auto solver.
            int count=0;string[] cases=[];bool[] run=[];
            C(m.Analyze.GetRunCaseFlag(ref count,ref cases,ref run),"Read case-run roster");
            Need(count==cases.Length&&count==run.Length,"Incomplete case-run roster.");
            var wanted=p.GetProperty("expected_single_case_equilibrium").EnumerateObject().Select(x=>x.Name).Append("QA_MODAL").ToHashSet(StringComparer.Ordinal);
            Need(wanted.IsSubsetOf(cases),"Missing QA case flag roster.");
            foreach(var name in cases)C(m.Analyze.SetRunCaseFlag(name,wanted.Contains(name),false),"Set QA case flag "+name);
            C(m.Analyze.GetRunCaseFlag(ref count,ref cases,ref run),"Verify case-run roster");
            Need(count==cases.Length&&count==run.Length&&cases.Where((c,i)=>run[i]).ToHashSet(StringComparer.Ordinal).SetEquals(wanted),"Unexpected cases set to run.");
            h.Guard(false); VerifyInput(m,p); h.Guard(false);
            C(m.File.Save(output),"Save new QA model once");
            Need(m.GetModelFilename(true).Equals(output,StringComparison.OrdinalIgnoreCase)&&File.Exists(output)&&Hash(h.Path).Equals(h.Sha,StringComparison.OrdinalIgnoreCase),"Save-as or original QA identity verification failed.");
            Console.WriteLine("QA_GENERATED_NOT_SOLVED: "+output+" SHA256 "+Hash(output));GC.KeepAlive(h.App);return 0;
        }
        catch(Exception e){Console.Error.WriteLine("QA_HOLD: "+e.Message+(writeStarted?" Disposable in-memory model may be partial. Do NOT rerun or save it; inspect first.":" No mutation started."));return 1;}
    }
    private static void ReadStories(cSapModel m,JsonElement p){
        int n=0;double z=double.NaN;string[] ids=[],similar=[];double[] e=[],h=[],sh=[];bool[] master=[],splice=[];int[] color=[];
        C(m.Story.GetStories_2(ref z,ref n,ref ids,ref e,ref h,ref master,ref similar,ref splice,ref sh,ref color),"Read QA stories");
        var wanted=Items(p,"stories");Need(n==wanted.Length&&Eq(z,0)&&ids.Length==n&&e.Length==n&&h.Length==n&&NamedSet(ids,wanted.Select(x=>S(x,"name")).ToArray()),"Story roster mismatch.");
        foreach(var item in wanted){int i=Array.IndexOf(ids,S(item,"name"));Need(i>=0&&Eq(e[i],item.GetProperty("z_m").GetDouble())&&Eq(h[i],item.GetProperty("height_m").GetDouble()),"Story elevation/height mismatch.");}
    }
    private static void ReadProps(cSapModel m,JsonElement p){
        string mat=Material(p);double E=0,nu=0,A=0,G=0,w=0,mm=0;
        C(m.PropMaterial.GetMPIsotropic(mat,ref E,ref nu,ref A,ref G),"Material readback");
        C(m.PropMaterial.GetWeightAndMass(mat,ref w,ref mm),"Weight readback");
        var v=p.GetProperty("material");Need(Eq(E,v.GetProperty("E_kPa").GetDouble(),.01)&&Eq(nu,v.GetProperty("nu").GetDouble())&&Eq(w,v.GetProperty("unit_weight_kN_m3").GetDouble()),"Elastic material mismatch.");
        foreach(var e in p.GetProperty("sections").EnumerateObject()){
            string kind=S(e.Value,"kind"),material="",file="",notes="",guid="";int color=0;double t=0,d=0;
            if(kind=="ConcreteRectangle"){
                C(m.PropFrame.GetRectangle(e.Name,ref file,ref material,ref d,ref t,ref color,ref notes,ref guid),"Frame property "+e.Name);
                Need(material==mat&&Eq(d,e.Value.GetProperty("h_m").GetDouble())&&Eq(t,e.Value.GetProperty("b_m").GetDouble()),"Frame dimensions mismatch "+e.Name);
            }else{
                eShellType shell=default;
                if(kind=="ThinShellSlab"){eSlabType slab=default;C(m.PropArea.GetSlab(e.Name,ref slab,ref shell,ref material,ref t,ref color,ref notes,ref guid),"Slab property "+e.Name);Need(slab==eSlabType.Slab,"Slab type mismatch.");}
                else {eWallPropType wall=default;C(m.PropArea.GetWall(e.Name,ref wall,ref shell,ref material,ref t,ref color,ref notes,ref guid),"Wall property "+e.Name);Need(wall==eWallPropType.Specified,"Wall property type mismatch.");}
                Need(material==mat&&shell==eShellType.ShellThin&&Eq(t,e.Value.GetProperty("t_m").GetDouble()),"Shell material/type/thickness mismatch "+e.Name);
            }
        }
        for(int k=1;k<=20;k++){bool semi=false;C(m.Diaphragm.GetDiaphragm(Diaphragm(k),ref semi),"Diaphragm readback");Need(semi,"Rigid diaphragm substituted.");}
    }
    private static void VerifyInput(cSapModel m,JsonElement p)
    {
        ReadStories(m,p);ReadProps(m,p);
        var pts=Items(p,"points");var frames=Items(p,"frames");var areas=Items(p,"areas");int n=0;string[] actual=[];
        C(m.PointObj.GetNameList(ref n,ref actual),"Point inventory");Need(n==pts.Length&&NamedSet(actual,pts.Select(v=>S(v,"id")).ToArray()),"Point inventory mismatch.");
        C(m.FrameObj.GetNameList(ref n,ref actual),"Frame inventory");Need(n==frames.Length&&NamedSet(actual,frames.Select(v=>S(v,"id")).ToArray()),"Frame inventory mismatch.");
        C(m.AreaObj.GetNameList(ref n,ref actual),"Area inventory");Need(n==areas.Length&&NamedSet(actual,areas.Select(v=>S(v,"id")).ToArray()),"Area inventory mismatch.");
        foreach(var item in pts){
            string id=S(item,"id");double x=0,y=0,z=0,a=0,b=0,c=0;bool adv=false;bool[] restraint=[];
            C(m.PointObj.GetCoordCartesian(id,ref x,ref y,ref z,"Global"),"Point coordinates "+id);
            var xyz=Values(item.GetProperty("xyz_m"));Need(Eq(x,xyz[0])&&Eq(y,xyz[1])&&Eq(z,xyz[2]),"Point coordinate mismatch "+id);
            C(m.PointObj.GetRestraint(id,ref restraint),"Point restraint "+id);Need(restraint.Length==6&&restraint.All(v=>v==item.GetProperty("fixed_base").GetBoolean()),"Point restraint mismatch "+id);
            C(m.PointObj.GetLocalAxes(id,ref a,ref b,ref c,ref adv),"Point axes "+id);Need(!adv&&Eq(a,0)&&Eq(b,0)&&Eq(c,0),"Point axes mismatch "+id);
        }
        foreach(var item in frames){
            string id=S(item,"id"),one="",two="",prop="",auto="";double[] obj=[],sec=[];
            C(m.FrameObj.GetPoints(id,ref one,ref two),"Frame points "+id);Need(Strings(item.GetProperty("points")).SequenceEqual(new[]{one,two}),"Frame oriented connectivity mismatch "+id);
            C(m.FrameObj.GetSection(id,ref prop,ref auto),"Frame section "+id);Need(prop==S(item,"section")&&(string.IsNullOrWhiteSpace(auto)||auto=="None"),"Frame section mismatch "+id);
            C(m.FrameObj.GetModifiers(id,ref obj),"Frame object factors "+id);C(m.PropFrame.GetModifiers(prop,ref sec),"Frame section factors "+prop);
            Need(obj.Length==8&&sec.Length==8&&obj.Concat(sec).All(v=>Eq(v,1)),"Non-unity QA baseline modifiers "+id);
        }
        foreach(var item in areas){
            string id=S(item,"id"),prop="",diaph="";int count=0;string[] corners=[];double[] obj=[],sec=[];
            C(m.AreaObj.GetPoints(id,ref count,ref corners),"Area corners "+id);Need(count==4&&Cyclic(Strings(item.GetProperty("points")),corners),"Area oriented connectivity mismatch "+id);
            C(m.AreaObj.GetProperty(id,ref prop),"Area property "+id);Need(prop==S(item,"section"),"Area section mismatch "+id);
            C(m.AreaObj.GetModifiers(id,ref obj),"Area object factors "+id);C(m.PropArea.GetModifiers(prop,ref sec),"Shell section factors "+prop);
            Need(obj.Length==10&&sec.Length==10&&obj.Concat(sec).All(v=>Eq(v,1)),"Non-unity QA baseline modifiers "+id);
            if(prop is "QA_SLAB" or "QA_PODIUM"){C(m.AreaObj.GetDiaphragm(id,ref diaph),"Area diaphragm "+id);Need(diaph==Diaphragm(Floor(id)),"Diaphragm assignment mismatch "+id);}
        }
        var want=p.GetProperty("loads").EnumerateArray().GroupBy(v=>S(v,"point"),StringComparer.Ordinal)
            .ToDictionary(g=>g.Key,g=>g.ToDictionary(v=>S(v,"pattern"),v=>Values(v.GetProperty("force_kN")),StringComparer.Ordinal),StringComparer.Ordinal);
        int total=0;
        foreach(var point in pts){
            string id=S(point,"id");int count=0;string[] pt=[],pat=[],cs=[];int[] step=[];double[] x=[],y=[],z=[],mx=[],my=[],mz=[];
            C(m.PointObj.GetLoadForce(id,ref count,ref pt,ref pat,ref step,ref cs,ref x,ref y,ref z,ref mx,ref my,ref mz,eItemType.Objects),"Joint load readback "+id);
            want.TryGetValue(id,out var expected);expected??=new(StringComparer.Ordinal);Need(count==expected.Count,"Joint load count mismatch "+id);
            if(count==0)continue;
            Need(new Array[]{pt,pat,cs,step,x,y,z,mx,my,mz}.All(v=>v.Length==count)&&pat.Distinct(StringComparer.Ordinal).Count()==count,"Joint force arrays incomplete or duplicate at "+id);
            for(int i=0;i<count;i++)
                Need(pt[i]==id&&expected.TryGetValue(pat[i],out var q)&&cs[i].Equals("Global",StringComparison.OrdinalIgnoreCase)&&step[i]==0&&Eq(x[i],q[0])&&Eq(y[i],q[1])&&Eq(z[i],q[2])&&Eq(mx[i],0)&&Eq(my[i],0)&&Eq(mz[i],0),"Joint force mismatch "+id+"/"+pat[i]);
            total+=count;
        }
        Need(total==400,"QA point force roster mismatch.");
        foreach(var v in p.GetProperty("expected_single_case_equilibrium").EnumerateObject()){double w=0;C(m.LoadPatterns.GetSelfWTMultiplier(v.Name,ref w),"Read self weight "+v.Name);Need(Eq(w,0),"Nonzero QA pattern self weight.");SingleCase(m,v.Name);}
        bool ele=false,add=false,loads=false;int num=0;string[] pats=[];double[] fac=[];
        C(m.PropMaterial.GetMassSource_1(ref ele,ref add,ref loads,ref num,ref pats,ref fac),"Mass source readback");
        Need(!ele&&!add&&loads&&num==1&&pats.SequenceEqual(new[]{"QA_MASS"})&&fac.Length==1&&Eq(fac[0],1),"QA load-only mass source mismatch.");
        Console.WriteLine("QA_INPUT parity: exact stories, material/properties, 597 points, 1228 frames, 568 shells, 400 joint loads, base restraints, semirigid diaphragms and unity modifier source. Other load families and active named mass source association still require independent review.");
    }

    internal static int Read(string[] a)
    {
        if(a.Length!=10){Console.Error.WriteLine("Usage --tall-fixture-read PID StartUtcTicks ExactSavedQA.EDB SolvedSHA PlanJson Modal RSX|- RSY|- NamedMassSource|-");return 2;}
        try{
            using var plan=Plan(a[5]);var p=plan.RootElement;var host=Bind(a[1],a[2],a[3],a[4],true);var m=host.Model;
            VerifyInput(m,p);host.Guard(true);
            int n=0;string[] cs=[];int[] states=[];C(m.Analyze.GetCaseStatus(ref n,ref cs,ref states),"QA analysis statuses");var finished=TallLiveEvidence.Finished(n,cs,states);
            foreach(var v in p.GetProperty("expected_single_case_equilibrium").EnumerateObject()){
                string name=v.Name;Need(finished.Contains(name),"Required case is not Finished "+name);
                bool selected=false;C(m.Results.Setup.GetCaseSelectedForOutput(name,ref selected),"Current output selection");Need(selected,"Select case for output; reader never writes "+name);
                int count=0;string[] cases=[],st=[];double[] step=[],fx=[],fy=[],fz=[],mx=[],my=[],mz=[];double gx=0,gy=0,gz=0;
                C(m.Results.BaseReact(ref count,ref cases,ref st,ref step,ref fx,ref fy,ref fz,ref mx,ref my,ref mz,ref gx,ref gy,ref gz),"Signed base reactions "+name);
                int[] idx=TallTypedResults.ExactRows(name,count,cases,st,step);Need(idx.Length==1&&new Array[]{fx,fy,fz,mx,my,mz}.All(vv=>vv.Length==count),"Need exact unique single-step reaction "+name);
                int k=idx[0];double[] force=[fx[k],fy[k],fz[k]],mom=[mx[k]+gy*fz[k]-gz*fy[k],my[k]+gz*fx[k]-gx*fz[k],mz[k]+gx*fy[k]-gy*fx[k]];
                var ef=Values(v.Value.GetProperty("support_reaction_F_kN"));var em=Values(v.Value.GetProperty("support_reaction_M_about_origin_kNm"));
                Need(force.Zip(ef,(x,y)=>Eq(x,y,Math.Max(.05,.002*Math.Abs(y)))).All(x=>x)&&mom.Zip(em,(x,y)=>Eq(x,y,Math.Max(.05,.002*Math.Abs(y)))).All(x=>x),"Signed equilibrium outside tolerance "+name);
                Console.WriteLine(name+" QA equilibrium F=["+string.Join(",",force)+"]; M_origin=["+string.Join(",",mom)+"]");
            }
            if(a[9]!="-"){
                int count=0;string[] e=[],s=[];double[] u1=[],u2=[],u3=[],r1=[],r2=[],r3=[];
                C(m.Results.AssembledJointMass_1(a[9],"All",eItemTypeElm.GroupElm,ref count,ref e,ref s,ref u1,ref u2,ref u3,ref r1,ref r2,ref r3),"Read specified assembled mass");
                Need(count>0&&new Array[]{e,s,u1,u2,u3,r1,r2,r3}.All(x=>x.Length==count)&&s.All(x=>x==a[9])&&e.Distinct().Count()==count&&u1.Concat(u2).Concat(u3).All(x=>double.IsFinite(x)&&x>=0),"Named assembled mass roster ambiguous.");
                double want=p.GetProperty("mass_source").GetProperty("expected_tonnes_if_g_9_80665").GetDouble();
                Need(Eq(u1.Sum(),want,.005*want)&&Eq(u2.Sum(),want,.005*want),"Horizontal assembled mass differs from weight/g, review units and analysis element axes.");
                Console.WriteLine($"Named horizontal mass readback U1={u1.Sum():F5}, U2={u2.Sum():F5}; target {want:F5} kN-s²/m; modal association still review.");
            }else Console.WriteLine("NOT_CHECKED named assembled mass; no source guessed.");
            host.Guard(true);
            var rows=TallSetupNativeAudit.Read(m,a[6],[(a[7]=="-"?"":a[7],"X"),(a[8]=="-"?"":a[8],"Y")]);
            foreach(DataRow r in rows.Rows)Console.WriteLine(string.Join("\t",r.ItemArray));
            host.Guard(true);GC.KeepAlive(host.App);
            Console.WriteLine("QA numerical verification only. Code/analysis/variant qualification remains NOT CHECKED.");
            return rows.Rows.Cast<DataRow>().Any(r=>Convert.ToString(r["Result"])=="NOT_CHECKED")||a[9]=="-"?3:0;
        }catch(Exception e){Console.Error.WriteLine("QA_HOLD: "+e.Message);return 1;}
    }
}
