using ETABSv1;
using NativeTable=CSiNET8PluginExample1.EccentricityWriteForm.Table;

namespace CSiNET8PluginExample1;

internal sealed partial class SetupReviewForm
{
    internal static NativeTable AssignMass(NativeTable table,string name,string mass,string[] available)
    {
        int c=Array.IndexOf(table.Fields,"Name"),m=Array.IndexOf(table.Fields,"MassSource");
        if(c<0||m<0||!table.Importable[m]||string.IsNullOrWhiteSpace(name)||string.IsNullOrWhiteSpace(mass)||
            !available.Contains(mass)||!table.Rows.Any(r=>r[c]==name)||
            table.Rows.Where(r=>r[c]==name).Select(r=>r[m]).Distinct().Count()!=1)
            throw new InvalidDataException("Require exact modal case, defined mass source and consistent editable MassSource rows.");
        var rows=table.Rows.Select(row=>{
            var copy=(string[])row.Clone();
            if(row[c]==name)copy[m]=mass;
            return copy;
        }).ToArray();
        return table with{Rows=rows};
    }

    internal static bool[] ModalFlags(string[] names,bool[] flags,string[] modal,string selected)
    {
        if(names.Length!=flags.Length||names.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=names.Length||
            !modal.Contains(selected)||modal.Except(names).Any()||modal.Distinct().Count()!=modal.Length)
            throw new InvalidDataException("Incomplete or ambiguous analysis case roster.");
        return names.Select((c,i)=>modal.Contains(c)?c==selected:flags[i]).ToArray();
    }

    // A single-source model can omit MassSource from the edit table even though
    // the display API returns the exact association when the field is requested.
    internal static string ObservedModalMass(cSapModel model, string name, bool ritz)
    {
        string key = "Modal Case Definitions - " + (ritz ? "Ritz" : "Eigen");
        string[] requested = ["Name", "MassSource"], included = [], data = [];
        int version = 0, count = 0;
        using var selection = new KeepSelection(model);
        int rc = model.DatabaseTables.GetTableForDisplayArray(key, ref requested, "All", ref version, ref included, ref count, ref data);
        if (rc != 0 || string.IsNullOrWhiteSpace(name) || count <= 0 || included == null || data == null ||
            included.Length != 2 || included.Distinct().Count() != 2 || data.Length != 2L * count ||
            !included.Contains("Name") || !included.Contains("MassSource"))
            throw new InvalidDataException($"Cannot verify {key} mass-source fields (ETABS {rc}).");
        int id = Array.IndexOf(included, "Name"), col = Array.IndexOf(included, "MassSource");
        var rows = Enumerable.Range(0, count).Where(i => data[2*i + id] == name).ToArray();
        if (rows.Length == 0 || string.IsNullOrWhiteSpace(data[2*rows[0] + col]))
            throw new InvalidDataException($"No explicit mass source returned for {name}.");
        string source = data[2*rows[0] + col];
        if (rows.Any(i => !string.IsNullOrEmpty(data[2*i + col]) && data[2*i + col] != source))
            throw new InvalidDataException($"Conflicting mass sources for {name}.");
        return source;
    }

