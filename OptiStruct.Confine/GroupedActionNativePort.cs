using System.Data;
using System.Globalization;
using System.Text.Json;
using ETABSv1;
using static CSiNET8PluginExample1.GroupedActionImport;
namespace CSiNET8PluginExample1;
/// <summary>Only existing documented typed read APIs. Does not set output selection, flags, lock, save or run analysis.</summary>
internal sealed class GroupedActionNativePort:IReadPort
{
    private readonly cSapModel model;
    internal GroupedActionNativePort(cSapModel model)=>this.model=model;
    private static void Need(bool ok,string text){if(!ok)throw new InvalidDataException("Grouped action read NOT CHECKED: "+text);}
    private static void Check(int code,string text)=>Need(code==0,text+" (CSI "+code+")");
    private static void ArrayCheck(int n,params Array[] arrays)=>Need(n>0&&n<=200000&&arrays.All(a=>a!=null&&a.Length==n),"Missing or oversized typed result arrays.");
    private CaseState[] Cases(string[] requested)
    {
        int n=0;string[] names=[];int[] states=[];
        Check(model.Analyze.GetCaseStatus(ref n,ref names,ref states),"Read case statuses");
        var finished=TallLiveEvidence.Finished(n,names,states);
        return requested.Select(name=>{
            eLoadCaseType kind=default;int subtype=0;bool selected=false;
            Check(model.LoadCases.GetTypeOAPI(name,ref kind,ref subtype),"Case type "+name);
            Check(model.Results.Setup.GetCaseSelectedForOutput(name,ref selected),"Output case selection "+name);
            return new CaseState(name,kind==eLoadCaseType.LinearStatic,finished.Contains(name),selected);
        }).ToArray();
    }
    private Entity Column(Target t,Mapping mp,ReportSource stamp,GravityUnits u,ref bool? emptyTable)
    {
        var id=mp.NativeId;string label="",story="",sec="",mat="",i="",j="",pier="";
        eFrameDesignOrientation orientation=default;double width=0,depth=0;double[] axes=[];
        Check(model.FrameObj.GetDesignOrientation(id,ref orientation),"Column orientation "+id);
        Check(model.FrameObj.GetLabelFromName(id,ref label,ref story),"Column story "+id);
        Check(model.FrameObj.GetPoints(id,ref i,ref j),"Column endpoints "+id);
        Check(model.FrameObj.GetPier(id,ref pier),"Column pier ownership "+id);
        Need(orientation==eFrameDesignOrientation.Column&&story==t.Story&&i!=j&&(string.IsNullOrWhiteSpace(pier)||pier.Equals("None",StringComparison.OrdinalIgnoreCase)),"Not an independent column at exact story: "+id);
        string problem=ColumnPicker.ReadSection(model,id,u.Metres*1000,ref sec,ref mat,ref width,ref depth,ref emptyTable);
        Need(problem=="","Actual rectangular concrete section unavailable: "+problem);
        Check(model.FrameObj.GetTransformationMatrix(id,ref axes,true),"Local axis matrix "+id);
        var topology=new GeometricTopologyAnalyzer(model,u);var a=topology.ReadPoint(i);var b=topology.ReadPoint(j);
        double height=Math.Abs(b.Z-a.Z)*1000;
        Need(height>0&&Math.Abs(b.X-a.X)*1000<=.001&&Math.Abs(b.Y-a.Y)*1000<=.001,"Only actual vertical column supported.");
        return new(t.Member,id,story,"Column",["frame:"+id],width,depth,height,a.Z<b.Z,axes,
            JsonSerializer.Serialize(new{Section=sec,Material=mat,Label=label,WidthMm=width,DepthMm=depth,NativeI=a,NativeJ=b,LengthMm=height,stamp.Units}));
    }
    private Entity Pier(Target t,Mapping mp,DataTable props,ReportSource stamp)
    {
        var id=mp.NativeId;int n=0;string[] areas=[],frames=[];
        Check(model.AreaObj.GetNameListOnStory(t.Story,ref n,ref areas),"List story areas "+t.Story);
        Need(n>=0&&n==areas.Length&&areas.Distinct(StringComparer.Ordinal).Count()==n,"Ambiguous story area roster.");
        List<string> physical=[];
        foreach(string a in areas)
        {
            string pier="";Check(model.AreaObj.GetPier(a,ref pier),"Area pier ownership "+a);
            if(pier!=id)continue;
            bool opening=false;eAreaDesignOrientation type=default;Check(model.AreaObj.GetOpening(a,ref opening),"Area opening "+a);
            Check(model.AreaObj.GetDesignOrientation(a,ref type),"Area wall orientation "+a);
            Need(!opening&&type==eAreaDesignOrientation.Wall,"Pier has non-wall or opening area.");
            physical.Add("area:"+a);
        }
        Check(model.FrameObj.GetNameListOnStory(t.Story,ref n,ref frames),"List story frames "+t.Story);
        Need(n>=0&&n==frames.Length&&frames.Distinct(StringComparer.Ordinal).Count()==n,"Ambiguous story frame roster.");
        foreach(string f in frames){string p="";Check(model.FrameObj.GetPier(f,ref p),"Frame pier ownership "+f);Need(p!=id,"Mixed frame/wall pier is not this bounded whole-wall scope: "+id);}
        Need(physical.Count>0,"Exact pier has no verified wall area objects.");
        var ang=props.Columns.Cast<DataColumn>().Where(c=>c.ColumnName.Contains("AxisAngle",StringComparison.OrdinalIgnoreCase)).ToArray();
        Need(ang.Length==1,"Ambiguous pier axis angle column.");
        string unit=Convert.ToString(ang[0].ExtendedProperties["unit"])??"";
        Need(new[]{"deg","degree","degrees","°"}.Contains(unit.Trim(),StringComparer.OrdinalIgnoreCase),"Pier axis angle unit not verified.");
        var rows=props.AsEnumerable().Where(r=>AnalysisTables.Required(r,"Story")==t.Story&&AnalysisTables.Required(r,"Pier")==id).ToArray();
        Need(rows.Length==1,"Exact story pier section properties missing or ambiguous.");
        double angle=AnalysisTables.Value(rows[0],ang[0].ColumnName);Need(double.IsFinite(angle),"Invalid pier angle.");
        return new(t.Member,id,t.Story,"WallPier",physical.Order(StringComparer.Ordinal).ToArray(),t.Width,t.Depth,0,true,[angle],
            JsonSerializer.Serialize(new{Pier=id,t.Story,AxisAngleDegrees=angle,PhysicalWalls=physical.Order(),Scope="Exact reviewed roster and angle; supplied full-wall assembly dimensions are not independently re-derived from native pier section.",stamp.Units}));
    }
    public Observation Read(Target[] targets,Mapping[] maps,string[] cases)
    {
        var stamp=ReportSource.Read(model);Need(stamp.Locked&&stamp.DiskSha256.Length==64,"Save locked analyzed model first.");
        var initial=Cases(cases);Need(initial.All(c=>c.LinearStatic&&c.Finished&&c.Selected),"Select only requested Finished linear static cases in ETABS; this reader never alters selection.");
        var u=GravityUnits.From(model.GetPresentUnits());double mm=u.Metres*1000,force=u.Kilonewtons,moment=force*u.Metres;
        bool? emptyTable=null;
        var entities=new List<Entity>();var rows=new List<Raw>();DataTable? props=targets.Any(t=>t.Kind=="WallPier")?AnalysisTables.Read(model,"Pier Section Properties"):null;
        foreach(var t in targets)
        {
            var map=maps.Single(m=>m.Member==t.Member);var e=t.Kind=="Column"?Column(t,map,stamp,u,ref emptyTable):Pier(t,map,props!,stamp);
            entities.Add(e);
            if(t.Kind!="Column")continue;
            int n=0;string[] objs=[],elm=[],c=[],step=[];double[] x=[],y=[],num=[],p=[],v2=[],v3=[],tor=[],m2=[],m3=[];
            Check(model.Results.FrameForce(e.NativeId,eItemTypeElm.ObjectElm,ref n,ref objs,ref x,ref elm,ref y,ref c,ref step,ref num,ref p,ref v2,ref v3,ref tor,ref m2,ref m3),"FrameForce "+e.NativeId);
            ArrayCheck(n,objs,x,elm,y,c,step,num,p,v2,v3,tor,m2,m3);Need(objs.All(o=>o==e.NativeId),"FrameForce returned foreign member.");
            for(int i=0;i<n;i++)if(cases.Contains(c[i],StringComparer.Ordinal))
                rows.Add(new(t.Member,e.NativeId,c[i],step[i]??"",num[i],"Native station",x[i]*mm,elm[i],p[i]*force,v2[i]*force,v3[i]*force,tor[i]*moment,m2[i]*moment,m3[i]*moment));
        }
        if(props!=null)
        {
            int n=0;string[] stories=[],piers=[],c=[],loc=[];double[] p=[],v2=[],v3=[],tor=[],m2=[],m3=[];
            Check(model.Results.PierForce(ref n,ref stories,ref piers,ref c,ref loc,ref p,ref v2,ref v3,ref tor,ref m2,ref m3),"PierForce");
            ArrayCheck(n,stories,piers,c,loc,p,v2,v3,tor,m2,m3);
            foreach(var e in entities.Where(e=>e.Kind=="WallPier"))
                for(int i=0;i<n;i++)if(stories[i]==e.Story&&piers[i]==e.NativeId&&cases.Contains(c[i],StringComparer.Ordinal))
                    rows.Add(new(e.Member,e.NativeId,c[i],"",0,loc[i],null,"PierForce has no step array: verified single static case",p[i]*force,v2[i]*force,v3[i]*force,tor[i]*moment,m2[i]*moment,m3[i]*moment));
        }
        Need(emptyTable!=true||MaterialOverrideEvidence.NativeEmptyFrameTable(model),"Material overwrite evidence changed during read.");
        Need(stamp==ReportSource.Read(model)&&initial.SequenceEqual(Cases(cases)),"Model or selected case states changed during read.");
        return new(JsonSerializer.Serialize(stamp),stamp.DiskSha256,stamp.Locked,initial,entities.ToArray(),
            rows.OrderBy(r=>r.Member,StringComparer.Ordinal).ThenBy(r=>r.Case,StringComparer.Ordinal).ThenBy(r=>r.Location,StringComparer.Ordinal).ThenBy(r=>r.StationMm).ThenBy(r=>r.Element,StringComparer.Ordinal).ThenBy(r=>r.Step).ToArray());
    }
}
