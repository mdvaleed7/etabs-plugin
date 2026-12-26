namespace CSiNET8PluginExample1;
internal static class ReleasePreview
{
    internal static bool Same(FrameReleaseMember a,FrameReleaseMember b) =>
        a.Name==b.Name&&a.Label==b.Label&&a.Story==b.Story&&a.Section==b.Section&&
        a.Orientation==b.Orientation&&a.IPoint==b.IPoint&&a.JPoint==b.JPoint&&a.LocalAxesDegrees==b.LocalAxesDegrees&&a.AdvancedAxes==b.AdvancedAxes&&
        a.IEnd.SequenceEqual(b.IEnd)&&a.JEnd.SequenceEqual(b.JEnd)&&
        a.IValues.SequenceEqual(b.IValues)&&a.JValues.SequenceEqual(b.JValues);
    internal static (bool[] I,bool[] J) Build(FrameReleaseMember m,bool[] i,bool[] j,ReleaseEdit mode)
    {
        if(m.IEnd.Length!=6||m.JEnd.Length!=6||m.IValues.Length!=6||m.JValues.Length!=6||i.Length!=6||j.Length!=6||
           m.IValues.Concat(m.JValues).Any(v=>!double.IsFinite(v)||v!=0))
            throw new InvalidOperationException("Partial fixity or malformed release state requires separate review.");
        if(m.Section=="(unavailable)"||string.IsNullOrWhiteSpace(m.IPoint)||string.IsNullOrWhiteSpace(m.JPoint)||m.IPoint==m.JPoint)
            throw new InvalidOperationException("Frame identity or section unavailable.");
        return mode switch
        {
            ReleaseEdit.Add => (m.IEnd.Zip(i,(a,b)=>a||b).ToArray(),m.JEnd.Zip(j,(a,b)=>a||b).ToArray()),
            ReleaseEdit.Replace => ((bool[])i.Clone(),(bool[])j.Clone()),
            ReleaseEdit.Clear => (new bool[6],new bool[6]),
            _ => throw new ArgumentOutOfRangeException(nameof(mode))
        };
    }
    internal static (bool[] I,bool[] J) BuildSecondary(FrameReleaseMember member,bool candidateI,bool candidateJ,bool m2,bool m3,ReleaseEdit mode)
    {
        if(member.LocalAxesDegrees is not double angle||!double.IsFinite(angle)||member.AdvancedAxes)throw new InvalidOperationException("Local axis rotation unavailable or advanced; engineer must review actual axes first.");
        if(!candidateI&&!candidateJ)throw new InvalidOperationException("No applicable secondary beam ends.");
        if(mode!=ReleaseEdit.Clear&&!m2&&!m3)throw new InvalidOperationException("Engineer must select local M2 and/or M3.");
        // Reuse shape/identity/partial-fixity guard, then apply only moment DOFs at the applicable ends.
        var (i,j)=Build(member,new bool[6],new bool[6],ReleaseEdit.Add);
        void Change(bool[] flags)
        {
            if(mode==ReleaseEdit.Clear){flags[4]=false;flags[5]=false;}
            else if(mode==ReleaseEdit.Replace){flags[4]=m2;flags[5]=m3;}
            else if(mode==ReleaseEdit.Add){flags[4]|=m2;flags[5]|=m3;}
            else throw new ArgumentOutOfRangeException(nameof(mode));
        }
        if(candidateI)Change(i);if(candidateJ)Change(j);
        return(i,j);
    }
    internal static void ValidateAssignment(bool[] i,bool[] j)
    {
        if(i.Length!=6||j.Length!=6||Enumerable.Range(0,4).Any(n=>i[n]&&j[n])||
           (i[4]&&j[4]&&(i[2]||j[2]))||(i[5]&&j[5]&&(i[1]||j[1])))
            throw new InvalidOperationException("This release pattern is identified as unstable by CSI.");
    }
}
