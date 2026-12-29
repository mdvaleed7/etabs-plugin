using System.Data;
using ETABSv1;
using static CSiNET8PluginExample1.SeismicReviewEngine;
using static CSiNET8PluginExample1.AnalysisTables;

namespace CSiNET8PluginExample1;
internal sealed partial class SeismicReviewForm
{
    // A rigid diaphragm can add a moving analysis joint at its mass centre on each floor.
    // Exclude only a uniquely identified automatic point with no attached objects. Never
    // infer this from XY proximity, joint numbering, or an unmatched result alone.
    private Dictionary<string,string> MassCentrePoints(string selected)
    {
        var result=new Dictionary<string,string>(StringComparer.Ordinal);
        DataTable connectivity,centres;
        try
        {
            connectivity=Read(_model,"Point Object Connectivity");
            centres=Read(_model,"Diaphragm Center Of Mass Displacements");
        }
        catch(InvalidOperationException){return result;}
        if(!connectivity.Columns.Contains("IsAuto") || !centres.Columns.Contains("Point"))return result;
        var auto=connectivity.AsEnumerable().GroupBy(r=>Required(r,"UniqueName"))
            .Where(g=>g.Count()==1&&g.Single()["IsAuto"].ToString()=="Yes")
            .ToDictionary(g=>g.Key,g=>Required(g.Single(),"Story"));
        var rows=centres.AsEnumerable().Where(r=>Required(r,"OutputCase")==selected&&DriftEvidence.Step(r).SingleStatic);
        foreach(var g in rows.GroupBy(r=>r["Point"].ToString()??""))
        {
            if(g.Count()!=1||!auto.TryGetValue(g.Key,out var story)||Required(g.Single(),"Story")!=story)continue;
            string diaphragm=Required(g.Single(),"Diaphragm");
            int count=0;int[] types=[],ends=[];string[] objects=[];
            if(_model.PointObj.GetConnectivity(g.Key,ref count,ref types,ref objects,ref ends)==0 && count==0)
                result.Add(g.Key,diaphragm);
        }
        return result;
    }

    private Dictionary<string,double> JointMovements(string selected)
    {
        int count=0;string[] objects=[],elements=[],cases=[],types=[];
        double[] steps=[],x=[],y=[],z=[],rx=[],ry=[],rz=[];
        if(_model.Results.JointDispl("All",eItemTypeElm.GroupElm,ref count,ref objects,ref elements,ref cases,ref types,
            ref steps,ref x,ref y,ref z,ref rx,ref ry,ref rz)!=0||count<=0||
            new Array[]{objects,elements,cases,types,steps,x,y}.Any(a=>a==null||a.Length!=count))
            throw new InvalidDataException("Incomplete native joint displacement data.");
        var result=new Dictionary<string,double>(StringComparer.Ordinal);
        foreach(int i in TallTypedResults.ExactRows(selected,count,cases,types,steps))
        {
            if(string.IsNullOrWhiteSpace(objects[i]))continue; // analysis mesh node without an object
            double value=(AlongX?x[i]:y[i])*_units.Metres;
            if(cases[i]!=selected||!double.IsFinite(value)||!result.TryAdd(objects[i],value))
                throw new InvalidDataException("Ambiguous native displacement at joint "+objects[i]);
        }
        if(result.Count==0)throw new InvalidDataException("No exact single-value displacement results for "+selected);
        return result;
    }