    private void ModalAssignments(ComboBox name)
    {
        NextLine();
        var mass=Choice("Mass source",[""],editable:true);
        const string sources="Mass Source Definition";
        Command("List sources",()=>{
            var t=ModelAssignmentReview.NamedMassEvidence(_model);
            mass.Items.Clear();
            mass.Items.AddRange(t.Rows.Cast<System.Data.DataRow>().Select(r=>r["Source"].ToString()!).Distinct().ToArray());
            Present(t,"Choose a reviewed source. Check self-weight and multipliers before assignment.");
        });
        Command("Preview mass assignment",()=>{
            Snapshot();
            var saved=ReportSource.Read(_model);
            ModelWriteGuard.Model(_model,saved);
            string c=NameOf(name),selected=NameOf(mass);
            bool ritz=IsRitz(c);
            string key="Modal Case Definitions - "+(ritz?"Ritz":"Eigen");
            NativeTable Read(string k)=>EccentricityWriteForm.ReadTable(_model,k);
            var available=Read(sources);
            var massEvidence = NamedMassReview.AssignmentWitness(available.Fields, available.Rows, ReadMassPatterns(), selected);
            void VerifySource()
            {
                var current = Read(sources);
                Require(EccentricityWriteForm.Same(available, current) &&
                    NamedMassReview.AssignmentWitness(current.Fields, current.Rows, ReadMassPatterns(), selected).SequenceEqual(massEvidence),
                    "Mass sources or self-weight multipliers changed. Review the assignment again.");
            }
            int id=Array.IndexOf(available.Fields,"Name");
            Require(id>=0,"No source name field.");
            string observed=ObservedModalMass(_model,c,ritz);
            var before=Read(key);
            if(!before.Fields.Contains("MassSource"))
            {
                var observation=Table("Modal mass assignment","Case","Observed","Requested");
                observation.Rows.Add(c,observed,selected);
                Present(observation,"ETABS omitted the editable MassSource field. Read only. No change staged.");
                return;
            }
            var after=AssignMass(before,c,selected,available.Rows.Select(r=>r[id]).ToArray());
            int col=Array.IndexOf(before.Fields,"MassSource"),index=Array.IndexOf(before.Fields,"Name");
            var t=Table("Modal mass assignment","Case","Current","Proposed");
            Require(before.Rows.First(r=>r[index]==c)[col]==observed, "Modal display and edit table disagree.");
            t.Rows.Add(c,observed,selected);
            Present(t,$"Set mass source of {c} to {selected}. Other pending table edits may apply. Review stiffness dependencies.",()=>{
                Require(saved==ReportSource.Read(_model) && EccentricityWriteForm.Same(before,Read(key)), "Model or modal cases changed.");
                VerifySource();
                Require(ObservedModalMass(_model,c,ritz)==observed,"Modal source changed. Preview again.");
                EccentricityWriteForm.Import(_model,key,before,after.Rows);
                Require(EccentricityWriteForm.Same(after,Read(key)) && ObservedModalMass(_model,c,ritz)==selected,
                    "Modal table or observed assignment differs on readback.");
                VerifySource();
            });
        });
        var initial=Choice("Initial case",[""],editable:true);
        Command("List nonlinear cases",()=>{
            var names=CaseNames(eLoadCaseType.NonlinearStatic);
            initial.Items.Clear();initial.Items.AddRange(names);
            _status.Text="Select a reviewed nonlinear static case for initial stiffness.";
        });
        Command("Preview stiffness",()=>{
            Snapshot();
            var saved=ReportSource.Read(_model);
            ModelWriteGuard.Model(_model,saved);
            string c=NameOf(name),start=NameOf(initial);
            bool ritz=IsRitz(c);
            string Read()
            {
                Require(IsRitz(c)==ritz&&CaseNames(eLoadCaseType.NonlinearStatic).Contains(start),"Case or method changed.");
                string value="";
                Check(ritz?_model.LoadCases.ModalRitz.GetInitialCase(c,ref value):_model.LoadCases.ModalEigen.GetInitialCase(c,ref value),"Read initial stiffness");
                return value;
            }
            string before=Read();
            var t=Table("Modal stiffness","Case","Current initial case","Proposed");
            t.Rows.Add(c,before,start);
            Present(t,$"Use stiffness from {start} for {c}. Check dependencies and mass source.",()=>{
                Require(saved==ReportSource.Read(_model)&&before==Read(),"Source or initial case changed.");
                Check(ritz?_model.LoadCases.ModalRitz.SetInitialCase(c,start):_model.LoadCases.ModalEigen.SetInitialCase(c,start),"Assign initial stiffness");
                Require(Read()==start,"Initial stiffness mismatch.");
            });
        });
        Command("Preview sole active modal case",()=>{
            Snapshot();
            var saved=ReportSource.Read(_model);
            ModelWriteGuard.Model(_model,saved);
            string c=NameOf(name);
            var modal=CaseNames(eLoadCaseType.Modal);
            (string[] Names,bool[] Flags) Read()
            {
                string[] cases=[];bool[] flags=[];int count=0;
                Check(_model.Analyze.GetRunCaseFlag(ref count,ref cases,ref flags),"Read run flags");
                Require(count>0&&cases.Length==count&&flags.Length==count&&modal.SequenceEqual(CaseNames(eLoadCaseType.Modal)),"Run roster changed.");
                return (cases,flags);
            }
            var before=Read();
            var after=ModalFlags(before.Names,before.Flags,modal,c);
            var t=Table("Modal run selection","Modal case","Run now","Proposed");
            for(int i=0;i<after.Length;i++)if(modal.Contains(before.Names[i]))t.Rows.Add(before.Names[i],before.Flags[i],after[i]);
            Present(t,$"Flag only {c} among modal cases. Preserve other run flags. Check dependent cases separately.",()=>{
                bool Matches(bool[] expected){var now=Read();return now.Names.SequenceEqual(before.Names)&&now.Flags.SequenceEqual(expected);}
                Require(saved==ReportSource.Read(_model)&&Matches(before.Flags),"Run flags or source changed.");
                foreach(int i in Enumerable.Range(0,after.Length).Where(i=>before.Flags[i]!=after[i]).OrderByDescending(i=>after[i]))
                    Check(_model.Analyze.SetRunCaseFlag(before.Names[i],after[i],false),"Set run flag");
                Require(Matches(after),"Analysis run flag readback differs.");
            });
        });
    }
    private void ModalSetup()
    {
        _note.Text = "Create an Eigen or Ritz case, or adjust mode counts on a matching case. Updating preserves the existing load vectors, stiffness and advanced settings. New cases use the ETABS mass and stiffness defaults.";
        var name = Choice("Modal case", ["Modal"], editable: true);
        var kind = Choice("Method", ["Eigen", "Ritz"]);
        var minimum = Number("Min", 1, 1, 10000);
        var maximum = Number("Max", 12, 1, 10000);
        NextLine();
        var correctionLoad = Toggle("New Eigen correction vectors");
        var vectors = new[] { "UX", "UY", "UZ", "RX", "RY", "RZ" }.Select(d => Toggle(d, d is "UX" or "UY" or "RZ")).ToArray();
        var target = Number("Target (%)", 99, 0, 100, 2);
        var cycles = Number("Max cycles", 0, 0, 10000);
        void Method()
        {
            bool ritz = kind.SelectedIndex == 1;
            correctionLoad.Enabled = !ritz;
            target.Enabled = ritz || correctionLoad.Checked;
            foreach (var vector in vectors) vector.Enabled = target.Enabled;
            cycles.Enabled = ritz;
        }
        kind.SelectedIndexChanged += (_, _) => Method();
        correctionLoad.CheckedChanged += (_, _) => Method();
        (cSapModel Model, string File, string Case, bool Ritz, int Min, int Max)? loaded = null;
        void LoadSelection()
        {
            loaded = null;
            if (name.SelectedItem is not string c) return;
            bool ritz = IsRitz(c);
            var limits = ReadModes(c, ritz);
            kind.SelectedIndex = ritz ? 1 : 0;
            minimum.Value = limits.Min;
            maximum.Value = limits.Max;
            loaded = (_model, _model.GetModelFilename(), c, ritz, limits.Min, limits.Max);
            _status.Text = $"Loaded mode counts from {c}. Updating preserves the current vectors.";
        }
        // SelectionChangeCommitted can still expose the previous edit text.
        name.SelectedIndexChanged += (_, _) => Run(LoadSelection);
        Method();
        NextLine();
        Command("Read modal cases", () =>
        {
            var t = Table("Existing modal cases", "Case", "Method", "Minimum", "Maximum", "Initial case",
                "Starting or correction loads", "Eigen shift (Hz)", "Cutoff (Hz)", "Tolerance", "Auto shift", "Observed mass source");
            var names = CaseNames(eLoadCaseType.Modal);
            string selected = name.Text.Trim();
            loaded = null;
            name.Items.Clear();
            name.Items.AddRange(names);
            if (names.Length > 0)
                name.SelectedItem = names.FirstOrDefault(c => c.Equals(selected, StringComparison.OrdinalIgnoreCase)) ?? names[0];
            foreach (var c in names)
            {
                bool ritz = IsRitz(c);
                var modes = ReadModes(c, ritz);
                int n = 0;
                string[] types = [], loads = [];
                int[] cyc = [];
                bool[] correction = [];
                double[] goals = [];
                int code = ritz ? _model.LoadCases.ModalRitz.GetLoads(c, ref n, ref types, ref loads, ref cyc, ref goals)
                    : _model.LoadCases.ModalEigen.GetLoads(c, ref n, ref types, ref loads, ref goals, ref correction);
                bool complete = code == 0 && n > 0 && types?.Length == n && loads?.Length == n &&
                    goals?.Length == n && (ritz ? cyc?.Length : correction?.Length) == n;
                string detail = code == 0 && n == 0 ? "None" : complete
                    ? string.Join(", ", Enumerable.Range(0, n).Select(i => $"{types[i]} {loads[i]} {goals[i]:G6}% " +
                        (ritz ? $"cycles {cyc[i]}" : $"correction {correction[i]}"))) : $"Unavailable ({code})";
                string initial = "";
                int read = ritz ? _model.LoadCases.ModalRitz.GetInitialCase(c, ref initial) : _model.LoadCases.ModalEigen.GetInitialCase(c, ref initial);
                var row = t.Rows.Add(c, ritz ? "Ritz" : "Eigen", modes.Min, modes.Max, read == 0 ? initial : $"Unavailable ({read})", detail);
                try { row["Observed mass source"] = ObservedModalMass(_model, c, ritz); }
                catch (InvalidDataException ex) { row["Observed mass source"] = "NOT CHECKED — " + ex.Message; }
                if (!ritz)
                {
                    double shift = 0, cutoff = 0, tolerance = 0;
                    int auto = 0;
                    int parameters = _model.LoadCases.ModalEigen.GetParameters(c, ref shift, ref cutoff, ref tolerance, ref auto);
                    if (parameters == 0) { row[6] = shift; row[7] = cutoff; row[8] = tolerance; row[9] = auto; }
                    else row[6] = $"Unavailable ({parameters})";
                }
            }
            Present(t, $"{names.Length} modal cases. Type an unused name for a new case.");
        });
        Command("Suggest by storeys", () =>
        {
            int n = 0;
            string[] names = [];
            Check(_model.Story.GetNameList(ref n, ref names), "Read storey count");
            minimum.Value = 1;
            maximum.Value = SetupReviewMath.SuggestModes(n);
            _status.Text = $"Suggested maximum for {n} storeys. Check participation after analysis.";
        });
        Command("Edit existing vectors and Eigen parameters…", () => EditModalVectors(NameOf(name)));
        Command("Preview modal case", () =>
        {
            Snapshot();
            string c = NameOf(name);
            int min = (int)minimum.Value, max = (int)maximum.Value;
            bool ritz = kind.SelectedIndex == 1;
            bool update = CaseNames().Contains(c, StringComparer.OrdinalIgnoreCase);
            if (!update) UnusedName(c);
            else Require(IsRitz(c) == ritz, "Use the existing method or choose a new case name.");
            var previous = update ? ReadModes(c, ritz) : (0, 0);
            if (update)
                Require(loaded is { } source && ReferenceEquals(source.Model, _model) &&
                    source.File == _file && source.Case == c && source.Ritz == ritz &&
                    (source.Min, source.Max) == previous,
                    "Read modal cases and reselect the exact case before editing its mode counts.");
            var oldVectors = update ? ReadModalVectors(c, ritz) : [];
            var oldSettings = update ? ReadEigenOptions(c, ritz) : null;
            bool setVectors = !update && (ritz || correctionLoad.Checked);
            string[] starts = vectors.Where(v => v.Checked).Select(v => v.Text).ToArray();
            SetupReviewMath.CheckModes(min, max, ritz && !update, starts);
            Require(!setVectors || starts.Length > 0, "Select correction vectors or disable static correction.");
            int loop = (int)cycles.Value;
            double goal = (double)target.Value;
            var proposed = setVectors ? starts.Select(axis => new ModalVector("Accel", axis, goal, !ritz, ritz ? loop : 0)).ToArray() : oldVectors;
            var t = Table("Modal case changes", "Case", "Method", "Current min / max", "New min / max", "Starting loads");
            t.Rows.Add(c, kind.Text, update ? $"{previous.Item1} / {previous.Item2}" : "New", $"{min} / {max}",
                update ? "Unchanged" : setVectors ? $"{string.Join(", ", starts)} at {goal}% • " +
                    (ritz ? $"{loop} cycles" : "Static correction") : "Standard Eigen");
            if (update && previous == (min, max))
            {
                Present(t, $"Mode counts on {c} are unchanged. No edit staged.");
                return;
            }
            Present(t, update ? $"Change only mode counts on {c}." : $"Create {kind.Text} case {c}.", () =>
            {
                var cases = _model.LoadCases;
                if (update)
                    Require(IsRitz(c) == ritz && ReadModes(c, ritz) == previous && ReadModalVectors(c, ritz).SequenceEqual(oldVectors)
                        && ReadEigenOptions(c, ritz) == oldSettings, "Case changed after preview.");
                else
                {
                    UnusedName(c);
                    Check(ritz ? cases.ModalRitz.SetCase(c) : cases.ModalEigen.SetCase(c), $"Create {c}");
                }
                Check(ritz ? cases.ModalRitz.SetNumberModes(c, max, min) : cases.ModalEigen.SetNumberModes(c, max, min), "Set mode counts");
                if (setVectors) WriteVectors(c, ritz, proposed);
                Require(ReadModalVectors(c, ritz).SequenceEqual(proposed), "Modal vectors differ on readback.");
                if (update) Require(ReadEigenOptions(c, ritz) == oldSettings, "Eigen parameters changed. Inspect ETABS.");
                Require(IsRitz(c) == ritz && ReadModes(c, ritz) == (min, max), "Modal case differs on readback.");
            });
        });
        ModalAssignments(name);
    }

