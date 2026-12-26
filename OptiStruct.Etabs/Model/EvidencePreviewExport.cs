using System.Data;
using System.Text.Json;
using FoundationDesigner.Core.Meshing;
namespace CSiNET8PluginExample1;
internal static class EvidencePreviewExport
{
    // Visibility filter only; unknown statuses are retained, and full export remains unaffected.
    internal static DataTable Issues(DataTable table)
    {
        var view=table.Clone();
        foreach(DataRow row in table.Rows)
        {
            string val=table.Columns.Contains("Status")?Convert.ToString(row["Status"])??"":
                table.Columns.Contains("Review")?Convert.ToString(row["Review"])??"":"";
            if(val is not ("REVIEW_ONLY" or "Observed only"))view.ImportRow(row);
        }
        return view;
    }
    internal static (DataTable Cells,DataTable Basis) Mesh(ConformingTensorMesh.Plan p,MeshDesignerEngine.Request request,MeshDesignerEngine.Preview? observed,string manualInput,DateTimeOffset at)
    {
        if(p.Cells.Count==0||p.Cells.Count>4096||p.Cells.Select(c=>(c.I,c.J)).Distinct().Count()!=p.Cells.Count||
            p.Cells.Any(c=>c.Corners.Length!=4||!double.IsFinite(c.AreaM2)||c.AreaM2<=0||!double.IsFinite(c.AspectRatio)||c.AspectRatio<1)||
            Math.Abs(p.Cells.Sum(c=>c.AreaM2)-p.SolidAreaM2)>1e-8*Math.Max(1,p.SolidAreaM2))
            throw new InvalidDataException("Invalid mesh export cell geometry/area roster.");
        if(observed!=null&&(observed.Plan!=p||MeshDesignerEngine.Hash(observed.Capture.Scope)!=observed.Capture.ScopeSha256))
            throw new InvalidDataException("Stale mesh preview scope.");
        var cells=new DataTable("Rectangular geometric mesh preview — NOT FOR CONSTRUCTION");
        foreach(string h in new[]{"I","J","Region","U0 m","U1 m","V0 m","V1 m","Area m²","Aspect ratio","Observed source joints"})cells.Columns.Add(h,typeof(object));
        foreach(var c in p.Cells)cells.Rows.Add(c.I,c.J,c.RegionId,c.Corners.Min(n=>n.U),c.Corners.Max(n=>n.U),c.Corners.Min(n=>n.V),c.Corners.Max(n=>n.V),c.AreaM2,c.AspectRatio,
            string.Join(", ",c.Corners.Select(n=>n.SourceJoint).OfType<string>().Distinct(StringComparer.Ordinal)));
        var basis=new DataTable("Frozen mesh geometry and request basis");basis.Columns.Add("Item");basis.Columns.Add("Value / review",typeof(object));
        basis.Rows.Add("Acquired UTC",at.ToUniversalTime().ToString("O"));basis.Rows.Add("Request",JsonSerializer.Serialize(request));
        basis.Rows.Add("Solid area m²",p.SolidAreaM2);basis.Rows.Add("Void area m²",p.VoidAreaM2);basis.Rows.Add("Cells",p.Cells.Count);basis.Rows.Add("Minimum interval m",p.MinimumIntervalM);basis.Rows.Add("Maximum aspect",p.LargestAspectRatio);
        basis.Rows.Add("U stations m",JsonSerializer.Serialize(p.U));basis.Rows.Add("V stations m",JsonSerializer.Serialize(p.V));basis.Rows.Add("Preview scope",p.Status);
        if(observed==null)basis.Rows.Add("Source","Manual dimensions only: "+manualInput+"; no native model or connectivity evidence.");
        else
        {
            basis.Rows.Add("Saved model identity",JsonSerializer.Serialize(observed.Capture.Model));
            basis.Rows.Add("Scope SHA256",observed.Capture.ScopeSha256);
            basis.Rows.Add("Actual area",JsonSerializer.Serialize(observed.Capture.Scope.Shell));
            basis.Rows.Add("Observed native audit",JsonSerializer.Serialize(observed.Native));
            basis.Rows.Add("Observed assignment table status",observed.Capture.Scope.NativeStatus);
        }
        basis.Rows.Add("Limits","Read-only rectangular geometric preview. No native assignments, analysis, load transfer, convergence, or engineering approval. Saved-file hash does not certify unsaved edits.");
        return(cells,basis);
    }
}
