using System.Security.Cryptography;
using System.Text.Json;
using static CSiNET8PluginExample1.StagedConstructionPlanning;
using static CSiNET8PluginExample1.StagedAssignmentEvidence;
namespace CSiNET8PluginExample1;
internal static class StagedElasticApplyWorkflow
{
    internal sealed record State(string Path,string Units,string Hash,bool Locked,Group[] Groups,string[] Patterns,string[] Cases);
    internal sealed record Approval(Plan Plan,State Before,string OriginalPath,string BackupPath,int Geom,bool ReviewedExistingElasticProperties,bool Disposable);
    internal sealed record Receipt(string CaseName,string BackupHash,string OriginalHash,string StagedDigest,CaseSnapshot Readback);
    internal interface Port
    {
        State Read();
        string Backup(string path,string expectedHash);
        string BackupHash(string path);
        void Create(string name);
        void Configure(string name,int geom);
        void Define(string name,NativeStage[] stages);
        void Stage(string name,NativeStage stage);
        CaseSnapshot ReadCase(string name);
        void DeleteNew(string name);
    }
    private static InvalidOperationException Bad(string s)=>new("Staged elastic assignment STOPPED: "+s);
    private static string Hash<T>(T x)=>Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(x)));
    private static string Groups(Group[] g)=>Hash(g.OrderBy(x=>x.Name,StringComparer.Ordinal).Select(x=>new{x.Name,Members=x.Members.OrderBy(m=>m.Type,StringComparer.Ordinal).ThenBy(m=>m.Id,StringComparer.Ordinal)}).ToArray());
    private static bool SameSet(string[] a,string[] b)=>a.Order(StringComparer.Ordinal).SequenceEqual(b.Order(StringComparer.Ordinal));
    private static bool SameSource(State a,State b)=>a.Path==b.Path&&a.Units==b.Units&&a.Hash==b.Hash&&a.Locked==b.Locked&&Groups(a.Groups)==Groups(b.Groups)&&SameSet(a.Patterns,b.Patterns);
    private static void Verify(State actual,State before,string[] cases)
    {
        if(!SameSource(actual,before)||!SameSet(actual.Cases,cases))throw Bad("Current saved/unlocked source, original exact groups, patterns or case roster changed.");
    }
    private static bool SamePath(string a,string b)=>string.Equals(System.IO.Path.GetFullPath(a),System.IO.Path.GetFullPath(b),StringComparison.OrdinalIgnoreCase);
    internal static Receipt Apply(Port port,Approval a)
    {
        var p=a.Plan;var b=a.Before;string name=p.Basis.ElasticCase;
        if(!a.Disposable||!a.ReviewedExistingElasticProperties||a.Geom is not(0 or 1)||b.Locked||b.Path!=p.Basis.Model||b.Units!=p.Basis.Units||b.Hash!=p.Basis.SavedHash||
            b.Hash.Length!=64||!b.Hash.All(Uri.IsHexDigit)||Groups(b.Groups)!=Groups(p.Groups)||b.Cases.Any(c=>string.Equals(c,name,StringComparison.OrdinalIgnoreCase))||
            new[]{a.OriginalPath,a.BackupPath,b.Path}.Any(s=>string.IsNullOrWhiteSpace(s)||!System.IO.Path.IsPathFullyQualified(s)||!System.IO.Path.GetExtension(s).Equals(".edb",StringComparison.OrdinalIgnoreCase))||
            SamePath(a.OriginalPath,b.Path)||SamePath(a.BackupPath,b.Path)||SamePath(a.BackupPath,a.OriginalPath))
            throw Bad("Explicit saved unlocked disposable EDB, distinct original and new backup paths, reviewed existing elastic properties and fresh case required.");
        // Revalidate the ledger rather than trusting mutable cached UI arrays.
        var rebuilt=StagedConstructionPlanning.Build(p.Basis,p.Materials,b.Groups,p.Stages,
            p.Operations.Select(o=>new Operation(o.Stage,o.Sequence,o.Kind,o.Group,o.Pattern,o.Kind=="Load"?o.Factor:null,o.Kind=="Add"?o.CastDay:null,o.Basis)).ToArray(),
            b.Cases.ToHashSet(StringComparer.OrdinalIgnoreCase),b.Patterns.ToHashSet(StringComparer.Ordinal));
        if(rebuilt.OperationDigest!=p.OperationDigest||Hash(rebuilt.Operations)!=Hash(p.Operations)||Hash(rebuilt.Stages)!=Hash(p.Stages))
            throw Bad("Reviewed plan digest changed.");
        var stages=MapPlan(rebuilt);if(stages.Length>200)throw Bad("Bounded authoring allows at most 200 stages.");
        Verify(port.Read(),b,b.Cases);
        string originalHash=port.BackupHash(a.OriginalPath);
        if(originalHash.Length!=64||!originalHash.All(Uri.IsHexDigit))throw Bad("Original EDB checksum unavailable; no write.");
        string backup=port.Backup(a.BackupPath,b.Hash);
        if(backup!=b.Hash||port.BackupHash(a.BackupPath)!=backup)throw Bad("Backup hash mismatch; no write.");
        bool attempted=false;string[] after=[..b.Cases,name];
        try
        {
            Verify(port.Read(),b,b.Cases);
            attempted=true;port.Create(name);Verify(port.Read(),b,after);
            port.Configure(name,a.Geom);Verify(port.Read(),b,after);
            port.Define(name,stages);
            foreach(var s in stages)port.Stage(name,s);
            var actual=port.ReadCase(name);MatchElastic(actual,stages,name,a.Geom);
            Verify(port.Read(),b,after);
            if(port.BackupHash(a.BackupPath)!=backup||port.BackupHash(a.OriginalPath)!=originalHash)throw Bad("Verified backup or original EDB checksum changed.");
            return new(name,backup,originalHash,Hash(stages),actual);
        }
        catch(Exception ex)
        {
            string cleanup="No case creation attempted.";
            if(attempted)
            {
                try
                {
                    var now=port.Read();
                    if(SameSource(now,b)&&SameSet(now.Cases,b.Cases))cleanup="No new case remains; original roster verified.";
                    else if(SameSource(now,b)&&SameSet(now.Cases,after)&&port.BackupHash(a.BackupPath)==backup&&port.BackupHash(a.OriginalPath)==originalHash)
                    {
                        // Only the case newly absent before and created by this operation may be removed.
                        port.DeleteNew(name);Verify(port.Read(),b,b.Cases);cleanup="New case deleted; original case roster verified. Other in-memory effects require review.";
                    }
                    else cleanup="Cleanup held because exact source/roster changed; inspect disposable copy or recover verified backup.";
                }
                catch(Exception stop){cleanup="Cleanup could not be verified: "+stop.Message+"; inspect disposable copy or recover backup.";}
            }
            throw Bad(ex.Message+" | "+cleanup+" No save, unlock or analysis requested.");
        }
    }
}
