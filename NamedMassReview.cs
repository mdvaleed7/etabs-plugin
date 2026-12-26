using System.Data;
using System.Globalization;

namespace CSiNET8PluginExample1;

internal static class NamedMassReview
{
    private static readonly string[] Flags=["IncLateral","IncVertical","LumpMass","SourceSelf","SourceAdded","SourceLoads","MoveMass"];
    private static bool Yes(string s)=>s.ToUpperInvariant() switch{"YES" or "TRUE" or "1"=>true,"NO" or "FALSE" or "0"=>false,
        _=>throw new InvalidDataException("Unknown mass-source flag: "+s)};
    private static double Number(string s)=>double.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out double n)&&double.IsFinite(n)
        ?n:throw new InvalidDataException("Invalid mass-source number: "+s);

    internal static DataTable Review(string[] fields,string[][] rows,IReadOnlyDictionary<string,double> selfWeights)
    {
        int Col(string key){int i=Array.IndexOf(fields,key);return i>=0?i:throw new InvalidDataException("Missing mass-source field "+key);}
        int name=Col("Name"),pattern=Col("LoadPattern"),factor=Col("Multiplier"),def=Col("IsDefault"),rx=Col("RatioX"),ry=Col("RatioY");
        var flags=Flags.Select(Col).ToArray();
        if(rows.Any(r=>r.Length!=fields.Length||string.IsNullOrWhiteSpace(r[name])))throw new InvalidDataException("Incomplete named mass-source rows.");
        var table=new DataTable("Named mass-source review");
        foreach(string c in new[]{"Source","Default","Flags","X ratio","Y ratio","Pattern","Factor","Self weight","Weighted self weight","Total self weight","Review"})table.Columns.Add(c);
        var groups=rows.GroupBy(r=>r[name],StringComparer.OrdinalIgnoreCase).ToArray();
        if(groups.Count(g=>Yes(g.First()[def]))!=1)throw new InvalidDataException("Expected exactly one default mass source.");
        foreach(var g in groups)
        {
            var first=g.First();bool[] f=flags.Select(i=>Yes(first[i])).ToArray();bool isDefault=Yes(first[def]);
            double x=Number(first[rx]),y=Number(first[ry]);
            if(x<0||y<0||g.Any(r=>flags.Any(i=>Yes(r[i])!=Yes(first[i]))||Yes(r[def])!=isDefault||Number(r[rx])!=x||Number(r[ry])!=y))
                throw new InvalidDataException("Inconsistent source options for "+g.Key);
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);int firstRow=table.Rows.Count;double total=0;
            foreach(var r in g)
            {
                string p=r[pattern];double multiplier=0,self=0;
                if(p.Length>0&&(!seen.Add(p)||!selfWeights.TryGetValue(p,out self)||!double.IsFinite(self)))
                    throw new InvalidDataException("Duplicate or unknown mass pattern "+p);
                if(p.Length>0)multiplier=Number(r[factor]);
                double weighted=f[5]?multiplier*self:0;
                total+=weighted;if(!double.IsFinite(total))throw new InvalidDataException("Mass self-weight sum overflow.");
                string note=multiplier<0?"Negative factor requires review":f[3]&&weighted!=0?"REVIEW: element mass overlaps load self weight":
                    !f[0]&&!f[1]?"REVIEW: no mass direction":"Observed only";
                table.Rows.Add(g.Key,isDefault,string.Join("; ",Flags.Zip(f,(k,v)=>k+"="+v)),x,y,p,multiplier,self,weighted,0,note);
            }
            for(int i=firstRow;i<table.Rows.Count;i++)table.Rows[i]["Total self weight"]=total;
        }
        return table;
    }

}
