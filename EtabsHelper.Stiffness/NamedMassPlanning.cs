using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
namespace CSiNET8PluginExample1;
internal static class NamedMassPlanning
{
    internal sealed record Term(string Pattern,double Factor,double SelfWeight);
    internal sealed record Definition(string Name,bool Default,bool Elements,bool Added,bool Loads,Term[] Terms,string Evidence,string NativeOptions="");
    internal sealed record Proposal(Definition[] Before,Definition[] After,string Action);
    private static InvalidDataException Bad(string text)=>new("Named mass NOT CHECKED: "+text);
    private static string Norm(string s)=>new(s.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
    public static Definition[] Read(DataTable table,IReadOnlyDictionary<string,double> patterns)
    {
        if(!table.Columns.Contains("ETABS table")||table.Rows.Count==0)throw Bad("named table unavailable; unnamed legacy API cannot establish source identity.");
        string Field(params string[] options)
        {
            var found=table.Columns.Cast<DataColumn>().Where(c=>options.Contains(Norm(c.ColumnName))).Select(c=>c.ColumnName).ToArray();
            return found.Length==1?found[0]:throw Bad($"missing or ambiguous field: {string.Join("/",options)}");
        }
        string name=Field("name","masssource","masssourcename","sourcename","massname"),
            def=Field("default","isdefault","defaultmasssource"),
            element=Field("element","elements","elementmass","elementselfmass","fromelements","massfromelements","includeelementmass","includeelements","fromelementmass","selfmass","sourceself"),
            added=Field("addedmass","addedmasses","additionalmass","additionalmasses","fromaddedmass","massfromaddedmass","includemasses","includeaddedmass","fromadditionalmass","sourceadded"),
            loads=Field("loads","fromloads","massfromloads","loadpatterns","includeloads","specifiedloadpatterns","includeloadpatterns","massfromloadpatterns","sourceloads"),
            pattern=Field("pattern","loadpattern","loadpat","loadname","patname","loadpatternname"),
            factor=Field("factor","multiplier","mult","sf","scalefactor");
        string V(DataRow r,string key)=>r.IsNull(key)?"":Convert.ToString(r[key],CultureInfo.InvariantCulture)!.Trim();
        bool Flag(IEnumerable<DataRow> group,string key)
        {
            var values=group.Select(r=>V(r,key)).Where(v=>v!="").Select(v=>v.ToLowerInvariant() switch
            {"yes" or "true" or "1"=>true,"no" or "false" or "0"=>false,_=>throw Bad("invalid boolean "+key)}).Distinct().ToArray();
            return values.Length==1?values[0]:throw Bad("missing or conflicting "+key);
        }
        if(table.AsEnumerable().Any(r=>V(r,name)==""||V(r,"ETABS table")==""))throw Bad("every row requires explicit source identity; flatten continuation rows in a reviewed export first.");
        string[] optionKeys=["inclateral","incvertical","lumpmass","movemass","ratiox","ratioy"];
        bool nativeOptions=table.Columns.Cast<DataColumn>().Any(c=>optionKeys.Contains(Norm(c.ColumnName)));
        string[] optionFields=nativeOptions?optionKeys.Select(k=>Field(k)).ToArray():[];
        string Options(IEnumerable<DataRow> group)
        {
            if(!nativeOptions)return "";
            double Ratio(string key)
            {
                var values=group.Select(r=>V(r,key)).Where(v=>v!="").Select(v=>
                    double.TryParse(v,NumberStyles.Float,CultureInfo.InvariantCulture,out double x)&&double.IsFinite(x)&&x>=0?x:throw Bad("invalid "+key)).Distinct().ToArray();
                return values.Length==1?values[0]:throw Bad("missing or conflicting "+key);
            }
            return string.Join(";",optionFields.Take(4).Select((k,i)=>optionKeys[i]+"="+Flag(group,k))
                .Concat(optionFields.Skip(4).Select((k,i)=>optionKeys[i+4]+"="+Ratio(k).ToString("R",CultureInfo.InvariantCulture))));
        }
        var definitions=new List<Definition>();
        foreach(var group in table.AsEnumerable().GroupBy(r=>V(r,name),StringComparer.OrdinalIgnoreCase))
        {
            if(group.Select(r=>V(r,name)).Distinct(StringComparer.Ordinal).Count()!=1)throw Bad("ambiguous names.");
            var terms=new List<Term>();
            foreach(var row in group)
            {
                string p=V(row,pattern),f=V(row,factor);
                if(p==""&&f=="")continue;
                if(p==""||!patterns.TryGetValue(p,out double sw)||!double.TryParse(f,NumberStyles.Float,CultureInfo.InvariantCulture,out double v))
                    throw Bad("missing pattern or factor for "+group.Key);
                terms.Add(new(p,v,sw));
            }
            definitions.Add(new(group.Key,Flag(group,def),Flag(group,element),Flag(group,added),Flag(group,loads),terms.ToArray(),
                string.Join("; ",group.Select(r=>V(r,"ETABS table")).Distinct()),Options(group)));
        }
        ValidateRoster(definitions.ToArray(),false);return definitions.ToArray();
    }
    public static string Review(Definition d,bool prohibitOverlap)
    {
        if(string.IsNullOrWhiteSpace(d.Name)||string.IsNullOrWhiteSpace(d.Evidence)||
            d.Terms.Any(t=>string.IsNullOrWhiteSpace(t.Pattern)||!double.IsFinite(t.Factor)||t.Factor<0||!double.IsFinite(t.SelfWeight))||
            d.Terms.Select(t=>t.Pattern).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=d.Terms.Length||
            (!d.Loads&&d.Terms.Length!=0)||(d.Loads&&!d.Terms.Any(t=>t.Factor>0))||(!d.Elements&&!d.Added&&!d.Loads))
            throw Bad("invalid/missing source flags or duplicated/unknown pattern terms in "+d.Name);
        bool overlap=d.Elements&&d.Loads&&d.Terms.Any(t=>t.Factor>0&&t.SelfWeight!=0);
        if(overlap&&prohibitOverlap)throw Bad("possible element self-mass and load self-weight duplication in "+d.Name);
        return overlap?"NOT CHECKED: possible duplicated element self-mass and pattern self-weight.":"Definition review only; assembled mass and code suitability NOT CHECKED.";
    }
    public static void ValidateRoster(Definition[] roster,bool prohibitOverlap)
    {
        if(roster.Length==0||roster.Select(d=>d.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=roster.Length||roster.Count(d=>d.Default)!=1)
            throw Bad("named roster must have unique names and exactly one explicit default.");
        foreach(var item in roster)Review(item,prohibitOverlap);
    }
    public static Proposal Plan(Definition[] roster,string source,Definition proposed,bool clone)
    {
        ValidateRoster(roster,false);
        var old=roster.SingleOrDefault(d=>d.Name.Equals(source,StringComparison.Ordinal))??throw Bad("exact original source required.");
        if(clone?roster.Any(d=>d.Name.Equals(proposed.Name,StringComparison.OrdinalIgnoreCase)):proposed.Name!=old.Name)
            throw Bad("clone needs a new name; edit preserves exact source name.");
        if(proposed.NativeOptions!=""&&proposed.NativeOptions!=old.NativeOptions)throw Bad("additional native options cannot be changed through this plan.");
        proposed=proposed with{NativeOptions=old.NativeOptions};
        Review(proposed,true);
        if(!clone&&old.Default&&!proposed.Default)throw Bad("default cannot be removed without explicitly selecting another source.");
        var after=roster.Where(d=>clone||d.Name!=old.Name).Select(d=>proposed.Default?d with{Default=false}:d).Append(proposed).ToArray();
        ValidateRoster(after,false);
        return new(roster,after,clone?"CREATE NAMED COPY — PLAN ONLY":"EDIT NAMED DEFINITION — PLAN ONLY");
    }
    public static Term[] ParseTerms(string input,IReadOnlyDictionary<string,double> patterns)
    {
        var terms=new List<Term>();
        foreach(var line in input.Split(new[]{';','\n','\r'},StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries))
        {
            int i=line.LastIndexOf('=');
            if(i<=0||!patterns.TryGetValue(line[..i].Trim(),out double sw)||!double.TryParse(line[(i+1)..].Trim(),NumberStyles.Float,CultureInfo.InvariantCulture,out var f))
                throw Bad("use exact pattern=factor; all pattern names must exist.");
            terms.Add(new(line[..i].Trim(),f,sw));
        }
        return terms.ToArray();
    }
    public static string Digest(Definition d)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
        System.Text.Json.JsonSerializer.Serialize(new{d.Name,d.Default,d.Elements,d.Added,d.Loads,d.NativeOptions,Terms=d.Terms.OrderBy(t=>t.Pattern,StringComparer.Ordinal).ToArray()}))));
}
