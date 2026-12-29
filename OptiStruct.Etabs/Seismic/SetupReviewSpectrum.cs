using System.Data;
using ETABSv1;

namespace CSiNET8PluginExample1;

internal sealed partial class SetupReviewForm
{
    private sealed record Excitation(string Direction, string Function, double Factor, string System, double Angle);

    private Excitation[] ReadExcitation(string c)
    {
        int n = 0;
        string[] direction = [], function = [], system = [];
        double[] factor = [], angle = [];
        Check(_model.LoadCases.ResponseSpectrum.GetLoads(c, ref n, ref direction, ref function, ref factor,
            ref system, ref angle), $"Read spectrum case {c}");
        Require(n > 0 && direction?.Length == n && function?.Length == n && system?.Length == n &&
            factor?.Length == n && angle?.Length == n && factor.All(double.IsFinite) && angle.All(double.IsFinite),
            $"Incomplete spectrum case {c}.");
        return Enumerable.Range(0, n).Select(i => new Excitation(direction[i], function[i], factor[i], system[i], angle[i])).ToArray();
    }

    private void ApplyExcitation(string c, Excitation[] terms)
    {
        var directions = terms.Select(t => t.Direction).ToArray();
        var functions = terms.Select(t => t.Function).ToArray();
        var factors = terms.Select(t => t.Factor).ToArray();
        var systems = terms.Select(t => t.System).ToArray();
        var angles = terms.Select(t => t.Angle).ToArray();
        Check(_model.LoadCases.ResponseSpectrum.SetLoads(c, terms.Length, ref directions, ref functions, ref factors,
            ref systems, ref angles), $"Set spectrum loads on {c}");
        var after = ReadExcitation(c);
        Require(terms.Length == after.Length && terms.Zip(after).All(pair =>
            pair.First.Direction == pair.Second.Direction && pair.First.Function == pair.Second.Function &&
            pair.First.System.Equals(pair.Second.System, StringComparison.OrdinalIgnoreCase) &&
            Near(pair.First.Factor, pair.Second.Factor) && Near(pair.First.Angle, pair.Second.Angle)),
            $"The assigned spectrum loads on {c} differ on readback.");
    }

