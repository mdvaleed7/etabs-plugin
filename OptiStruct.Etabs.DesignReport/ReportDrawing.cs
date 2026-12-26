using System.Buffers.Binary;
using System.Security.Cryptography;
namespace CSiNET8PluginExample1;

/// <summary>Immutable normalized raster and reviewed source, separate from any model/engineering approval.</summary>
internal sealed class ReportDrawing
{
    internal const int MaxBytes=12*1024*1024,MaxDimension=4096;
    private readonly byte[] png;
    internal string Id{get;}=Guid.NewGuid().ToString("N");
    internal string Caption{get;} internal string Source{get;} internal string Filename{get;}
    internal string OriginalDigest{get;} internal string PngDigest{get;}
    internal string? Association{get;} internal DateTimeOffset At{get;} internal int Width{get;} internal int Height{get;}
    internal string Marker=>"[HELPER_DRAWING_"+Id+"]";
    internal byte[] Bytes()=>png.ToArray();
    internal string DataUri=>"data:image/png;base64,"+Convert.ToBase64String(png);
    static string Digest(byte[] data)=>Convert.ToHexString(SHA256.HashData(data));
    static string Text(string t,string label)
    {
        if(string.IsNullOrWhiteSpace(t)||t.Length>2000||t.Any(char.IsControl))throw new InvalidDataException("Supply reviewed "+label+".");
        return t.Trim();
    }
    internal static (int Width,int Height) ValidatePng(byte[] bytes)
    {
        byte[] signature=[137,80,78,71,13,10,26,10];
        if(bytes.Length<45||bytes.Length>MaxBytes||!bytes.AsSpan(0,8).SequenceEqual(signature))throw new InvalidDataException("Invalid or oversized normalized PNG.");
        int offset=8,w=0,h=0;bool data=false,end=false;int count=0;
        while(offset<bytes.Length)
        {
            if(bytes.Length-offset<12||++count>20000)throw new InvalidDataException("Truncated/excessive PNG chunks.");
            uint len=BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(offset,4));
            if(len>bytes.Length-offset-12)throw new InvalidDataException("Invalid PNG chunk length.");
            int n=(int)len;string type=System.Text.Encoding.ASCII.GetString(bytes,offset+4,4);
            uint crc=0xffffffff;
            foreach(byte b in bytes.AsSpan(offset+4,n+4)){crc^=b;for(int k=0;k<8;k++)crc=(crc>>1)^((crc&1)!=0?0xedb88320u:0);}
            crc^=0xffffffff;
            if(crc!=BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(offset+8+n,4)))throw new InvalidDataException("PNG checksum mismatch.");
            if(count==1)
            {
                if(type!="IHDR"||n!=13)throw new InvalidDataException("Missing PNG header.");
                w=BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(offset+8,4));h=BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(offset+12,4));
                if(w is <1 or >MaxDimension||h is <1 or >MaxDimension)throw new InvalidDataException("Drawing dimensions unsupported.");
            }
            else if(type=="IHDR")throw new InvalidDataException("Duplicate PNG header.");
            if(type=="acTL")throw new InvalidDataException("Animated PNG not supported for a single drawing snapshot.");
            if(type=="IDAT"&&n>0)data=true;
            if(type=="IEND"){if(n!=0||offset+12!=bytes.Length)throw new InvalidDataException("Invalid final PNG chunk.");end=true;break;}
            offset+=n+12;
        }
        if(!data||!end)throw new InvalidDataException("Incomplete PNG data.");
        return(w,h);
    }
    // Inspect dimensions before GUI decoding; reject animated/unsupported inputs rather than permit unbounded decoding.
    internal static (int Width,int Height) ProbeOriginal(byte[] data)
    {
        if(data.Length<4||data.Length>MaxBytes)throw new InvalidDataException("Drawing file invalid or too large.");
        if(data[0]==137&&data[1]==80)return ValidatePng(data);
        if(data[0]!=0xff||data[1]!=0xd8)throw new InvalidDataException("Only PNG or JPEG drawings supported.");
        int i=2;
        while(i<data.Length)
        {
            if(data[i++]!=0xff)throw new InvalidDataException("Invalid JPEG marker.");
            while(i<data.Length&&data[i]==0xff)i++;
            if(i>=data.Length)break;
            int marker=data[i++];
            if(marker==0xda||marker==0xd9)break;
            if(marker is 0x01 or >=0xd0 and <=0xd7)continue;
            if(i+2>data.Length)break;
            int length=BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(i,2));
            if(length<2||length>data.Length-i)throw new InvalidDataException("Invalid JPEG segment length.");
            if(marker is 0xc0 or 0xc1 or 0xc2 or 0xc3 or 0xc5 or 0xc6 or 0xc7 or 0xc9 or 0xca or 0xcb or 0xcd or 0xce or 0xcf)
            {
                if(length<8)throw new InvalidDataException("Invalid JPEG SOF dimensions.");
                int h=BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(i+3,2)),w=BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(i+5,2));
                if(w is <1 or >MaxDimension||h is <1 or >MaxDimension)throw new InvalidDataException("Drawing dimensions unsupported.");
                return(w,h);
            }
            i+=length;
        }
        throw new InvalidDataException("JPEG dimensions not found before image data.");
    }
    private ReportDrawing(byte[] original,byte[] normalized,string caption,string source,string file,string? association,DateTimeOffset at)
    {
        if(original.Length==0||original.Length>MaxBytes)throw new InvalidDataException("Drawing file invalid or too large.");
        Caption=Text(caption,"drawing caption");Source=Text(source,"source/drawing revision");Filename=Text(Path.GetFileName(file),"filename");
        if(association!=null&&(association.Length!=64||association.Any(c=>!Uri.IsHexDigit(c))))throw new InvalidDataException("Invalid tool capture association.");
        png=normalized.ToArray();(Width,Height)=ValidatePng(png);if(ProbeOriginal(original)!=(Width,Height))throw new InvalidDataException("Normalized image dimensions changed.");OriginalDigest=Digest(original);PngDigest=Digest(png);
        Association=association;At=at;
    }
    internal static ReportDrawing Take(byte[] original,byte[] normalized,string caption,string source,string file,ReportCapture? linked,bool reviewed,DateTimeOffset at)
    {
        if(!reviewed)throw new InvalidDataException("Review the drawing, revision, caption and optional result association.");
        return new(original,normalized,caption,source,file,linked?.Digest,at);
    }
    internal static void ValidateRoster(IReadOnlyList<object> items)
    {
        var captures=items.OfType<ReportCapture>().ToArray();
        var drawings=items.OfType<ReportDrawing>().ToArray();
        if(items.Count!=captures.Length+drawings.Length||drawings.Select(d=>d.Id).Distinct().Count()!=drawings.Length||
            drawings.Any(d=>d.Association!=null&&captures.Count(c=>c.Digest==d.Association)!=1))
            throw new InvalidDataException("Drawing roster contains a missing or ambiguous associated result.");
        foreach(var group in drawings.GroupBy(d=>d.Association))
            if(group.Count()>12||group.Sum(d=>(long)d.png.Length)>32*1024*1024)
                throw new InvalidDataException("Limit each result or standalone roster to 12 drawings and 32 MB of normalized image data.");
    }
    internal static bool MayRemove(IReadOnlyList<object> items,object item)=>item is not ReportCapture c||!items.OfType<ReportDrawing>().Any(d=>d.Association==c.Digest);
    public override string ToString()=>$"{At:HH:mm:ss}   Drawing • {Caption}   •   {(Association==null?"Unassociated reviewed image":"Linked to result")}   •   {PngDigest[..12]}";
}
