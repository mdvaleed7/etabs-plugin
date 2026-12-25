using System.Data;
using CSiNET8PluginExample1;
internal static class EvidenceMeshExportChecks
{
    internal static void Run()
    {
        int n=0;void Need(bool q,string message){if(!q)throw new Exception(message);n++;}
        var review=new DataTable();review.Columns.Add("Status");review.Rows.Add("REVIEW_ONLY");review.Rows.Add("REVIEW_DOUBLE_REDUCTION");review.Rows.Add("NOT_CHECKED");review.Rows.Add("Unknown future status");
        var view=EvidencePreviewExport.Issues(review);
        Need(view.Rows.Count==3&&review.Rows.Count==4&&view.AsEnumerable().Any(r=>r[0].Equals("Unknown future status")),"Filter only explicitly observational rows, unknown evidence retained, full export preserved.");
        var mass=new DataTable();mass.Columns.Add("Review");mass.Rows.Add("Observed only");mass.Rows.Add("Negative factor requires review");mass.Rows.Add("REVIEW: no mass direction");mass.Rows.Add(DBNull.Value);
        Need(EvidencePreviewExport.Issues(mass).Rows.Count==3,"Named mass flagged and missing records preserved.");
        var request=new MeshDesignerEngine.Request(1,.05,10,4096,[],[],[],[]);
        var p=MeshDesignerEngine.PreviewRectangle(6,4,(2,4,1,3),request);
        var (cells,basis)=EvidencePreviewExport.Mesh(p,request,null,"6×4; opening 2×2",DateTimeOffset.UnixEpoch);
        Need(cells.Rows.Count==20&&cells.AsEnumerable().Sum(r=>Convert.ToDouble(r["Area m²"]))==20,"Exact 24 m² less 4 m² opening; cell geometry export.");
        Need(basis.AsEnumerable().Any(r=>r[0].Equals("Source")&&r[1].ToString()!.Contains("Manual"))&&basis.AsEnumerable().Any(r=>r[0].Equals("Request")),"Manual inputs, no invented model provenance");
        Need(cells.AsEnumerable().All(r=>Convert.ToDouble(r["U1 m"])>Convert.ToDouble(r["U0 m"])&&Convert.ToDouble(r["V1 m"])>Convert.ToDouble(r["V0 m"])),"Cell bounds actual geometry");
        try{EvidencePreviewExport.Mesh(p with{SolidAreaM2=25},request,null,"Bad",DateTimeOffset.UnixEpoch);throw new Exception("Expected invalid area hold");}catch(InvalidDataException){n++;}
        Console.WriteLine($"PASS {n} fresh evidence filter and mesh report export checks.");
    }
}
