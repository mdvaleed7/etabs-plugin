using ETABSv1;
using System.Text.Json;
using static CSiNET8PluginExample1.SlabNativeStripReview;
namespace CSiNET8PluginExample1;

/// <summary>Read-only CSI design envelopes; no design/analysis run, assignment, save or selection change.</summary>
internal sealed class SlabNativeStripPort(cSapModel model)
{
    static void Need(bool yes,string reason){if(!yes)throw new InvalidDataException("Native strip import NOT CHECKED: "+reason);}
    static void Check(int rc,string label)=>Need(rc==0,label+" CSI rc="+rc);
    static void Exact(int n,params Array[] arrays)=>Need(n>=0&&n<=200000&&arrays.All(a=>a!=null&&a.Length==n),"Malformed native array lengths.");
    string[] Names(cDesignStrip design)
    {
        int n=0;string[] names=[];
        Check(design.GetNameList(ref n,ref names),"DesignStrip.GetNameList");Exact(n,names);
        return names.Order(StringComparer.Ordinal).ToArray();
    }
    StripGeometry[] Geometry(cDesignStrip design,string[] names)
    {
        Need(names.Length>0&&names.Length<=3000,"Bounded capture supports 1–3000 strip definitions.");
        var geometry=new List<StripGeometry>();
        foreach(string name in names)
        {
            int kind=0;string guid="";string[] point=[];double[] x=[],y=[],z=[],wl=[],wr=[],al=[],ar=[];bool[] auto=[];
            Check(design.GetGUID(name,ref guid),"Strip GUID "+name);
            Check(design.GetDesignStrip_1(name,ref kind,ref point,ref x,ref y,ref z,ref wl,ref wr,ref al,ref ar,ref auto),"Strip geometry "+name);
            Exact(point.Length,x,y,z,wl,wr,al,ar,auto);
            geometry.Add(new(name,kind,guid,Enumerable.Range(0,point.Length).Select(i=>new StripPoint(point[i],x[i],y[i],z[i],wl[i],wr[i],al[i],ar[i],auto[i])).ToArray()));
        }
        ValidateGeometry(names,geometry.ToArray());return geometry.ToArray();
    }
    OutputState[] Selection()
    {
        int n=0;string[] cases=[];int[] statuses=[];
        Check(model.Analyze.GetCaseStatus(ref n,ref cases,ref statuses),"Case status");Exact(n,cases,statuses);
        var output=new List<OutputState>();
        for(int i=0;i<n;i++){bool selected=false;Check(model.Results.Setup.GetCaseSelectedForOutput(cases[i],ref selected),"Case output selection "+cases[i]);output.Add(new("Case",cases[i],statuses[i],selected));}
        Need(output.Any(o=>o.CaseStatus==4),"No finished analysis cases.");
        string[] combos=[];n=0;Check(model.RespCombo.GetNameList(ref n,ref combos),"Combination roster");Exact(n,combos);
        foreach(string c in combos){bool sel=false;Check(model.Results.Setup.GetComboSelectedForOutput(c,ref sel),"Combination output selection "+c);output.Add(new("Combination",c,null,sel));}
        return output.OrderBy(o=>o.Kind,StringComparer.Ordinal).ThenBy(o=>o.Name,StringComparer.Ordinal).ToArray();
    }
    internal Capture Read()
    {
        var before=ReportSource.Read(model);
        Need(before.Locked&&before.DiskSha256.Length==64&&!string.IsNullOrWhiteSpace(before.Units),"Open an explicitly reviewed saved and locked analyzed model.");
        var slab=model.DesignConcreteSlab;var design=slab.DesignStrip;
        var names=Names(design);var geometry=Geometry(design,names);var selection=Selection();
        string[] story=[],strip=[],tc=[],bc=[],vc=[],status=[],layer=[];
        double[] station=[],width=[],tm=[],ta=[],tmin=[],bm=[],ba=[],bmin=[],axial=[],vf=[],va=[],x=[],y=[];
        Check(slab.GetFlexureAndShear(ref story,ref strip,ref station,ref width,ref tc,ref tm,ref ta,ref tmin,ref bc,ref bm,ref ba,ref bmin,ref axial,ref vc,ref vf,ref va,ref status,ref x,ref y,ref layer),"GetFlexureAndShear");
        int n=story.Length;Exact(n,strip,station,width,tc,tm,ta,tmin,bc,bm,ba,bmin,axial,vc,vf,va,status,x,y,layer);
        var rows=Enumerable.Range(0,n).Select(i=>new Row(story[i],strip[i],station[i],width[i],tc[i]??"",tm[i],ta[i],tmin[i],bc[i]??"",bm[i],ba[i],bmin[i],axial[i],vc[i]??"",vf[i],va[i],status[i],x[i],y[i],layer[i])).ToArray();
        Validate(names,selection,rows);
        Need(before==ReportSource.Read(model)&&names.SequenceEqual(Names(design))&&JsonSerializer.Serialize(geometry)==JsonSerializer.Serialize(Geometry(design,names))&&selection.SequenceEqual(Selection()),"Model, units, disk hash, strip roster or output selection changed during read.");
        return new(JsonSerializer.Serialize(before),DateTimeOffset.UtcNow.ToString("O"),names,geometry,selection,rows,Limits);
    }
}