    private void Movements(Mode[] modes)
    {
        if(_step==8){NativeEdgeDriftEvidence();return;}
        string selected=_load.Text;
        if(!_model.GetModelIsLocked()||_model.GetModelFilename()!=_file||_model.GetPresentUnits()!=_display)
            throw new InvalidDataException("Reload exact locked model for movement review.");
        var levels = _stories.Select(f=>(f.Name,f.ElevationM)).Prepend(("Base",_base)).Skip(_floor.SelectedIndex).ToArray();
        var elevations=levels.ToDictionary(p=>p.Item1,p=>p.Item2,StringComparer.OrdinalIgnoreCase);
        var points=Points();
        var table=Read(_model,"Joint Displacements");
        string component=AlongX?"UX":"UY";
        CheckUnits(table,false,component);
        var rows=table.AsEnumerable().Where(r=>Required(r,"OutputCase")==selected&&elevations.ContainsKey(Required(r,"Story"))).ToArray();
        var identities=rows.Select(DriftEvidence.Step).Distinct().ToArray();
        int n=0;string[] names=[];int[] states=[];eLoadCaseType type=default;int subtype=0;bool chosen=false;
        bool concurrent=_model.Analyze.GetCaseStatus(ref n,ref names,ref states)==0&&TallLiveEvidence.Finished(n,names,states).Contains(selected)&&
            _model.LoadCases.GetTypeOAPI(selected,ref type,ref subtype)==0&&type==eLoadCaseType.LinearStatic&&
            _model.Results.Setup.GetCaseSelectedForOutput(selected,ref chosen)==0&&chosen&&identities.Length==1&&identities[0].SingleStatic;
        var centres=concurrent?MassCentrePoints(selected):new Dictionary<string,string>();
        var native=concurrent?JointMovements(selected):null;
        var expected=levels.ToDictionary(l=>l.Item1,l=>points.Where(p=>!centres.ContainsKey(p.Key)&&Math.Abs(p.Value.Z-l.Item2)<=.001)
            .Select(p=>p.Key).ToArray(),StringComparer.OrdinalIgnoreCase);
        var excluded=Sheet("Automatic mass centres outside physical joint pairs","Storey","Point","Diaphragm","Case","Axis","Movement (mm)");
        var invalidRows=Sheet("Unresolved joint displacement rows","Story","Case","Step","Joint","Issue");
        var groups=rows.GroupBy(r=>(Story:Required(r,"Story"),Step:DriftEvidence.Step(r))).Select(g=>
        {
            var motions=new List<Motion>();
            foreach(var r in g)
            {
                string id=Required(r,"UniqueName");
                if(!points.TryGetValue(id,out var p)||Math.Abs(p.Z-elevations[g.Key.Story])>.001)
                {
                    invalidRows.Rows.Add(g.Key.Story,selected,g.Key.Step.Display,id,"NOT CHECKED: absent or wrong model elevation");
                    motions.Add(new Motion(id,double.NaN,double.NaN,double.NaN));
                    continue;
                }
                double u=Value(r,component)*_units.Metres;
                if(native!=null&&!native.TryGetValue(id,out u))
                    throw new InvalidDataException("No exact native displacement for joint "+id);
                if(centres.TryGetValue(id,out var diaphragm))
                    excluded.Rows.Add(g.Key.Story,id,diaphragm,selected,component,u*1000);
                else motions.Add(new Motion(id,p.X,p.Y,u));
            }
            return (g.Key.Story,Step:g.Key.Step.Display,Values:motions.ToArray());
        }).ToArray();
        if(concurrent)
        {
            bool still=false;
            if(_model.GetModelFilename()!=_file||_model.GetPresentUnits()!=_display||!_model.GetModelIsLocked()||
                _model.Results.Setup.GetCaseSelectedForOutput(selected,ref still)!=0||!still)
                throw new InvalidDataException("Model or case selection changed during drift capture.");
        }
        if(_driftTolerance.Value>.001m&&!_driftToleranceReviewed.Checked)
            throw new InvalidDataException("Confirm an independently reviewed nondefault XY match tolerance.");
        var comparisons=Drifts(levels,groups,(double)_drift.Value,(double)_displacement.Value,selected,concurrent,expected,(double)_driftTolerance.Value/1000);
        if(excluded.Rows.Count>0)
        {
            foreach(DataRow row in comparisons.Rows)row["Basis"]+=" • physical joints only, automatic mass centres listed separately";
            ShowTable("Automatic mass centres",excluded);
        }
        ShowTable("Level comparisons",comparisons);
        if(invalidRows.Rows.Count>0)ShowTable("Unresolved rows",invalidRows);
            var profiles = new List<(string, List<Stroke>)>();
            foreach (var (key, divisor) in new[] { ("|Δu| / h", _drift.Value), ("Δ|u| / h", _drift.Value), ("|u| / H", _displacement.Value) })
            {
                var envelope = comparisons.AsEnumerable().Where(r => !r.IsNull(key)).GroupBy(r => (string)r["Storey"])
                    .ToDictionary(g => g.Key, g => g.Max(r => (double)r[key]));
                if (envelope.Count == 0) continue;
                double height = levels[^1].Item2 - levels[0].Item2;
                double reference = 1 / (double)divisor;
                double scale = height / Math.Max(reference, envelope.Values.Max());
                var lines = new List<Stroke>
                {
                    new(0, 0, 0, height), new(reference * scale, 0, reference * scale, height, Layer.Omitted, $"1/{divisor:G6}")
                };
                int stride = Math.Max(1, levels.Length / 20);
                for (int i = 1; i < levels.Length; i++)
                {
                    var (name, z) = levels[i];
                    if (!envelope.TryGetValue(name, out double value)) continue;
                    string label = i == levels.Length - 1 || i % stride == 0 ? $"{name} • {value:G4}" : "";
                    lines.Add(new(0, z - levels[0].Item2, value * scale, z - levels[0].Item2,
                        value > reference ? Layer.Arrow : Layer.Solid, label));
                }
                profiles.Add(($"{key} • {_load.Text} {_direction.Text}", lines));
            }
            Plot("Level profiles", "Horizontal ratio • independent peak per level • amber reference • vertical elevation above selected base • missing values omitted", profiles);
            string solver;
            try
            {
                var drifts = Read(_model, "Story Drifts");
                var available = levels.Select(level => level.Item1).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var filtered = drifts.Clone();
                foreach (DataRow row in drifts.Rows)
                    if (Required(row, "OutputCase") == _load.Text &&
                        Required(row, "Direction").Equals(AlongX ? "X" : "Y", StringComparison.OrdinalIgnoreCase) &&
                        available.Contains(Required(row, "Story")))
                        filtered.ImportRow(row);
                foreach (DataColumn c in filtered.Columns)
                    if (c.ExtendedProperties["unit"] is string unit && !string.IsNullOrWhiteSpace(unit))
                        c.Caption = $"{c.ColumnName} ({unit})";
                ShowTable("ETABS Story Drifts", filtered);
                solver = "See the ETABS Story Drifts tab for solver drift.";
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or InvalidDataException)
            {
                solver = $"ETABS drift table unavailable. {ex.Message}";
            }
        _status.Text=solver+" Signed upper/lower ratio requires exact finished single-value linear-static case, complete joint rosters and explicit unique XY pairs (default 0.001 mm; reviewed deviation up to 50 mm). Spectrum/envelopes, missing or ambiguous points are NOT CHECKED; no maxima fallback or code compliance claim.";
        NativeConcurrentStoryWitness();
    }
}
