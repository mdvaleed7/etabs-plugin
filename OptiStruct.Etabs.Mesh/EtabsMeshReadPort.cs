using ETABSv1;
using System.Security.Cryptography;
using M=CSiNET8PluginExample1.MeshDesignerEngine;
namespace CSiNET8PluginExample1;
internal sealed class EtabsMeshReadPort(cSapModel model) : M.IReadPort
{
    private static void Need(bool x,string why){if(!x)throw new InvalidDataException(why);}
    private static void Ok(int code,string op)=>Need(code==0,$"{op}: ETABS returned {code}.");
    private static bool Names(string[]? ids,int n,int cap)=>ids is not null&&n>=0&&n<=cap&&ids.Length==n&&
        ids.All(x=>!string.IsNullOrWhiteSpace(x))&&ids.Distinct(StringComparer.Ordinal).Count()==n;
    public M.ModelStamp Stamp()
    {
        string file=model.GetModelFilename(true),version="";double number=0;
        Ok(model.GetVersion(ref version,ref number),"GetVersion");
        Need(!string.IsNullOrWhiteSpace(version)&&version.StartsWith("24",StringComparison.Ordinal),"Only installed ETABS 24 preview adapter is qualified at signature level.");
        Need(!string.IsNullOrWhiteSpace(file)&&Path.IsPathFullyQualified(file)&&File.Exists(file),"Save the intended working model first. Preview never saves it.");
        var before=new FileInfo(file);long bytes=before.Length;DateTime time=before.LastWriteTimeUtc;
        string hash;using(var f=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))hash=Convert.ToHexString(SHA256.HashData(f));
        var after=new FileInfo(file);Need(after.Length==bytes&&after.LastWriteTimeUtc==time,"Saved model changed while hashing.");
        var unit=model.GetPresentUnits();_=GravityUnits.From(unit);
        return new(Path.GetFullPath(file),hash,version,unit.ToString(),model.GetModelIsLocked());
    }
    internal string[] AreaNames()
    {
        int n=0;string[] ids=[];
        Ok(model.AreaObj.GetNameList(ref n,ref ids),"AreaObj.GetNameList");
        Need(Names(ids,n,12000),"Area roster missing or exceeds preview cap (12,000).");
        return ids.Order(StringComparer.Ordinal).ToArray();
    }
    internal string SelectedArea()
    {
        int n=0;int[] types=[];string[] ids=[];
        Ok(model.SelectObj.GetSelected(ref n,ref types,ref ids),"SelectObj.GetSelected");
        Need(n>=0&&n<=50000&&types?.Length==n&&ids?.Length==n,"Incomplete selection.");
        var areas=ids.Where((_,i)=>types[i]==5).ToArray();
        Need(areas.Length==1&&!string.IsNullOrWhiteSpace(areas[0]),"Select exactly one ETABS area.");
        return areas[0];
    }
    public M.Scope Read(string exactArea)
    {
        using var selection=new KeepSelection(model); // so Read can be pressed again for the same area
        var unit=model.GetPresentUnits();double factor=GravityUnits.From(unit).Metres;
        int np=0;string[] pids=[];double[] x=[],y=[],z=[];
        Ok(model.PointObj.GetAllPoints(ref np,ref pids,ref x,ref y,ref z,"Global"),"PointObj.GetAllPoints");
        Need(Names(pids,np,50000)&&x?.Length==np&&y?.Length==np&&z?.Length==np,"Invalid or over-cap physical point roster (50,000).");
        var ps=Enumerable.Range(0,np).Select(i=>new M.Point(pids[i],new(x![i]*factor,y![i]*factor,z![i]*factor))).OrderBy(p=>p.Id,StringComparer.Ordinal).ToArray();
        Need(ps.All(p=>p.P.Finite),"Nonfinite physical point coordinates.");
        var pd=ps.ToDictionary(p=>p.Id,StringComparer.Ordinal);
        M.Point[] Corners(string id){
            int n=0;string[] pts=[];Ok(model.AreaObj.GetPoints(id,ref n,ref pts),"AreaObj.GetPoints "+id);
            Need(n>=3&&Names(pts,n,256)&&pts.All(pd.ContainsKey),"Area point identities unavailable: "+id);
            return pts.Select(name=>pd[name]).ToArray();
        }
        var ids=AreaNames();Need(ids.Contains(exactArea,StringComparer.Ordinal),"Exact selected unique area not found.");
        bool open=false;Ok(model.AreaObj.GetOpening(exactArea,ref open),"AreaObj.GetOpening");
        Need(!open,"Select a solid floor or wall, not the opening object.");
        string label="",story="",property="";eAreaDesignOrientation ori=default;double angle=0;bool advanced=false;
        Ok(model.AreaObj.GetLabelFromName(exactArea,ref label,ref story),"AreaObj.GetLabelFromName");
        Ok(model.AreaObj.GetDesignOrientation(exactArea,ref ori),"AreaObj.GetDesignOrientation");
        Ok(model.AreaObj.GetProperty(exactArea,ref property),"AreaObj.GetProperty");
        Ok(model.AreaObj.GetLocalAxes(exactArea,ref angle,ref advanced),"AreaObj.GetLocalAxes");
        Need(!string.IsNullOrWhiteSpace(property)&&double.IsFinite(angle)&&ori is eAreaDesignOrientation.Floor or eAreaDesignOrientation.Wall,"Only floor/wall shell with verified property and axes.");
        var shell=new M.Shell(exactArea,label,story,ori.ToString(),property,angle,advanced,Corners(exactArea));
        // Explicit opening flags are read across the bounded model roster, not inferred from orientation or names.
        var openings=new List<M.Shell>();
        foreach(string id in ids){
            bool isOpening=false;Ok(model.AreaObj.GetOpening(id,ref isOpening),"AreaObj.GetOpening "+id);
            if(isOpening)openings.Add(new(id,"","","Opening","",0,false,Corners(id)));
        }
        var settings=new List<M.TableEvidence>{
            Table(ori==eAreaDesignOrientation.Floor?"Analysis Options - Automatic Mesh Settings for Floors":"Analysis Options - Automatic Rectangular Mesh Options for Walls",null),
            Table(ori==eAreaDesignOrientation.Floor?"Area Assignments - Floor Auto Mesh Options":"Area Assignments - Wall Auto Mesh Options",exactArea),
            Table(ori==eAreaDesignOrientation.Floor?"Floor Object Curved Edge Data":"Wall Object Curve Data",exactArea)};
        Need(settings[2].Rows.Count==0,"Native curved edge/wall data found. Rectangular chord preview blocked.");
        M.Element[] elements=[];string state;
        if(!model.GetModelIsLocked())state="NOT_CHECKED — model not locked/analysed.";
        else try{
            int nc=0;string[] cases=[];int[] statuses=[];Ok(model.Analyze.GetCaseStatus(ref nc,ref cases,ref statuses),"Analyze.GetCaseStatus");
            Need(Names(cases,nc,10000)&&statuses?.Length==nc&&statuses.Contains(4),"No complete finished analysis case.");
            var native=Native(shell,factor);elements=native.Elements;state=elements.Length>0?"NATIVE_MESH_READ_ONLY - "+native.Evidence+"; any finished case, check-specific convergence NOT_CHECKED":"NOT_CHECKED - no native mesh elements.";
        }catch(Exception ex){state="NOT_CHECKED — "+ex.Message;}
        Need(model.GetPresentUnits()==unit,"Present units changed during read.");
        return new(shell,ps,openings.ToArray(),elements,settings.ToArray(),state);
    }
    private (M.Element[] Elements,string Evidence) Native(M.Shell shell,double factor)
    {
        string id=shell.Id;int n=0;string[] ids=[];Ok(model.AreaObj.GetElm(id,ref n,ref ids),"AreaObj.GetElm");
        NativeMeshRoster.Resolution? corroborated=null;
        if(n==0&&ids is {Length:>0}){
            // ETABS24 live witness: successful GetElm returned n=0 with 16 slab and 1 wall names.
            // Do not substitute array length blindly; corroborate complete analysis roster and exact mapping.
            int gn=0;string[] global=[];Ok(model.AreaElm.GetNameList(ref gn,ref global),"AreaElm.GetNameList");
            int mv=0,nf=0;string[] mk=[],mn=[],md=[],mu=[];bool[] mi=[];
            Ok(model.DatabaseTables.GetAllFieldsInTable(NativeMeshRoster.TableKey,ref mv,ref nf,ref mk,ref mn,ref md,ref mu,ref mi),"Mapping metadata");
            Need(nf==mk.Length&&mu.Length==nf&&mu.All(string.IsNullOrEmpty),"Unexpected native mapping metadata units/shape.");
            int tv=0,nr=0;string[] request=[],fields=[],data=[];
            Ok(model.DatabaseTables.GetTableForDisplayArray(NativeMeshRoster.TableKey,ref request,"All",ref tv,ref fields,ref nr,ref data),"Native element mapping table");
            corroborated=NativeMeshRoster.ResolveZero(shell,n,ids,gn,global,mv,mk,mi,tv,fields,nr,data);
            ids=corroborated.Ids;
        }else Need(Names(ids,n,4096),"Native element roster invalid or over 4,096 readback cap.");
        var points=new Dictionary<string,M.Point>(StringComparer.Ordinal);
        M.Point Point(string name){
            if(points.TryGetValue(name,out var cached))return cached;
            double x=0,y=0,z=0;string src="";int srcType=0;
            Ok(model.PointElm.GetCoordCartesian(name,ref x,ref y,ref z,"Global"),"PointElm.GetCoordCartesian");
            int ret=model.PointElm.GetObj(name,ref src,ref srcType); // mesh-only points need not map to physical objects
            var p=new M.Point(name,new(x*factor,y*factor,z*factor),ret==0?src:null,ret==0?srcType:null);
            Need(p.P.Finite,"Nonfinite native point coordinate.");return points[name]=p;
        }
        var result=ids.Order(StringComparer.Ordinal).Select(e=>{
            string parent="",property="";int count=0;string[] pn=[];
            Ok(model.AreaElm.GetObj(e,ref parent),"AreaElm.GetObj");
            Ok(model.AreaElm.GetProperty(e,ref property),"AreaElm.GetProperty");
            Ok(model.AreaElm.GetPoints(e,ref count,ref pn),"AreaElm.GetPoints");
            Need(count is 3 or 4&&Names(pn,count,4)&&parent==id,"Native element source or boundary inconsistent.");
            if(corroborated is not null)NativeMeshRoster.VerifyTyped(corroborated,e,parent,property,shell,pn);
            return new M.Element(e,parent,property,pn.Select(Point).ToArray());
        }).ToArray();
        return (result,corroborated is null?"direct typed roster":"zero reported count corroborated by complete global read-only mapping, typed source/property/points");
    }
    private M.TableEvidence Table(string key,string? area)
    {
        int version=0,n=0;string[] keys=[],names=[],descriptions=[],units=[];bool[] importable=[];
        int rc=model.DatabaseTables.GetAllFieldsInTable(key,ref version,ref n,ref keys,ref names,ref descriptions,ref units,ref importable);
        if(rc!=0||!Names(keys,n,256)||units?.Length!=n||importable?.Length!=n)
            return new(key,null,[],[],[],[],$"NOT_CHECKED — metadata code {rc}.");
        if(!MeshAssignmentMetadata.Match(key,version,keys))return new(key,version,keys,units!,importable!,[],"METADATA_MISMATCH — installed schema differs; no default or writable payload inferred.");
        int tableVersion=0,num=0;string[] request=[],included=[],data=[];
        rc=model.DatabaseTables.GetTableForDisplayArray(key,ref request,"All",ref tableVersion,ref included,ref num,ref data);
        if(rc!=0||!Names(included,included?.Length??-1,256)||included.Length==0||num<0||num>15000||data?.LongLength!=(long)num*included.Length||tableVersion!=version||included.Any(k=>!keys.Contains(k)))
            return new(key,version,keys,units!,importable!,[],$"METADATA_ONLY — display read unavailable/code {rc}; no default assumed.");
        int index=Array.IndexOf(included,"UniqueName");
        if(area is not null&&index<0)
            return new(key,version,keys,units!,importable!,[],"METADATA_ONLY — exact unique-name field not returned.");
        var rows=Enumerable.Range(0,num).Select(i=>data!.Skip(i*included.Length).Take(included.Length).ToArray())
            .Where(row=>area is null||row[index]==area).ToArray();
        // Present the actual display field order, properly mapping units/import flags by key.
        return new(key,version,included,included.Select(k=>units![Array.IndexOf(keys,k)]).ToArray(),included.Select(k=>importable![Array.IndexOf(keys,k)]).ToArray(),rows,
            rows.Length>0?"DISPLAY_ROWS_OBSERVED_ONLY — no writer qualification":"NO_EXPLICIT_ROWS — no default inferred.");
    }
}
