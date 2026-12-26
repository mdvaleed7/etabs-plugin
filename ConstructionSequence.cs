namespace CSiNET8PluginExample1;

internal static class ConstructionSequence
{
    internal sealed record Settings(int Cycle,int VerticalLead,int FinishLag,int Batch,int FinishDelay,
        int OccupancyDelay,double LiveFraction,int Age,string Mode,string Dead,string Finish,string Live,int[] Checkpoints);
    internal sealed record Row(int Day,int Duration,string Story,string Group,string Part,string Loads,
        SeismicConstructionPlans.StageLoad[] Earlier);
    private sealed class Event
    {
        internal string Story="",Group="",Part="All";
        internal readonly Dictionary<string,double> New=new(StringComparer.OrdinalIgnoreCase);
        internal readonly List<SeismicConstructionPlans.StageLoad> Earlier=[];
    }
    internal static Row[] Build(string[] stories,string prefix,Settings s)
    {
        if(stories.Length==0||stories.Length>150||stories.Any(string.IsNullOrWhiteSpace)||
           stories.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=stories.Length||
           string.IsNullOrWhiteSpace(prefix)||prefix.Length>25||prefix.Any(c=>!char.IsLetterOrDigit(c)&&c!='_'&&c!='-')||
           s.Cycle<1||s.Cycle>10000||s.VerticalLead<0||s.VerticalLead>=s.Cycle||s.FinishLag<0||s.FinishLag>150||s.Batch<1||s.Batch>150||
           s.FinishDelay<0||s.OccupancyDelay<0||s.Age<1||!double.IsFinite(s.LiveFraction)||s.LiveFraction<0||s.LiveFraction>1||
           s.FinishDelay>100000||s.OccupancyDelay>100000||s.Age>10000||
           s.Mode is not ("After completion" or "Follow frame" or "Batches")||
           new[]{s.Dead,s.Finish,s.Live}.Any(n=>string.IsNullOrWhiteSpace(n)||n.IndexOfAny([';','=','|'])>=0)||
           new[]{s.Dead,s.Finish,s.Live}.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=3||
           s.Checkpoints.Any(d=>d<1||d>1000000))
            throw new InvalidDataException("Check the sequence settings and load pattern names.");
        var events=new SortedDictionary<int,Event>();
        Event At(int day){if(!events.TryGetValue(day,out var e))events[day]=e=new();return e;}
        string Group(int i,string part)=>$"{prefix}_S{i+1:D3}_{part}";
        void Add(int day,int i,string part)
        {
            var e=At(day);
            if(e.Group.Length>0)throw new InvalidDataException("Two construction additions share a day.");
            e.Story=stories[i];e.Group=Group(i,part);e.Part=part;e.New[s.Dead]=1;
        }
        int n=stories.Length,frame=checked(n*s.Cycle);
        for(int i=0;i<n;i++)
        {
            int day=checked(i*s.Cycle);
            if(s.VerticalLead==0)Add(day,i,"All");
            else{Add(day,i,"V");Add(checked(day+s.VerticalLead),i,"H");}
        }
        void Load(int day,string group,string pattern,double factor)
        {
            if(factor==0)return;
            var e=At(day);
            if(e.Group==group)e.New[pattern]=e.New.GetValueOrDefault(pattern)+factor;
            else
            {
                int i=e.Earlier.FindIndex(x=>x.Group==group&&x.Pattern.Equals(pattern,StringComparison.OrdinalIgnoreCase));
                if(i<0)e.Earlier.Add(new(group,pattern,factor));
                else e.Earlier[i]=e.Earlier[i] with{Factor=e.Earlier[i].Factor+factor};
            }
        }
        int Slab(int i)=>checked(i*s.Cycle+s.VerticalLead);
        int finish=0;
        int batch=s.Mode=="Batches"?s.Batch:1;
        for(int start=0;start<n;start+=batch)
        {
            int end=Math.Min(n,start+batch)-1;
            int day=s.Mode=="After completion"?checked(frame+s.FinishDelay):checked(Slab(end+s.FinishLag));
            finish=Math.Max(finish,day);
            for(int i=start;i<=end;i++)Load(day,Group(i,s.VerticalLead==0?"All":"H"),s.Finish,1);
        }
        int occupancy=checked(finish+s.OccupancyDelay);
        At(occupancy);
        for(int i=0;i<n;i++)
        {
            Load(occupancy,Group(i,s.VerticalLead==0?"All":"V"),s.Live,s.LiveFraction);
            if(s.VerticalLead>0)Load(occupancy,Group(i,"H"),s.Live,s.LiveFraction);
        }
        foreach(int day in s.Checkpoints)At(day);
        var entries=events.ToArray();
        if(entries.Length>500)throw new InvalidDataException("The sequence exceeds 500 stages.");
        return entries.Select((p,i)=>new Row(p.Key,i+1<entries.Length?entries[i+1].Key-p.Key:1,
            p.Value.Story,p.Value.Group,p.Value.Part,
            string.Join(";",p.Value.New.Where(x=>x.Value!=0).Select(x=>$"{x.Key}={x.Value.ToString("R",System.Globalization.CultureInfo.InvariantCulture)}")),
            p.Value.Earlier.Where(x=>x.Factor!=0).ToArray())).ToArray();
    }
}
