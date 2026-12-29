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

    internal static (string Pattern, double SelfWeight)[] AssignmentWitness(string[] fields, string[][] rows,
        IReadOnlyDictionary<string, double> selfWeights, string selected)
    {
        if (string.IsNullOrWhiteSpace(selected)) throw new InvalidDataException("Select a named mass source.");
        var data = Review(fields, rows, selfWeights, selected);
        var matches = data.Rows.Cast<DataRow>().Where(row => (string)row["Source"] == selected).ToArray();
        if (matches.Length == 0) throw new InvalidDataException("Select the exact mass source name.");
        return matches.Select(row => (string)row["Pattern"]).Where(p => p.Length > 0)
            .Select(p => (p, selfWeights[p])).OrderBy(t => t.p, StringComparer.Ordinal).ToArray();
    }

    // In ETABS 24 the source options occupy the first row. Subsequent rows carry
    // only the exact source name, load pattern and multiplier. Keep the wire snapshot untouched.
    internal static string[][] ExpandOptions(string[] fields, string[][] rows)
    {
        if (fields == null || rows == null || fields.Any(string.IsNullOrWhiteSpace) ||
            fields.Distinct(StringComparer.OrdinalIgnoreCase).Count() != fields.Length ||
            rows.Any(r => r == null || r.Length != fields.Length || r.Any(value => value == null)))
            throw new InvalidDataException("NOT CHECKED: incomplete or ambiguous mass-source table.");
        int Col(string key){int i=Array.IndexOf(fields,key);return i>=0?i:throw new InvalidDataException("Missing mass-source field "+key);}
        int name=Col("Name"), move=Col("MoveMass"), rx=Col("RatioX"), ry=Col("RatioY");
        int[] options=[Col("IsDefault"),..Flags.Select(Col),rx,ry];
        var expanded=rows.Select(r=>(string[])r.Clone()).ToArray();
        string[]? header=null;
        foreach(var row in expanded)
        {
            if(string.IsNullOrWhiteSpace(row[name]))throw new InvalidDataException("Incomplete named mass-source rows.");
            if(options.All(i=>row[i].Length==0))
            {
                if(header==null || header[name]!=row[name])throw new InvalidDataException("Missing options for "+row[name]);
                foreach(int i in options)row[i]=header[i];
                continue;
            }
            foreach(int i in options[..^2])_ = Yes(row[i]);
            // An inactive displacement has no ratio cells. Never invent a missing active ratio.
            if(!Yes(row[move]) && row[rx].Length==0 && row[ry].Length==0)row[rx]=row[ry]="0";
            if(Number(row[rx])<0||Number(row[ry])<0)throw new InvalidDataException("Invalid mass offsets for "+row[name]);
            header=row;
        }
        return expanded;
    }

    internal static DataTable Review(string[] fields,string[][] rows,IReadOnlyDictionary<string,double> selfWeights,
        string? assignment = null)
    {
        if(selfWeights==null)throw new InvalidDataException("Missing mass pattern self weights.");
        rows=ExpandOptions(fields,rows);
        int Col(string key){int i=Array.IndexOf(fields,key);return i>=0?i:throw new InvalidDataException("Missing mass-source field "+key);}
        int name=Col("Name"),pattern=Col("LoadPattern"),factor=Col("Multiplier"),def=Col("IsDefault"),rx=Col("RatioX"),ry=Col("RatioY");
        var flags=Flags.Select(Col).ToArray();
        var table=new DataTable("Named mass-source review");
        foreach(string c in new[]{"Source","Default","Flags","X ratio","Y ratio","Pattern","Factor","Self weight","Weighted self weight","Total self weight","Review"})table.Columns.Add(c);
        var groups=rows.GroupBy(r=>r[name],StringComparer.OrdinalIgnoreCase).ToArray();
        if(groups.Count(g=>Yes(g.First()[def]))!=1)throw new InvalidDataException("Expected exactly one default mass source.");
        foreach(var g in groups)
        {
            var first=g.First();bool[] f=flags.Select(i=>Yes(first[i])).ToArray();bool isDefault=Yes(first[def]);
            double x=Number(first[rx]),y=Number(first[ry]);
            if(x<0||y<0||g.Any(r=>r[name]!=g.Key||flags.Any(i=>Yes(r[i])!=Yes(first[i]))||Yes(r[def])!=isDefault||Number(r[rx])!=x||Number(r[ry])!=y))
                throw new InvalidDataException("Inconsistent source options for "+g.Key);
            var terms = new List<(string Pattern, double Factor, double SelfWeight)>();
            foreach (var row in g)
            {
                string key = row[pattern];
                if (key.Length == 0 && (row[factor].Length == 0 || Number(row[factor]) == 0) && !f[5] && g.Count() == 1)
                    continue;
                if (!selfWeights.TryGetValue(key, out double weight))
                    throw new InvalidDataException("NOT CHECKED: unknown mass pattern " + key);
                terms.Add((key, Number(row[factor]), weight));
            }
            var (valid, overlap) = SetupReviewMath.InspectMass(f[3], f[4], f[5], terms);
            if (!valid)
                throw new InvalidDataException("NOT CHECKED: invalid flags, duplicate pattern or invalid mass or self-weight multiplier in " + g.Key);
            if (g.Key == assignment && (overlap || !f[0] && !f[1]))
                throw new InvalidDataException("Review the selected source before assignment. Check mass directions and self-weight overlap.");
            int firstRow=table.Rows.Count;double total=0;
            foreach (var (p, multiplier, self) in terms.DefaultIfEmpty(("", 0d, 0d)))
            {
                double weighted=f[5]?multiplier*self:0;
                total+=weighted;if(!double.IsFinite(total))throw new InvalidDataException("Mass self-weight sum overflow.");
                string note=f[3]&&multiplier>0&&self>0?"REVIEW: element mass overlaps load self weight":
                    !f[0]&&!f[1]?"REVIEW: no mass direction":"Observed only";
                table.Rows.Add(g.Key,isDefault,string.Join("; ",Flags.Zip(f,(k,v)=>k+"="+v)),x,y,p,multiplier,self,weighted,0,note);
            }
            for(int i=firstRow;i<table.Rows.Count;i++)table.Rows[i]["Total self weight"]=total;
        }
        return table;
    }

}
