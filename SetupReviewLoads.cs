using System.Data;
using System.Globalization;
using ETABSv1;

namespace CSiNET8PluginExample1;

internal sealed partial class SetupReviewForm
{
    private void Patterns()
    {
        _note.Text = "Add an unused load pattern. Gravity patterns may have a corresponding linear case. A quake or wind pattern is only a definition. Configure its generator and loads in ETABS before analysing.";
        var name = Field("New pattern", new TextBox { Width = 145 });
        var kind = Choice("Type", ["Dead", "SuperDead", "Live", "ReduceLive", "Rooflive", "Quake", "Wind", "Other"]);
        var self = Number("Self-weight factor", 0, 0, 1, 3);
        var createCase = Toggle("Create static case", true);
        kind.SelectedIndexChanged += (_, _) =>
        {
            self.Value = 0;
            self.Enabled = kind.Text == "Dead";
            createCase.Checked = createCase.Enabled = kind.Text is not ("Wind" or "Quake");
        };
        NextLine();
        Dictionary<string, (eLoadPatternType Kind, double Self)> Inventory()
        {
            int count = 0;
            string[] names = [];
            Check(_model.LoadPatterns.GetNameList(ref count, ref names), "List patterns");
            if (count == 0) return new(StringComparer.OrdinalIgnoreCase);
            Require(count > 0 && names?.Length == count, "Incomplete pattern list.");
            var info = new Dictionary<string, (eLoadPatternType, double)>(StringComparer.OrdinalIgnoreCase);
            foreach (string p in names ?? [])
            {
                double factor = 0;
                eLoadPatternType type = default;
                Check(_model.LoadPatterns.GetLoadType(p, ref type), $"Pattern type of {p}");
                Check(_model.LoadPatterns.GetSelfWTMultiplier(p, ref factor), $"Self-weight factor of {p}");
                Require(double.IsFinite(factor), $"Invalid factor on {p}.");
                info.Add(p, (type, factor));
            }
            return info;
        }
        Command("Read patterns", () =>
        {
            var table = Table("Pattern inventory", "Name", "Type", "Self weight", "Case with same name");
            var cases = CaseNames().ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var (p, entry) in Inventory())
                table.Rows.Add(p, entry.Kind, entry.Self, cases.Contains(p));
            Present(table, "Matching names do not establish a case's actual load terms.");
        });
        Command("Preview new pattern", () =>
        {
            Snapshot();
            var p = NameOf(name);
            var type = Enum.Parse<eLoadPatternType>(kind.Text);
            double weight = (double)self.Value;
            bool automatic = createCase.Checked;
            void Verify()
            {
                UnusedName(p);
                var existing = Inventory();
                Require(!existing.ContainsKey(p), $"Pattern {p} already exists.");
                Require(weight == 0 || !existing.Values.Any(v => v.Self != 0), "Another pattern includes self weight already. Check double counting.");
            }
            Verify();
            var plan = Table("New pattern", "Name", "Type", "Self weight", "Create linear static case", "Automatic wind / seismic generator");
            plan.Rows.Add(p, type, weight, automatic, "None");
            Present(plan, $"Add {type} pattern {p}, self weight {weight}, linked case {automatic}. No additional loads or generator are assigned.", () =>
            {
                Verify();
                Check(_model.LoadPatterns.Add(p, type, weight, automatic), $"Create {p}");
                Require(Inventory().TryGetValue(p, out var actual) && actual.Kind == type && Near(actual.Self, weight),
                    "Pattern readback mismatch.");
                if (automatic)
                {
                    int n = 0;
                    string[] types = [], loads = [];
                    double[] factors = [];
                    Check(_model.LoadCases.StaticLinear.GetLoads(p, ref n, ref types, ref loads, ref factors), $"Read static case {p}");
                    Require(n == 1 && types is ["Load"] && loads.Length == 1 && loads[0] == p &&
                        factors.Length == 1 && Near(factors[0], 1), "Generated case differs on readback.");
                }
                else Require(!CaseNames().Contains(p, StringComparer.OrdinalIgnoreCase), "An unexpected load case was created.");
            });
        });
    }

    private sealed record MassSettings(bool Element, bool Added, bool Loads, string[] Patterns, double[] Factors)
    {
        internal bool Matches(MassSettings other) => Element == other.Element && Added == other.Added && Loads == other.Loads &&
            Patterns.Length == other.Patterns.Length && Patterns.Select((p, i) =>
            {
                int j = Array.IndexOf(other.Patterns, p);
                return j >= 0 && Near(Factors[i], other.Factors[j]);
            }).All(v => v);
    }

    private MassSettings ReadMass()
    {
        bool own = false, extra = false, loads = false;
        int n = 0;
        string[] names = [];
        double[] factors = [];
        Check(_model.PropMaterial.GetMassSource_1(ref own, ref extra, ref loads, ref n, ref names, ref factors), "Read mass factors");
        // ETABS 24 may return one null name and one zero factor when NumberLoads is zero.
        if (n == 0) return new(own, extra, loads, [], []);
        Require(n > 0 && names?.Length == n && factors?.Length == n &&
            names.All(s => !string.IsNullOrWhiteSpace(s)) && names.Distinct().Count() == n && factors.All(double.IsFinite),
            "Incomplete or duplicate mass factors.");
        return new(own, extra, loads, names ?? [], factors ?? []);
    }

    private void Mass()
    {
        _note.Text = "Inspect named mass definitions or use the named-source editor. The quick editor supports one source. Check self-weight and roof live load separately.";
        var element = Toggle("Element mass");
        var added = Toggle("Added mass");
        MassSettings? initial = null;
        string SingleSource()
        {
            var table = ModelAssignmentReview.Mass(_model);
            var column = table.Columns.Cast<DataColumn>().FirstOrDefault(c =>
                new[] { "name", "masssource", "masssourcename" }.Contains(c.ColumnName.Replace(" ", "").ToLowerInvariant()));
            Require(column != null, "A named mass definition could not be verified. Use ETABS to edit the source.");
            string[] sources = table.AsEnumerable().Select(r => r[column].ToString()!.Trim()).Where(s => s.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            Require(sources.Length == 1, "Use ETABS to edit multiple mass sources. The available setter has no name argument.");
            return sources[0];
        }
        string source = "";
        Command("View named definitions", () => Present(ModelAssignmentReview.Mass(_model), "Current mass definitions."));
        Command("Edit named sources…", () => { using var f=new NamedMassSourceForm(_model);f.ShowDialog(this); });
        Command("Review self-weight overlap", () => Present(ModelAssignmentReview.MassEvidence(_model),
            "Read-only unnamed source evidence. Confirm the source used by each case and reconcile total mass."));
        Command("Read editable factors", () =>
        {
            initial = null;
            _grid.DataSource = null;
            _grid.ReadOnly = true;
            Snapshot();
            source = SingleSource();
            initial = ReadMass();
            element.Checked = initial.Element;
            added.Checked = initial.Added;
            string[] names = [];
            int n = 0;
            Check(_model.LoadPatterns.GetNameList(ref n, ref names), "List load patterns");
            Require(n > 0 && names?.Length == n && initial.Patterns.All(names.Contains), "Check mass source patterns in ETABS.");
            var t = Table($"Mass source • {source}", "Pattern", "Type", "Self weight", "Factor");
            foreach (string name in names)
            {
                int index = Array.IndexOf(initial.Patterns, name);
                eLoadPatternType type = default;
                double self = 0;
                Check(_model.LoadPatterns.GetLoadType(name, ref type), $"Pattern type of {name}");
                Check(_model.LoadPatterns.GetSelfWTMultiplier(name, ref self), $"Self weight of {name}");
                Require(double.IsFinite(self), "Invalid self-weight multiplier.");
                t.Rows.Add(name, type, self.ToString("R", CultureInfo.InvariantCulture),
                    initial.Loads && index >= 0 ? initial.Factors[index].ToString("R", CultureInfo.InvariantCulture) : "0");
            }
            Present(t, $"Editing factors for {source}. Use a decimal point. Preview before writing.");
            _grid.ReadOnly = false;
            foreach (DataGridViewColumn col in _grid.Columns) col.ReadOnly = col.Name != "Factor";
            _grid.Columns["Factor"]!.DefaultCellStyle.BackColor = Color.AliceBlue;
        });
        Command("Preview mass", () =>
        {
            Require(initial != null && _grid.EndEdit() && _grid.DataSource is DataTable && !_grid.ReadOnly,
                "Read the editable factors first.");
            CheckSnapshot();
            var input = (DataTable)_grid.DataSource!;
            var terms = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            var plan = Table($"Mass source • {source}", "Pattern", "Type", "Self weight", "Previous", "Proposed", "Include");
            double selfWeight = element.Checked ? 1 : 0;
            foreach (DataRow row in input.Rows)
            {
                string name = (string)row["Pattern"];
                double factor = AnalysisTables.Value(row, "Factor");
                Require(factor >= 0, "Only nonnegative mass factors are supported.");
                if (factor > 0)
                {
                    Require(!element.Checked || AnalysisTables.Value(row, "Self weight") == 0,
                        $"Element mass and {name} both include self-weight.");
                    selfWeight += AnalysisTables.Value(row, "Self weight") * factor;
                    terms.Add(name, factor);
                }
                int i = Array.IndexOf(initial!.Patterns, name);
                plan.Rows.Add(name, row["Type"], row["Self weight"], initial.Loads && i >= 0 ? initial.Factors[i] : 0, factor, factor > 0);
            }
            Require(double.IsFinite(selfWeight), "Invalid effective self-weight factor.");
            Require(element.Checked || added.Checked || terms.Count > 0, "At least one source of mass is required.");
            var target = new MassSettings(element.Checked, added.Checked, terms.Count > 0, terms.Keys.ToArray(), terms.Values.ToArray());
            string warning = Near(selfWeight, 1) ? "" : $"Check total self-weight factor {selfWeight:G6}. ";
            Present(plan, $"{warning}Replace mass source {source}. Element mass {target.Element}, added mass {target.Added}, {terms.Count} pattern(s).", () =>
            {
                Require(source == SingleSource() && initial!.Matches(ReadMass()), "Mass definitions changed after reading.");
                foreach (DataRow row in input.Rows)
                {
                    string name = (string)row["Pattern"];
                    if (!terms.ContainsKey(name)) continue;
                    double current = 0;
                    eLoadPatternType type = default;
                    Check(_model.LoadPatterns.GetLoadType(name, ref type), $"Check type of {name}");
                    Check(_model.LoadPatterns.GetSelfWTMultiplier(name, ref current), $"Check self weight of {name}");
                    Require(type.ToString() == (string)row["Type"] && Near(current, AnalysisTables.Value(row, "Self weight")),
                        $"Pattern {name} changed after reading.");
                }
                bool own = target.Element, extra = target.Added, loads = target.Loads;
                var names = target.Patterns.ToArray();
                var factors = target.Factors.ToArray();
                Check(_model.PropMaterial.SetMassSource_1(ref own, ref extra, ref loads, names.Length, ref names, ref factors),
                    "Set mass source");
                Require(source == SingleSource() && target.Matches(ReadMass()), "Mass source readback mismatch.");
            });
        });
    }

    private void StaticSeismic()
    {
        _note.Text = "IS 1893 (Part 1) 2016 • preliminary static coefficients. Enter the reviewed periods and seismic weight. Export the directional schedule for ETABS. Verify minimum shear and applicable amendments separately.";
        var config = SeismicInputs();
        var tx = Number("Tx (s)", 1, .001m, 100, 3);
        var ty = Number("Ty (s)", 1, .001m, 100, 3);
        var ecc = Number("Eccentricity (%)", 5, 0, 100, 2);
        var weight = Number("Weight (kN)", 0, 0, 1000000000, 1);
        NextLine();
        Command("Read seismic patterns", () =>
        {
            var t = Table("Quake patterns", "Name", "Auto seismic code", "Self-weight multiplier");
            int n = 0;
            string[] names = [];
            Check(_model.LoadPatterns.GetNameList(ref n, ref names), "List patterns");
            if (n == 0) names = [];
            Require(n >= 0 && names?.Length == n, "Incomplete pattern list.");
            foreach (string name in names ?? [])
            {
                eLoadPatternType type = default;
                Check(_model.LoadPatterns.GetLoadType(name, ref type), "Read pattern type");
                if (type != eLoadPatternType.Quake) continue;
                string code = "";
                double self = 0;
                Check(_model.LoadPatterns.GetAutoSeismicCode(name, ref code), "Read auto seismic code");
                Check(_model.LoadPatterns.GetSelfWTMultiplier(name, ref self), "Read self weight");
                t.Rows.Add(name, code, self);
            }
            Present(t, $"{t.Rows.Count} quake patterns.");
        });
        Command("Preview X / Y schedule", () =>
        {
            var c = config();
            var t = Table($"Static review • Zone {c.Zone}, Z {c.ZoneFactor}, I {c.ImportanceFactorValue}, R {c.R}, {c.SoilType}, W {weight.Value} kN",
                "Direction", "Offset / width", "Period (s)", "Static Sa/g", "Ah", "Ah × W (kN)", "Table 7 minimum (kN)");
            foreach (var (axis, period) in new[] { ("X", (double)tx.Value), ("Y", (double)ty.Value) })
            {
                double ah = SetupReviewMath.HorizontalCoefficient(c, period);
                foreach (double ratio in new[] { 0d, (double)ecc.Value / 100, -(double)ecc.Value / 100 }.Distinct())
                    t.Rows.Add(axis, ratio, period, SeismicHelper.GetSpectralAcceleration(c.SoilType, period), ah,
                        weight.Value == 0 ? DBNull.Value : ah * (double)weight.Value,
                        weight.Value == 0 ? DBNull.Value : SeismicHelper.MinimumBaseShearRatio(c.Zone) * (double)weight.Value);
            }
            Present(t, "Preview only. Set IS 1893 auto-seismic definitions in ETABS. A zero input weight leaves shear columns empty.");
        });
    }

    private void Vertical()
    {
        _note.Text = "Create one linear static UZ acceleration case using a reviewed vertical ordinate. Check sign and units in ETABS. The soil selector does not modify the manual vertical ordinate.";
        var config = SeismicInputs();
        var name = Field("New case", new TextBox { Text = "EQ_Z", Width = 135 });
        var ordinate = Number("Vertical Sa/g", 2.5m, .001m, 100, 3);
        var sign = Choice("UZ sign", ["Positive", "Negative"]);
        Command("Preview UZ", () =>
        {
            Snapshot();
            string c = NameOf(name);
            UnusedName(c);
            var settings = config();
            double sf = SetupReviewMath.VerticalAcceleration(settings, (double)ordinate.Value, GravityUnits.From(_units).Metres)
                * (sign.SelectedIndex == 0 ? 1 : -1);
            var t = Table($"Vertical acceleration • {_units}", "Case", "Load", "Z", "I", "R", "Vertical Sa/g", "Acceleration (model length/s²)");
            t.Rows.Add(c, "UZ", settings.ZoneFactor, settings.ImportanceFactorValue, settings.R, ordinate.Value, sf);
            Present(t, $"Create linear static case {c} with UZ multiplier {sf:G9} in {_units} length/s².", () =>
            {
                UnusedName(c);
                var linear = _model.LoadCases.StaticLinear;
                string[] types = ["Accel"], loads = ["UZ"];
                double[] factors = [sf];
                Check(linear.SetCase(c), $"Create {c}");
                Check(linear.SetLoads(c, 1, ref types, ref loads, ref factors), "Assign vertical acceleration");
                int n = 0;
                types = []; loads = []; factors = [];
                Check(linear.GetLoads(c, ref n, ref types, ref loads, ref factors), "Read acceleration");
                Require(n == 1 && types is ["Accel"] && loads is ["UZ"] && factors.Length == 1 && Near(factors[0], sf),
                    "Vertical case readback mismatch.");
            });
        });
    }
}
