using System.Reflection;
using System.Windows.Forms;
using CSiNET8PluginExample1;
using ETABSv1;
using static WindLiveChecks;
using Setup = CSiNET8PluginExample1.ProjectSetup;

/// <summary>Project setup page: rules and file handling offline, storey reading and the real buttons in ETABS (--setup-live).</summary>
internal static partial class AssignmentLiveChecks
{
    private static DataGridView GridOf(Form form, string field) => (DataGridView)form.GetType().GetField(field, Any)!.GetValue(form)!;
    private static DataGridViewRow ItemRow(Form form, string text) => GridOf(form, "items").Rows.Cast<DataGridViewRow>().Single(r => $"{r.Cells["Item"].Value}" == text);
    private static void PressSave(Form form) => typeof(Control).GetMethod("OnClick", Any)!.Invoke(Named<Button>(form, "Save"), [EventArgs.Empty]);
    private static string Status(Form form) => ((Label)form.GetType().GetField("status", Any)!.GetValue(form)!).Text;

    /// <summary>Called by --apply-ui-offline.</summary>
    internal static void SetupOffline(Action<bool, string> must)
    {
        string folder = Directory.CreateTempSubdirectory("setup-").FullName;
        try
        {
            void Refused(Action act, string because, string label)
            {
                string said = "accepted";
                try { act(); } catch (InvalidDataException ex) { said = ex.Message; }
                must(said.Contains(because), $"project setup: {label} ({said})");
            }
            Setup With(string text, Func<Setup.Item, Setup.Item> edit, params Setup.Floor[] floors)
            {
                string id = Setup.Definitions.Single(d => d.Description == text).Ref;
                return new() { Items = Setup.New().Items.Select(i => i.Ref == id ? edit(i) : i).ToArray(), Floors = floors };
            }
            must(Setup.Definitions.Select(d => d.Ref).Distinct().Count() == Setup.Definitions.Length, "project setup: unique item references");
            must(Setup.New().Items.All(i => i.Status == Setup.Open), "project setup: starting values stay open until confirmed");
            string Start(string text) => Setup.New().Items.Single(i => i.Ref == Setup.Definitions.Single(d => d.Description == text).Ref).Value;
            foreach (string undecided in new[] { "Seismic zone", "Soil type", "Response reduction factor R", "Period rule", "Base dimension along X", "Net allowable bearing pressure", "Lowest expected gravity load on the floors" })
                must(Start(undecided) == "", $"project setup: '{undecided}' is not assumed");
            // Typed from IS 456 Table 18, 20.5, 23.2 and IS 16700 Table 5, 5.4.1, 7.2.
            foreach (var (item, value) in new[] { ("Earth pressure in ULS combinations", "Factored with the combination"), ("Fire tender factor in ULS combinations", "1.5"), ("Loads in P-Delta", "1.2 dead + 0.5 live (IS 16700 7.2 d)"),
                ("Column bending, ULS model", "0.7"), ("Column bending, SLS model", "0.9"), ("Wall in-plane, ULS model", "0.7"), ("Wall in-plane, SLS model", "0.9"), ("Beam bending, ULS model", "0.35"), ("Beam bending, SLS model", "0.7"),
                ("Slab bending, ULS model", "0.25"), ("Slab bending, SLS model", "0.35"), ("Slab in-plane, ULS model", "1"), ("Slab in-plane, SLS model", "1"),
                ("Gravity deflection limit", "20"), ("Terrace movement limit in earthquake: height divided by", "250"), ("Terrace movement limit in wind: height divided by", "500") })
                must(Setup.Definitions.Single(d => d.Description == item) is { } && double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double v) ? Setup.Parse(Start(item)) == v : Start(item) == value, $"project setup: starting value of '{item}' is {Start(item)}, code {value}");
            foreach (var (rule, h, d, seconds) in new[] { ("0.075", 30d, 0d, .9614), ("0.080", 30, 0, 1.0255), ("0.085", 30, 0, 1.0896), ("0.09", 30, 16, .675), ("0.0644", 100, 0, 4.0634), ("0.0672", 100, 0, 2.1250) })
                must(Math.Abs(Setup.PeriodRules.Single(r => r.Name.StartsWith(rule)).Seconds(h, d) - seconds) < 1e-3, $"project setup: period rule {rule} for {h} m gives {Setup.PeriodRules.Single(r => r.Name.StartsWith(rule)).Seconds(h, d):0.0000} s");

            Refused(() => With("Seismic zone", i => i with { Status = Setup.Closed }).Validate(), "enter a value", "closing an empty item refused");
            Refused(() => With("Seismic zone", i => i with { Value = "VI" }).Validate(), "not one of the choices", "unknown zone refused");
            Refused(() => With("Period used, X", i => i with { Value = "-1", Status = Setup.Closed }).Validate(), "above 0", "negative period refused");
            Refused(() => With("Period used, X", i => i with { Value = "1,5", Status = Setup.Closed }).Validate(), "decimal point", "decimal comma refused");
            Refused(() => With("Beam bending, ULS model", i => i with { Value = "35", Status = Setup.Closed }).Validate(), "not above 1", "modifier above 1 refused");
            Refused(() => With("Dewatering system", i => i with { Status = Setup.NotNeeded }).Validate(), "why it is not needed", "'Not needed' without a reason refused");
            Refused(() => With("Loads in P-Delta", i => i with { Value = Setup.Other, Status = Setup.Closed }).Validate(), "explain the choice", "'Other' without a note refused");
            var ground = new Setup.Floor("Ground", 4.5, "Landscape", "M50", "M50", "M30", true);
            Refused(() => With("Location", i => i, ground, ground with { Name = "GROUND" }).Validate(), "same name", "repeated floor refused");
            Refused(() => With("Location", i => i, ground with { SlabGrade = "" }).Validate(), "three grades", "checking a floor without all grades refused");
            Refused(() => With("Location", i => i, ground with { HeightM = 0 }).Validate(), "height above 0", "zero storey height refused");

            var (merged, dropped) = Setup.Merge([ground, ground with { Name = "First" }, ground with { Name = "Old roof" }], [("Roof", 3), ("First", 3.3), ("ground", 4.5)]);
            must(merged.Select(f => f.Name).SequenceEqual(["Roof", "First", "ground"]) && dropped.Single().Name == "Old roof", "project setup: floors follow the model order; missing floors are listed");
            must(merged[2] is { Confirmed: true, ColumnGrade: "M50" } && merged[1] is { Confirmed: false, HeightM: 3.3, ColumnGrade: "M50" } && merged[0] is { Confirmed: false, ColumnGrade: "" },
                "project setup: entries kept; a changed height needs checking again");

            string uls = Path.Combine(folder, "tower.uls.EDB"), sls = Path.Combine(folder, "tower.sls.EDB"), file = Setup.PathFor(uls);
            must(Path.GetFileName(file) == "tower.uls.setup.json" && Setup.Find(uls) == null, "project setup: file name follows the model");
            var saved = With("Seismic zone", i => i with { Value = "IV", Status = Setup.Closed, Note = "°C – तल" }, ground);
            string hash = saved.Save(file);
            var back = Setup.Load(file);
            must(back.Hash == hash && back.Setup.Items.SequenceEqual(saved.Items) && back.Setup.Floors.SequenceEqual(saved.Floors), "project setup: file reads back the same");
            must(Setup.Find(uls) == file && Setup.Find(sls) == file && Directory.GetFiles(folder).Length == 1, "project setup: a second model in the folder shares the file; no temporary file left");
            string other = Path.Combine(folder, "annex.setup.json"); File.Copy(file, other);
            must(Setup.Find(sls) == null && Setup.Find(uls) == file, "project setup: no guess between two files");
            byte[] whole = File.ReadAllBytes(file);
            try { With("Seismic zone", i => i with { Value = "VI" }).Save(file); } catch (InvalidDataException) { }
            must(File.ReadAllBytes(file).SequenceEqual(whole), "project setup: a refused save leaves the file unchanged");
            string json = File.ReadAllText(file);
            foreach (var (text, because, label) in new[] {
                (json.Replace("\"Version\": 1", "\"Version\": 2"), "version 2", "newer version refused"),
                (json.Replace("\"Ref\": \"D2\"", "\"Ref\": \"D99\""), "expected list", "unknown item refused"),
                (json.Replace("\"Value\": \"IV\"", "\"Value\": null"), "missing fields", "null value refused"),
                (json.Replace("\"HeightM\"", "\"Height\""), "not a readable", "unknown field refused"), ("{", "not a readable", "broken file refused") })
            {
                File.WriteAllText(other, text);
                Refused(() => Setup.Load(other), because, label);
            }

            // The page itself.
            using var form = new ProjectSetupForm(null);
            _ = form.Handle; foreach (var c in Tree(form)) _ = c.Handle;
            must(!Named<Button>(form, "Read floors from ETABS").Enabled, "project setup page: reading floors needs ETABS");
            form.OpenFrom(file);
            var zone = ItemRow(form, "Seismic zone");
            must($"{zone.Cells["Value"].Value}{zone.Cells["Status"].Value}" == "IVClosed" && GridOf(form, "floors").Rows[0].Cells[0].Value is "Ground", "project setup page: shows the opened file");
            zone.Cells["Value"].Value = "V";
            must(zone.Cells["Status"].Value is Setup.Open && Status(form).Contains("open again"), "project setup page: changing a closed value opens it again");
            zone.Cells["Status"].Value = Setup.Closed;
            var damping = ItemRow(form, "Damping");
            damping.Cells["Status"].Value = Setup.Closed;
            must(damping.Cells["Status"].Value is Setup.Open && Status(form).Contains("enter a value"), "project setup page: cannot close an empty item");
            var floor = GridOf(form, "floors").Rows[0];
            floor.Cells["Walls"].Value = "M40";
            must(floor.Cells[^1].Value is false && Status(form).Contains("needs checking again"), "project setup page: changing a floor clears its check");
            var show = Named<ComboBox>(form, "Show"); show.SelectedItem = "Design basis";
            must(GridOf(form, "items").Rows.Cast<DataGridViewRow>().Where(r => r.Visible).All(r => r.Cells["Section"].Value is "Design basis"), "project setup page: section filter");
            PressSave(form);
            var now = Setup.Load(file).Setup;
            must(Status(form).StartsWith("Saved to") && now.Items.Single(i => i.Ref == "D2") is { Value: "V", Status: Setup.Closed } && now.Floors[0].WallGrade == "M40", "project setup page: Save keeps hidden rows and writes the edits");
            With("Location", i => i with { Value = "Elsewhere" }).Save(file);
            whole = File.ReadAllBytes(file);
            damping.Cells["Value"].Value = "5"; PressSave(form);
            must(Status(form).Contains("changed by someone else") && File.ReadAllBytes(file).SequenceEqual(whole), "project setup page: another person's save is not overwritten");
        }
        finally { Directory.Delete(folder, true); }
    }

    internal static int RunSetup(string folder, int? pid = null)
    {
        using var answers = new DialogAnswers();
        return Session(folder, pid, [("project setup", ReadStoreys)]);
    }

    private static void ReadStoreys(cSapModel m, string folder, string name)
    {
        Ok(m.InitializeNewModel(eUnits.kN_m_C), "InitializeNewModel");
        Ok(m.File.NewGridOnly(3, 3.3, 4.5, 2, 2, L, L), "Three storeys");
        string file = Path.Combine(folder, "NOT_FOR_CONSTRUCTION_setup_uls.EDB"), sls = Path.Combine(folder, "NOT_FOR_CONSTRUCTION_setup_sls.EDB");
        SaveNew(m, file);
        Ok(m.SetPresentUnits(eUnits.N_mm_C), "Show the model in millimetres");
        string before = Setup.Hash(file);
        using (var form = Shown(new ProjectSetupForm(m)))
        {
            Press(form, "Read floors from ETABS");
            var rows = GridOf(form, "floors").Rows.Cast<DataGridViewRow>().Where(r => !r.IsNewRow).ToArray();
            string got = string.Join(", ", rows.Select(r => $"{r.Cells[0].Value} {r.Cells[1].Value}"));
            Expect(rows.Select(r => $"{r.Cells[1].Value}").SequenceEqual(["3.3", "3.3", "4.5"]), $"storeys in metres, top first, from a model shown in mm: {got}");
            Expect(Status(form).Contains("3 floors, 11.1 m"), "total height: " + Status(form));
            foreach (string c in new[] { "Columns", "Walls", "Beams and slabs" }) foreach (var r in rows) r.Cells[c].Value = "M40";
            foreach (var r in rows) r.Cells[^1].Value = true;
            PressSave(form);
            Expect(File.Exists(Setup.PathFor(file)) && Setup.Load(Setup.PathFor(file)).Setup.Floors.All(f => f.Confirmed), "saved beside the model: " + Status(form));
        }
        Expect(!m.GetModelIsLocked() && m.GetPresentUnits() == eUnits.N_mm_C && Setup.Hash(file) == before, "model file, units and lock unchanged");

        Ok(m.SetPresentUnits(eUnits.kN_m_C), "Metres");
        SaveNew(m, sls);
        int n = 0; double z0 = 0; string[] names = [], similar = []; double[] z = [], h = [], sh = []; bool[] master = [], splice = []; int[] colour = [];
        Ok(m.Story.GetStories_2(ref z0, ref n, ref names, ref z, ref h, ref master, ref similar, ref splice, ref sh, ref colour), "Storeys");
        string top = names[Array.IndexOf(z, z.Max())];
        Ok(m.Story.SetHeight(top, 3.6), "Raise the top storey");
        using (var form = Shown(new ProjectSetupForm(m)))
        {
            Expect(GridOf(form, "floors").Rows.Count == 4, "the SLS model opens the shared setup file");
            Press(form, "Read floors from ETABS");
            var rows = GridOf(form, "floors").Rows.Cast<DataGridViewRow>().Where(r => !r.IsNewRow).ToArray();
            Expect($"{rows[0].Cells[1].Value}" == "3.6" && rows[0].Cells[^1].Value is false && rows[0].Cells["Walls"].Value is "M40" && rows.Skip(1).All(r => r.Cells[^1].Value is true),
                "only the raised storey needs checking again; its grades are kept");
        }
    }
}
