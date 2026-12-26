using System.Data;
using System.Security.Cryptography;
using System.Text.Json;

namespace CSiNET8PluginExample1;

/// <summary>One immutable-on-capture result and its supplied calculation basis. Neither may be reordered or removed separately.</summary>
internal sealed class ReportCapture
{
    private readonly ReportSection result;
    private readonly ReportSection? basis;
    private static ReportSection Copy(ReportSection s)=>s with{Rows=s.Rows.Select(r=>r.ToArray()).ToArray()};
    internal ReportSection Result=>Copy(result);
    internal ReportSection? Basis=>basis==null?null:Copy(basis);
    internal string Title=>result.Title;
    internal string Digest {get;}
    private ReportCapture(ReportSection result,ReportSection? basis)
    {
        this.result=Copy(result);this.basis=basis==null?null:Copy(basis);
        Digest=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new {At=result.At,Result=this.result.Digest,Basis=this.basis?.Digest})));
    }
    internal static ReportCapture Take(DataTable table,DataTable? inputs,DateTimeOffset at)
    {
        if(inputs!=null&&table.ExtendedProperties["report.source"] is string a&&
            inputs.ExtendedProperties["report.source"] is string b&&a!=b)
            throw new InvalidOperationException("Result and input model provenance differ. Capture a matching pair.");
        var main=ReportSection.Capture(table,at,ReportSource.Describe(table));
        var basis=inputs==null?null:ReportSection.Capture(inputs,at,ReportSource.Describe(inputs));
        return new(main,basis);
    }
    public override string ToString()=>$"{result.At:HH:mm:ss}   {Title}   •   {(basis==null?"Result only; no supplied basis":"Result + supplied basis")}   •   {Digest[..12]}";
}