    private bool IsRitz(string c)
    {
        eLoadCaseType type = default;
        int subtype = 0;
        Check(_model.LoadCases.GetTypeOAPI(c, ref type, ref subtype), "Read modal method");
        Require(type == eLoadCaseType.Modal && subtype is 1 or 2, $"{c} is not a recognized Eigen or Ritz case.");
        return subtype == 2;
    }

    private (int Min, int Max) ReadModes(string c, bool ritz)
    {
        int min = 0, max = 0;
        Check(ritz ? _model.LoadCases.ModalRitz.GetNumberModes(c, ref max, ref min)
            : _model.LoadCases.ModalEigen.GetNumberModes(c, ref max, ref min), $"Read modes of {c}");
        return (min, max);
    }

    private void Analysis()
    {
        _note.Text = "Run only the analysis set already configured in ETABS. Save the model first. Check the proposed list and all dependencies. This operation may take time and lock the model.";
        string[] Flags()
        {
            int n = 0;
            string[] cases = [];
            bool[] flags = [];
            Check(_model.Analyze.GetRunCaseFlag(ref n, ref cases, ref flags), "Read analysis flags");
            Require(n > 0 && cases?.Length == n && flags?.Length == n, "Incomplete analysis flags.");
            return cases.Where((_, i) => flags[i]).ToArray();
        }
        void Status()
        {
            int n = 0;
            string[] names = [];
            int[] states = [];
            Check(_model.Analyze.GetCaseStatus(ref n, ref names, ref states), "Read case status");
            Require(n > 0 && names?.Length == n && states?.Length == n, "Incomplete case statuses.");
            var active = Flags();
            var t = Table("ETABS analysis", "Case", "Flagged to run", "Status");
            for (int i = 0; i < n; i++) t.Rows.Add(names[i], active.Contains(names[i]), states[i] switch
            {
                1 => "Not run", 2 => "Could not start", 3 => "Unfinished", 4 => "Finished", _ => $"Code {states[i]}"
            });
            int done = active.Select(c => Array.IndexOf(names, c)).Count(i => i >= 0 && states[i] == 4);
            Present(t, $"{done} of {active.Length} flagged cases finished. Review warnings and modal participation in ETABS.");
        }
        Command("Read flags and status", Status);
        static bool NeedsSwitch(int type, int process) => type != 1 || process != 1;
        string SolverChange()
        {
            int type = 0, process = 0, runs = 0, size = 0, threads = 0; string stiff = "";
            return _model.Analyze.GetSolverOption_3(ref type, ref process, ref runs, ref size, ref threads, ref stiff) == 0 && !NeedsSwitch(type, process) ? ""
                : $" The solver options change from solver {type}, process {process} to the Advanced solver inside ETABS (1, 1), because ETABS 24 can report success without solving otherwise.";
        }
        Command("Preview analysis", () =>
        {
            Snapshot();
            Require(!string.IsNullOrWhiteSpace(_file) && File.Exists(_file), "Save the ETABS model before analysis.");
            var names = Flags();
            Require(names.Length > 0, "Set analysis run flags in ETABS.");
            var t = Table("Flagged cases", "Case");
            foreach (var c in names) t.Rows.Add(c);
            Present(t, $"Run analysis for {names.Length} flagged case(s) and their dependencies. No run flags will be changed." + SolverChange(),
                () =>
                {
                    Require(names.SequenceEqual(Flags()), "Run flags changed.");
                    // Ensure ETABS 24 Advanced Solver (1) + GUI Process (1) so API RunAnalysis completes reliably instead of leaving cases NotRun.
                    int solverType = 0, solverProc = 0, numPar = 0, responseFileSize = 0, numThreads = 0;
                    string stiffCase = "";
                    Check(_model.Analyze.GetSolverOption_3(ref solverType, ref solverProc, ref numPar, ref responseFileSize, ref numThreads, ref stiffCase), "Read solver options");
                    bool switched = NeedsSwitch(solverType, solverProc);
                    if (switched) Check(_model.Analyze.SetSolverOption_3(1, 1, Math.Max(1, numPar), responseFileSize, numThreads, stiffCase ?? ""), "Set solver options");
                    int ran = _model.Analyze.RunAnalysis();
                    // ETABS 24 refuses this while the model holds results, so the earlier options are named instead.
                    bool restored = !switched || _model.Analyze.SetSolverOption_3(solverType, solverProc, numPar, responseFileSize, numThreads, stiffCase ?? "") == 0;
                    Check(ran, "Run analysis");
                    Status();
                    if (!restored) MessageBox.Show(this, $"The analysis ran. ETABS keeps the solver options while the model holds results. Yours were solver {solverType}, process {solverProc}: set them again under Analyze > Advanced SAPFire Options after you unlock the model.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                });
        });
    }
}
