using ETABSv1;

namespace CSiNET8PluginExample1;

internal static class MaterialOverrideEvidence
{
    internal const string FrameKey = "Frame Assignments - Material Overwrites";
    internal const string Sentinel = "__OPTISTRUCT_UNREAD_MATERIAL__";

    // Only the observed ETABS 24.0.0 empty-table behavior is qualified for preview.
    internal static bool EmptyFrameTable(string version, int inventoryRc, int count, string[] keys, string[] names, int[] types, bool[] empty,
        int availableRc, int availableCount, string[] availableKeys, string[] availableNames, int[] availableTypes,
        int metaRc, int fieldCount, string[] fields, int displayRc, int records, string[] displayFields, string[] values,
        string[] physicalFrames, string[] summaryFrames)
    {
        if(version != "24.0.0" || inventoryRc != 0 || count <= 0 || keys.Length != count || names.Length != count ||
            types.Length != count || empty.Length != count || keys.Any(string.IsNullOrWhiteSpace) || keys.Distinct(StringComparer.Ordinal).Count() != count)
            return false;
        int index = Array.IndexOf(keys, FrameKey);
        return index >= 0 && names[index] == FrameKey && empty[index] &&
            availableRc == 0 && availableCount >= 0 && availableKeys.Length == availableCount && availableNames.Length == availableCount &&
            availableTypes.Length == availableCount && availableKeys.Distinct(StringComparer.Ordinal).Count() == availableCount && !availableKeys.Contains(FrameKey,StringComparer.Ordinal) &&
            metaRc == 0 && fieldCount == 4 && fields.SequenceEqual(new[]{"Story","Label","UniqueName","Material"}) &&
            displayRc == 1 && records == 0 && displayFields.Length == 1 && displayFields[0] == null && values.Length == 1 && values[0] == null &&
            physicalFrames.Length > 0 && physicalFrames.All(x=>!string.IsNullOrWhiteSpace(x)) &&
            physicalFrames.Distinct(StringComparer.Ordinal).Count()==physicalFrames.Length &&
            summaryFrames.Length==physicalFrames.Length && summaryFrames.Distinct(StringComparer.Ordinal).Count()==summaryFrames.Length &&
            physicalFrames.ToHashSet(StringComparer.Ordinal).SetEquals(summaryFrames);
    }

    internal static bool Resolve(int rc,string raw,bool frame,bool verifiedEmpty,out string material,out bool readOnly)
    {
        material = ""; readOnly = false;
        if(rc == 0 && !string.IsNullOrWhiteSpace(raw) && raw != Sentinel)
        { material = raw; return true; }
        if(rc == 1 && raw == Sentinel && frame && verifiedEmpty)
        { material = "None"; readOnly = true; return true; }
        return false;
    }

    internal static bool NativeEmptyFrameTable(cSapModel model)
    {
        // No writes; the selection is put back. GetAllTables IsEmpty, available-table omission, exact schema,
        // empty display response and a complete typed object roster are independent corroborating reads.
        try
        {
            using var selection=new KeepSelection(model);
            string version="";double number=0;
            if(model.GetVersion(ref version,ref number)!=0 || version!="24.0.0") return false;
            var db=model.DatabaseTables;
            int count=0,available=0,ver=0,fieldCount=0,rows=0;
            string[] keys=[],names=[],avKeys=[],avNames=[],fields=[],labels=[],descs=[],units=[],req=[],included=[],values=[];
            int[] types=[],avTypes=[];bool[] empty=[],importable=[];
            int ir=db.GetAllTables(ref count,ref keys,ref names,ref types,ref empty);
            int ar=db.GetAvailableTables(ref available,ref avKeys,ref avNames,ref avTypes);
            int mr=db.GetAllFieldsInTable(FrameKey, ref ver, ref fieldCount, ref fields,ref labels,ref descs,ref units,ref importable);
            int dr=db.GetTableForDisplayArray(FrameKey,ref req,"All",ref ver,ref included,ref rows,ref values);
            if(labels.Length!=fieldCount || descs.Length!=fieldCount || units.Length!=fieldCount || importable.Length!=fieldCount) return false;
            int n=0;string[] physical=[];
            if(model.FrameObj.GetNameList(ref n,ref physical)!=0 || n!=physical.Length || model.FrameObj.Count()!=n)return false;
            int sv=0,sr=0;string[] sq=[],sf=[],sd=[];
            if(db.GetTableForDisplayArray("Frame Assignments - Summary",ref sq,"All",ref sv,ref sf,ref sr,ref sd)!=0 ||
                sr!=n || sf.Distinct(StringComparer.Ordinal).Count()!=sf.Length || (long)sr*sf.Length!=sd.Length)return false;
            int id=Array.IndexOf(sf,"UniqueName"); if(id<0)return false;
            var summary=Enumerable.Range(0,sr).Select(i=>sd[i*sf.Length+id]).ToArray();
            return EmptyFrameTable(version,ir,count,keys,names,types,empty,ar,available,avKeys,avNames,avTypes,
                mr,fieldCount,fields,dr,rows,included,values,physical,summary);
        }
        catch { return false; }
    }
}