    internal static EccentricityWriteForm.Table CopySpectrumOptions(EccentricityWriteForm.Table table,string from,string to)
    {
        int name=Array.IndexOf(table.Fields,"Name"),modal=Array.IndexOf(table.Fields,"ModalCase");
        if(name<0||modal<0||string.IsNullOrWhiteSpace(from)||string.IsNullOrWhiteSpace(to)||string.Equals(from,to,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Choose two different spectrum cases.");
        string[][] Cases(string id)=>table.Rows.Where(r=>r[name]==id).ToArray();
        var source=Cases(from);var target=Cases(to);
        if(source.Length==0||target.Length==0||source[0][modal].Length==0||source.Concat(target).Any(r=>r[modal]!=source[0][modal]))
            throw new InvalidDataException("Require both cases and the same modal basis.");
        string[] keys=["ModalCombo","RigidResp","f1","f2","RigidCombo","td","DirCombo","AbsSF","SignMethod","SignUserMode"];
        var columns=keys.Select(k=>Array.IndexOf(table.Fields,k)).ToArray();
        foreach(int i in columns)
            if(i<0||source.Any(r=>r[i]!=source[0][i])||target.Any(r=>r[i]!=target[0][i])||
                (source[0][i]!=target[0][i]&&!table.Importable[i]))throw new InvalidDataException("Missing, inconsistent or read-only spectrum option.");
        if(new[]{0,6,8}.Any(i=>string.IsNullOrWhiteSpace(source[0][columns[i]])))throw new InvalidDataException("Incomplete combination or sign method.");
        var rows=table.Rows.Select(r=>(string[])r.Clone()).ToArray();
        foreach(var row in rows.Where(r=>r[name]==to))foreach(int i in columns)row[i]=source[0][i];
        return table with{Rows=rows};
    }

    internal sealed record BatchTerm(string Case,string Direction,string Function,double Acceleration,double Angle,double Eccentricity);
    internal static BatchTerm[] ParseBatch(string text)
    {
        static double Number(string field)=>double.TryParse(field,System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture,out double d)&&double.IsFinite(d)?d:throw new InvalidDataException("Use finite dot-decimal values.");
        var terms=text.Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries).Select(line=>{
            var p=line.Split('\t',StringSplitOptions.TrimEntries);
            if(p.Length!=6||p[0].Length is 0 or >40||p[0].Any(c=>!char.IsLetterOrDigit(c)&&c!='_'&&c!='-')||
                p[1] is not ("U1" or "U2" or "U3")||p[2].Length==0||p[2].Any(char.IsControl))
                throw new InvalidDataException("Use a short case name, U1/U2/U3, exact function, acceleration, angle and eccentricity ratio.");
            var t=new BatchTerm(p[0],p[1],p[2],Number(p[3]),Number(p[4]),Number(p[5]));
            if(t.Acceleration<=0||Math.Abs(t.Angle)>360||t.Eccentricity is <0 or >1||t.Direction=="U3"&&t.Angle!=0)
                throw new InvalidDataException("Positive acceleration, angle within ±360° (zero for U3) and ratio 0 to 1 required.");
            return t;
        }).ToArray();
        if(terms.Length is 0 or >72)throw new InvalidDataException("Enter 1 to 72 excitation rows.");
        foreach(var g in terms.GroupBy(t=>t.Case,StringComparer.OrdinalIgnoreCase))
        {
            if(g.Any(t=>t.Case!=g.Key)||g.Select(t=>t.Direction).Distinct().Count()!=g.Count()||
                g.Where(t=>t.Direction!="U3").Select(t=>t.Angle).Distinct().Count()>1||
                g.Select(t=>t.Eccentricity).Distinct().Count()!=1||g.All(t=>t.Direction=="U3")&&g.First().Eccentricity!=0)
                throw new InvalidDataException("Each case needs one spelling, distinct directions, common horizontal angle and one eccentricity ratio (zero for vertical only).");
        }
        return terms;
    }

    private void SpectrumBatch()
    {
        _note.Text="New spectrum cases from reviewed ETABS functions. Paste six tab-separated fields per row without a heading. Use the same case name to combine directions. Confirm units, scale, damping and combination options before analysis.";
        var modal=Choice("Modal case",[""],editable:true);
        var basis=Field("Reviewed functions and factor basis",new TextBox{Width=300});
        Command("List functions and modes",()=>{
            int count=0;string[] names=[];
            Check(_model.Func.GetNameList(ref count,ref names,1),"Read spectrum functions");
            Require(count>0&&names.Length==count,"No spectrum functions.");
            modal.Items.Clear();modal.Items.AddRange(CaseNames(eLoadCaseType.Modal));
            var table=Table("Existing functions","Name","Ordinates");
            foreach(string name in names)table.Rows.Add(name,new LoadCaseCreator(_model).ReadSpectrum(name).Values.Length);
            Present(table,"Choose an existing modal case and check the function definitions.");
        });
        NextLine();
        var rows=Field("Case   direction   function   m/s²   angle °   eccentricity ratio",new TextBox{
            Multiline=true,AcceptsTab=true,Width=560,Height=104,ScrollBars=ScrollBars.Both,WordWrap=false});
        NextLine();
        var custom=Field("New function",new TextBox{Width=155});
        var points=Field("Period s   ordinate",new TextBox{Multiline=true,AcceptsTab=true,WordWrap=false,Width=245,Height=78,ScrollBars=ScrollBars.Both});
        Command("Preview reviewed 5% function",()=>PreviewCurve(NameOf(custom),NameOf(basis),SetupReviewMath.ReviewedCurve(points.Text)));
        Command("Preview batch",()=>{
            Snapshot();
            var source=ReportSource.Read(_model);
            ModelWriteGuard.Model(_model,source);
            string mode=NameOf(modal),review=NameOf(basis);
            var terms=ParseBatch(rows.Text);
            var cases=terms.GroupBy(t=>t.Case).ToArray();
            var reader=new LoadCaseCreator(_model);
            var curves=terms.Select(t=>t.Function).Distinct().ToDictionary(f=>f,reader.ReadSpectrum);
            double metres=GravityUnits.From(_units).Metres;
            void Verify()
            {
                Require(source==ReportSource.Read(_model)&&CaseNames(eLoadCaseType.Modal).Contains(mode),"Model or modal case changed.");
                foreach(var g in cases)UnusedName(g.Key);
                foreach(var (name,frozen) in curves)
                {
                    var now=reader.ReadSpectrum(name);
                    Require(frozen.Periods.SequenceEqual(now.Periods)&&frozen.Values.SequenceEqual(now.Values),"Function ordinates changed.");
                }
            }
            Verify();
            var table=Table("Batch response spectra","Case","Modal case","Direction","Function","m/s²","Factor in "+_units,"Angle °","Ecc ratio","Review basis");
            foreach(var t in terms)
            {
                Require(double.IsFinite(t.Acceleration/metres)&&t.Acceleration/metres>0,"Acceleration conversion out of range.");
                table.Rows.Add(t.Case,mode,t.Direction,t.Function,t.Acceleration,t.Acceleration/metres,t.Angle,t.Eccentricity,review);
            }
            Present(table,$"Create {cases.Length} spectrum cases using {mode}. Review all ordinates, damping and combination defaults. No analysis will run.",()=>{
                Verify();
                var rs=_model.LoadCases.ResponseSpectrum;
                foreach(var g in cases)
                {
                    UnusedName(g.Key);
                    Check(rs.SetCase(g.Key),"Create "+g.Key);
                    Check(rs.SetModalCase(g.Key,mode),"Assign modal case");
                    Check(rs.SetEccentricity(g.Key,g.First().Eccentricity),"Assign eccentricity");
                    ApplyExcitation(g.Key,g.Select(t=>new Excitation(t.Direction,t.Function,t.Acceleration/metres,"Global",t.Angle)).ToArray());
                    double ecc=0;string actual="";
                    Check(rs.GetModalCase(g.Key,ref actual),"Read assigned mode");
                    Check(rs.GetEccentricity(g.Key,ref ecc),"Read assigned eccentricity");
                    Require(actual==mode&&Near(ecc,g.First().Eccentricity),"Case readback differs.");
                }
            });
        });
    }

    private void Spectrum()
    {
        _note.Text = "IS 1893 (Part 1) 2016 • 5% dimensionless spectra. Import the two-column text file in ETABS, then select that function for an unused case name. Check damping and modal combination after creation.";
        var config = SeismicInputs();
        var function = Choice("Function", ["IS1893_2016_Spectrum"], editable: true);
        var modal = Choice("Modal case", ["Modal"], editable: true);
        var name = Field("New RS case", new TextBox { Text = "RS_X", Width = 120 });
        var axis = Choice("Excitation", ["U1", "U2", "U1 / U2 cases", "Rotated U1 pair"]);
        NextLine();
        var name2 = Field("Second case", new TextBox { Text = "RS_Y", Width = 120, Enabled = false });
        axis.SelectedIndexChanged += (_, _) => name2.Enabled = axis.SelectedIndex >= 2;
        var degrees = Number("Angle (°)", 0, -360, 360, 3);
        var offset = Number("Eccentricity (%)", 5, 0, 100, 3);
        var from=Choice("Options from",[""],editable:true);
        var to=Choice("Existing target",[""],editable:true);
        Command("Read functions and cases", () =>
        {
            int n = 0;
            string[] functions = [];
            Check(_model.Func.GetNameList(ref n, ref functions, 1), "List spectrum functions");
            if (n == 0) functions = [];
            Require(n >= 0 && (functions?.Length ?? 0) == n, "Incomplete function list.");
            function.Items.Clear();
            function.Items.AddRange(functions ?? []);
            modal.Items.Clear();
            modal.Items.AddRange(CaseNames(eLoadCaseType.Modal));
            var table = Table($"Spectrum cases • {_model.GetPresentUnits()}", "Case", "Direction", "Function", "Scale", "System", "Angle (°)");
            var spectrumCases=CaseNames(eLoadCaseType.ResponseSpectrum);
            foreach(var box in new[]{from,to}){box.Items.Clear();box.Items.AddRange(spectrumCases);}
            foreach (string c in spectrumCases)
                foreach (var e in ReadExcitation(c)) table.Rows.Add(c, e.Direction, e.Function, e.Factor, e.System, e.Angle);
            Present(table, $"Found {n} spectrum functions and {modal.Items.Count} modal cases. Select them above.");
        });
        NextLine();
        Command("Preview combination and sign options",()=>{
            Snapshot();
            var saved=ReportSource.Read(_model);
            ModelWriteGuard.Model(_model,saved);
            const string key="Load Case Definitions - Response Spectrum";
            var before=EccentricityWriteForm.ReadTable(_model,key);
            string source=NameOf(from),target=NameOf(to);
            var after=CopySpectrumOptions(before,source,target);
            var data=Table("Response spectrum options","Target","Field","Current","From "+source);
            int row=Array.FindIndex(before.Rows,r=>r[Array.IndexOf(before.Fields,"Name")]==target);
            for(int i=0;i<before.Fields.Length;i++)
                if(before.Rows[row][i]!=after.Rows[row][i])data.Rows.Add(target,before.Fields[i],before.Rows[row][i],after.Rows[row][i]);
            Require(data.Rows.Count>0,"Selected options are identical.");
            Present(data,$"Copy combination and sign options from {source} to {target}. Verify direction, mode and function applicability. Other pending edits may apply.",()=>{
                Require(saved==ReportSource.Read(_model)&&EccentricityWriteForm.Same(before,EccentricityWriteForm.ReadTable(_model,key)),"Spectrum definitions changed.");
                EccentricityWriteForm.Import(_model,key,before,after.Rows);
                Require(EccentricityWriteForm.Same(after,EccentricityWriteForm.ReadTable(_model,key)),"Spectrum readback differs.");
            });
        });
        Command("Preview spectrum", () =>
        {
            var c = config();
            var curve = SeismicHelper.GetIS1893_2016_Spectrum(c.SoilType);
            var data = Table($"5% spectrum • {c.SoilType}", "Period (s)", "Sa/g");
            for (int i = 0; i < curve.Periods.Length; i++) data.Rows.Add(curve.Periods[i], curve.SaOverG[i]);
            Present(data, "Dimensionless curve. Acceleration is applied once in the case scale factor.");
        });
        Command("Save function TXT…", () =>
        {
            var cfg = config();
            var curve = SeismicHelper.GetIS1893_2016_Spectrum(cfg.SoilType);
            using var dialog = new SaveFileDialog { Filter = "Tab-separated TXT|*.txt", FileName = $"Spectrum-{cfg.SoilType}.txt" };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            WriteText(dialog.FileName, string.Join(Environment.NewLine,
                curve.Periods.Zip(curve.SaOverG, (p, s) => FormattableString.Invariant($"{p:R}\t{s:R}"))));
            _status.Text = $"Saved {curve.Periods.Length} period and Sa/g pairs. Import as a 5% spectrum with no header.";
        });
        Command("Compare ETABS function",()=>CompareFunction(NameOf(function),config().SoilType));
        Command("Preview new function",()=>PreviewFunction(NameOf(function),config().SoilType));
        Command("Preview new cases", () =>
        {
            Snapshot();
            string m = NameOf(modal);
            var cfg = config();
            cfg.RSFunctionName = NameOf(function);
            double ratio = (double)offset.Value / 100;
            double sf = SeismicHelper.GetRS_ScaleFactor(cfg, GravityUnits.From(_units).Metres);
            var angles = SetupReviewMath.OrthogonalAngles((double)degrees.Value);
            var cases = new Dictionary<string, Excitation>(StringComparer.OrdinalIgnoreCase)
            {
                [NameOf(name)] = new(axis.SelectedIndex == 1 ? "U2" : "U1", cfg.RSFunctionName, sf, "Global", angles.First)
            };
            if (name2.Enabled)
            {
                bool rotated = axis.SelectedIndex == 3;
                Require(cases.TryAdd(NameOf(name2), new(rotated ? "U1" : "U2", cfg.RSFunctionName, sf, "Global",
                    rotated ? angles.Second : angles.First)), "Select distinct case names.");
            }
            void Verify()
            {
                foreach (string c in cases.Keys) UnusedName(c);
                Require(CaseNames(eLoadCaseType.Modal).Contains(m), "Select an existing modal case.");
                new LoadCaseCreator(_model).VerifySpectrum(cfg);
            }
            Verify();
            var table = Table($"Response spectrum • {_units}", "Case", "Modal case", "Direction", "Function", "Scale (model length/s²)", "Angle (°)", "Ecc. ratio");
            foreach (var (c, term) in cases) table.Rows.Add(c, m, term.Direction, term.Function, sf, term.Angle, ratio);
            Present(table, $"Create {string.Join(", ", cases.Keys)} with modal case {m} and verified ordinate samples for {cfg.SoilType}. Confirm function damping in ETABS.", () =>
            {
                Verify();
                var rs = _model.LoadCases.ResponseSpectrum;
                foreach (var (c, term) in cases)
                {
                    UnusedName(c);
                    Check(rs.SetCase(c), $"Create spectrum case {c}");
                    Check(rs.SetModalCase(c, m), $"Set modal reference on {c}");
                    Check(rs.SetEccentricity(c, ratio), $"Set eccentricity on {c}");
                    ApplyExcitation(c, [term]);
                    double ecc = 0, damping = 0;
                    string modalName = "";
                    Check(rs.GetModalCase(c, ref modalName), "Read modal reference");
                    Check(rs.GetEccentricity(c, ref ecc), "Read eccentricity");
                    Check(rs.GetDampConstant(c, ref damping), "Read constant damping");
                    Require(modalName == m && Near(ecc, ratio) && Near(damping, .05), $"Check modal reference, eccentricity or damping of {c} in ETABS.");
                }
            });
        });
    }

    private void ShearScaling()
    {
        _note.Text = "Compare absolute static and spectrum base reactions in a single global direction. Review the target and select only corresponding cases. The multiplier applies to every excitation in the named case. Keep a separate unscaled case for drift.";
        var stat = Choice("Static case", [], -1, true);
        var spec = Choice("Spectrum case", [], -1, true);
        var axis = Choice("Reaction", ["FX", "FY", "FZ"]);
        var target = Number("Target (%)", 100, .01m, 1000, 2);
        NextLine();
        var force = Number("Static shear (kN)", 0, 0, 1000000000000, 5);
        var dynamicForce = Number("Dynamic shear (kN)", 0, 0, 1000000000000, 5);
        var multiplier = Number("Multiplier", 1, .000001m, 100, 6);
        var manual = Toggle("Manual multiplier");
        multiplier.Enabled = false;
        manual.CheckedChanged += (_, _) => { multiplier.Enabled = manual.Checked; multiplier.Value = 1; };
        Excitation[]? snapshot = null;
        foreach (var choice in new[] { stat, spec, axis })
            choice.TextChanged += (_, _) =>
            {
                snapshot = null;
                force.Value = dynamicForce.Value = 0;
                multiplier.Value = 1;
            };
        foreach (var number in new[] { force, dynamicForce, target })
            number.ValueChanged += (_, _) => multiplier.Value = 1;
        NextLine();
        Command("Read case lists", () =>
        {
            stat.Items.Clear();
            spec.Items.Clear();
            stat.Items.AddRange(CaseNames(eLoadCaseType.LinearStatic));
            spec.Items.AddRange(CaseNames(eLoadCaseType.ResponseSpectrum));
            _status.Text = "Choose cases for a common axis. Read ETABS results or enter independently verified forces in kN.";
        });
        Command("Read base reactions", () =>
        {
            snapshot = null;
            force.Value = dynamicForce.Value = 0;
            multiplier.Value = 1;
            Snapshot();
            string s = NameOf(stat), c = NameOf(spec), field = axis.Text;
            Require(CaseNames(eLoadCaseType.LinearStatic).Contains(s) && CaseNames(eLoadCaseType.ResponseSpectrum).Contains(c),
                "Select existing linear static and spectrum cases.");
            var table = AnalysisTables.Read(_model, "Base Reactions");
            CheckSnapshot();
            Require(string.Equals((table.Columns[field]?.ExtendedProperties["unit"] as string)?.Trim(),
                _units.ToString().Split('_')[0], StringComparison.OrdinalIgnoreCase), "Cannot confirm reaction units.");
            double Reaction(string name)
            {
                var rows = table.AsEnumerable().Where(r => name.Equals(AnalysisTables.Required(r, "OutputCase"), StringComparison.OrdinalIgnoreCase)).ToArray();
                Require(rows.Length > 0, $"No reactions for {name}. Check ETABS display selection and analysis results.");
                return rows.Max(r => Math.Abs(AnalysisTables.Value(r, field))) * GravityUnits.From(_units).Kilonewtons;
            }
            double a = Reaction(s), b = Reaction(c);
            snapshot = ReadExcitation(c);
            force.Value = (decimal)a;
            dynamicForce.Value = (decimal)b;
            var t = Table("Peak absolute base reactions", "Case", "Axis", "Reaction (kN)");
            t.Rows.Add(s, field, a);
            t.Rows.Add(c, field, b);
            Present(t, "Confirm the reactions, then calculate a multiplier. These are independent absolute peaks.");
        });
        Command("Calculate multiplier", () =>
        {
            manual.Checked = false;
            double factor = SetupReviewMath.ScaleUp((double)force.Value, (double)dynamicForce.Value, (double)target.Value);
            Require(factor <= (double)multiplier.Maximum, "Multiplier exceeds 100. Check source cases and units.");
            multiplier.Value = decimal.Ceiling((decimal)factor * 1000000) / 1000000;
            var t = Table("Base shear comparison", "Static case", "RS case", "Axis", "Target (%)", "Static (kN)", "Dynamic (kN)", "Scale up");
            t.Rows.Add(stat.Text, spec.Text, axis.Text, target.Value, force.Value, dynamicForce.Value, multiplier.Value);
            Present(t, "Review the proposed multiplier before changing the spectrum case. Manual values can reduce the scale.");
        });
        Command("Preview scale", () =>
        {
            if (snapshot != null) CheckSnapshot();
            Snapshot();
            string c = NameOf(spec);
            Require(CaseNames(eLoadCaseType.ResponseSpectrum).Contains(c), "Choose a response spectrum case.");
            var before = ReadExcitation(c);
            Require(snapshot == null || before.SequenceEqual(snapshot), "The spectrum case changed since reading the reactions. Reload them.");
            if (!manual.Checked)
            {
                Require(before.Length == 1 && SetupReviewMath.IsAligned(before[0].Direction, before[0].System, before[0].Angle, axis.Text),
                    "Automatic scaling needs one global excitation aligned with the chosen reaction. Review rotated or combined cases independently.");
                Require(CaseNames(eLoadCaseType.LinearStatic).Contains(NameOf(stat)), "Choose a valid static reference case.");
                Require(multiplier.Value > 1, "Calculate the multiplier first. A factor of one needs no change.");
            }
            double factor = (double)multiplier.Value;
            var after = before.Select(e => e with { Factor = e.Factor * factor }).ToArray();
            Require(after.All(e => double.IsFinite(e.Factor)), "Invalid scaled factors.");
            var table = Table($"Revised factors • {_units}", "Case", "Load", "Function", "System", "Angle (°)", "Before", "Multiplier", "After");
            for (int i = 0; i < after.Length; i++)
                table.Rows.Add(c, before[i].Direction, before[i].Function, before[i].System, before[i].Angle, before[i].Factor, factor, after[i].Factor);
            string source = manual.Checked ? "Manual factor." : $"{axis.Text} • {stat.Text} {force.Value} kN against {dynamicForce.Value} kN, target {target.Value}%.";
            Present(table, $"{source} Multiply all {before.Length} excitation factors in {c} by {factor:G9}. " +
                (factor < 1 ? "Warning • this reduces the response." : "Reanalyse after applying."),
                Near(factor, 1) ? null : () =>
                {
                    Require(before.SequenceEqual(ReadExcitation(c)), "Spectrum loads changed after preview.");
                    ApplyExcitation(c, after);
                    snapshot = null;
                    multiplier.Value = 1;
                    force.Value = dynamicForce.Value = 0;
                    _status.Text = $"Verified revised factors for {c}. Reanalyse and compare fresh reactions.";
                });
        });
    }
}
