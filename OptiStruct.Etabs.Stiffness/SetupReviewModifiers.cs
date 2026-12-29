using ETABSv1;
using System.Text.Json;

namespace CSiNET8PluginExample1;

internal sealed partial class SetupReviewForm
{
    private ComboBox _modifierBasis = null!;
    private void Modifiers()
    {
        _note.Text = "Multi-code concrete stiffness modifiers — IS 16700:2023 (Table 5/6), ACI 318-19 (Table 6.6.3.1.1(a)/(b) + TBI), " +
            "and Eurocode 2/8 (EN 1998-1 Cl. 4.3.1(7)). Effective ETABS stiffness = Section × Object; check the Effective column to avoid double-cracking.";
        int initialBasisIdx = !string.IsNullOrWhiteSpace(_initialModifierBasis)
            ? Array.IndexOf(SetupReviewMath.ModifierBases, _initialModifierBasis)
            : 0;
        if (initialBasisIdx < 0) initialBasisIdx = 0;
        var category = Choice("1  Member type", ["All Concrete", "Beam", "Column", "Wall", "Slab"],
            !string.IsNullOrWhiteSpace(_initialModifierBasis) ? 0 : 1);
        var basis = _modifierBasis = Choice("Code / stiffness basis", SetupReviewMath.ModifierBases, initialBasisIdx);
        basis.Width = 225;
        NextLine();
        var target = Choice("2  Assignment level", ["Object assignments", "Section properties"], 0);
        target.Width = 170; var selected = Toggle("Selected objects only", true);
        var story = Field("Storey filter (blank = all)", new TextBox { Width = 110 });
        NextLine();
        var bend = Number("3  Bending", .35m, .001m, 10, 3);
        var axial = Number("Axial / slab plane", 1, .001m, 10, 3);
        var shear = Number("Shear / wall F12", 1, .001m, 10, 3);
        var torsion = Number("Torsion J", 1, .001m, 10, 3);
        var slab = Toggle("Slab in-plane = bending");
        NextLine();
        var exact=Field("IS effective factors (CSV or KEEP)",new TextBox{Width=250});
        var adopted=Field("Adopted edition / amendment evidence",new TextBox{Width=290});
        var loadScope=Field("Load case / SLS vs ULS scope",new TextBox{Width=220});
        var mapping=Field("Actual local-DOF mapping evidence",new TextBox{Width=290});
        var reviewed=Toggle("Reviewed exact factors; no automatic code approval");
        var confirmDefaultMat=Toggle("Confirm ETABS 24 default section materials (no frame material overwrites)");
        void Preset()
        {
            bool custom=IsStiffnessReview.IsCustom(basis.Text);
            exact.Enabled=adopted.Enabled=loadScope.Enabled=mapping.Enabled=reviewed.Enabled=custom;
            if(custom){bend.Enabled=axial.Enabled=shear.Enabled=torsion.Enabled=slab.Enabled=false;reviewed.Checked=false;_note.Text="IS project-reviewed effective factors, separately for each frame/shell local DOF. Enter exact category, adopted edition/amendment, load scope, mapped factors, and confirm review to preview & apply on selected unlocked objects.";return;}
            if(TallBoundStudy.IsGenericBoundBasis(basis.Text)){bend.Enabled=axial.Enabled=shear.Enabled=torsion.Enabled=slab.Enabled=false;_note.Text="Upper/Lower bound: region-specific reviewed variant manifest only. Generic factors shown are not used or assignable. Open Upper/Lower reviewed variants below; separate soil SSI scope.";return;}
            _note.Text="ULS/SLS modifier review: effective ETABS stiffness is Section × Object. Verify material, local axes, shared properties and reviewed code edition; no blanket upper/lower assignments.";
            bool allConcrete = category.Text == "All Concrete";
            bool adjust = basis.Text != "Reset" && !allConcrete;
            bool frame = category.Text is "Beam" or "Column";
            if (!allConcrete)
            {
                var p = SetupReviewMath.ModifierPreset(category.Text, basis.Text);
                bend.Value = (decimal)p.Bending;
                axial.Value = (decimal)p.Axial;
                shear.Value = (decimal)p.Shear;
                torsion.Value = (decimal)p.Torsion;
                slab.Checked = p.ReduceSlabInPlane;
            }
            else
            {
                var p = SetupReviewMath.ModifierPreset("Beam", basis.Text);
                bend.Value = (decimal)p.Bending;
                axial.Value = (decimal)p.Axial;
                shear.Value = (decimal)p.Shear;
                torsion.Value = (decimal)p.Torsion;
                slab.Checked = SetupReviewMath.ModifierPreset("Slab", basis.Text).ReduceSlabInPlane;
            }
            if(IsStiffnessReview.IsReference(basis.Text))
            {
                _note.Text=(basis.Text=="Frame ULS"?"Legacy IS1893:2016 frame ULS reference; current 2025 code scope not verified. ":"IS16700:2023 BASE Table 5 A/I reference only; Amendment 1 (2025) not verified. ")+"Preserve shear/torsion/twist/transverse shear/mass/weight. Wall and membrane bending mapping held; no automatic Apply. Use IS reviewed exact factors for project-specific DOFs.";
                // Display reference values; do not allow unreviewed ad hoc changes to code-named basis.
                bend.Enabled=axial.Enabled=shear.Enabled=torsion.Enabled=slab.Enabled=false;
                return;
            }
            bend.Enabled = adjust;
            axial.Enabled = adjust && (frame || category.Text == "Slab");
            shear.Enabled = adjust && category.Text != "Slab";
            torsion.Enabled = adjust && frame;
            slab.Enabled = adjust && category.Text == "Slab";
        }
        basis.SelectedIndexChanged += (_, _) => Preset();
        category.SelectedIndexChanged += (_, _) => Preset();
        Preset();
        NextLine();
        Command("IS tall stability review…",()=>{using var review=new IsTallStabilityForm();LegacyDialogPresentation.Show(review,Handle,LegacyDialogPresentation.IsDark(this));}, preserveReadOnly:true);
        Command("4  Upper/Lower reviewed variants", () =>
        {
            var jurisdiction=basis.Text.StartsWith("ACI",StringComparison.OrdinalIgnoreCase)?TallCodeJurisdiction.US_ACI318_ASCE7:basis.Text.StartsWith("EC",StringComparison.OrdinalIgnoreCase)||basis.Text.StartsWith("Euro",StringComparison.OrdinalIgnoreCase)?TallCodeJurisdiction.Eurocode_EC2_EC8:TallCodeJurisdiction.Indian_IS16700;
            using var review=new TallBoundStudyForm(jurisdiction);LegacyDialogPresentation.Show(review,Handle,LegacyDialogPresentation.IsDark(this));
        }, preserveReadOnly: true);
        Command("Save settings…", () =>
        {
            Require(!IsStiffnessReview.IsCustom(basis.Text), "Reviewed exact IS values include project scope; use preview table export, not a generic settings file.");
            Require(!TallBoundStudy.IsGenericBoundBasis(basis.Text), "Upper/Lower factors require the reviewed scoped variant manifest; generic settings export is held.");
            Require(category.Text != "All Concrete", "Choose a single category (Beam, Column, Wall, or Slab) to save a profile file.");
            var profile = new SetupReviewMath.ModifierProfile(category.Text, basis.Text, bend.Value,
                axial.Value, shear.Value, torsion.Value, slab.Checked && slab.Enabled);
            profile.Validate();
            using var save = new SaveFileDialog { Filter = "Modifier settings|*.json", FileName = $"{profile.Basis}-{profile.Category}.json" };
            if (save.ShowDialog(this) != DialogResult.OK) return;
            WriteText(save.FileName, JsonSerializer.Serialize(profile, new JsonSerializerOptions { WriteIndented = true }));
            _status.Text = "Saved this category and its factors. Story, target mode and object selection are excluded.";
        });
        Command("Open settings…", () =>
        {
            using var open = new OpenFileDialog { Filter = "Modifier settings|*.json" };
            if (open.ShowDialog(this) != DialogResult.OK) return;
            Require(new FileInfo(open.FileName).Length <= 16384, "This settings file is too large.");
            var profile = JsonSerializer.Deserialize<SetupReviewMath.ModifierProfile>(File.ReadAllText(open.FileName))
                ?? throw new InvalidDataException("Empty settings file.");
            profile.Validate();
            category.SelectedItem = profile.Category;
            basis.SelectedItem = profile.Basis;
            bend.Value = profile.BendingFactor;
            axial.Value = profile.Axial;
            shear.Value = profile.Shear;
            torsion.Value = profile.Torsion;
            slab.Checked = profile.ReduceSlabInPlane;
            selected.Checked = true;
            story.Clear();
            _status.Text = "Loaded factors. Review target mode, selection and storey before applying.";
        });
        NextLine();
        Command("5  Read current factors", () => Present(ModelAssignmentReview.Modifiers(_model),
            "Section and object factors are shown separately. Effective ETABS stiffness = Section × Object."));
        Command("6  Preview current / proposed", () =>
        {
            Require(!TallBoundStudy.IsGenericBoundBasis(basis.Text), "Generic upper/lower-bound assignments are blocked. Review separately identified backstay and foundation sensitivity variants in the Tall Building studio; do not modify all members.");
            Snapshot();
            bool allConcrete = category.Text == "All Concrete";
            bool writeSection = target.SelectedIndex == 1;
            bool isBase=IsStiffnessReview.IsReference(basis.Text),isExact=IsStiffnessReview.IsCustom(basis.Text),isReviewOnly=isBase;
            IsStiffnessReview.Plan? plan=null;
            if(isExact)
            {
                Require(!allConcrete&&!writeSection&&selected.Checked,"Reviewed effective IS values require one category, selected object mode.");
                plan=IsStiffnessReview.Parse(category.Text,exact.Text,adopted.Text,loadScope.Text,mapping.Text,reviewed.Checked);
            }
            string reviewNote=isBase?(basis.Text=="Frame ULS"?" Legacy IS1893:2016 reference; current 2025 scope NOT CHECKED. Apply disabled (use 'IS reviewed exact effective factors' to apply reviewed DOFs).":" IS16700:2023 base reference; Amendment 1 (2025) and shell/model mapping NOT CHECKED. Apply disabled (use 'IS reviewed exact effective factors' to apply reviewed DOFs)."):isExact?" Reviewed project-effective IS factors verified against section modifiers and zero double-cracking. Ready to apply on unlocked model.":"";
            string[] kinds = allConcrete ? ["Beam", "Column", "Wall", "Slab"] : [category.Text];
            string Format(double[] values) => string.Join(" / ", values.Select(v => v.ToString("G6")));

            bool? frameEmptyEvidence = null;
            bool usedMaterialFallback = false;
            var frames = _model.FrameObj;
            var shells = _model.AreaObj;

            double[] ReadMod(string id, bool isFrame, bool isSection)
            {
                double[] v = [];
                int code = isSection
                    ? isFrame ? _model.PropFrame.GetModifiers(id, ref v) : _model.PropArea.GetModifiers(id, ref v)
                    : isFrame ? frames.GetModifiers(id, ref v) : shells.GetModifiers(id, ref v);
                Check(code, $"Read {(isSection ? "section" : "object")} modifiers of {id}");
                Require(v?.Length == (isFrame ? 8 : 10) && v.All(double.IsFinite), $"Incomplete modifiers on {id}.");
                return v??throw new InvalidDataException("Native modifier array missing.");
            }

            string ReadSectionName(string id, bool isFrame)
            {
                string prop = "", auto = "";
                Check(isFrame ? frames.GetSection(id, ref prop, ref auto) : shells.GetProperty(id, ref prop), $"Read section of {id}");
                return string.IsNullOrWhiteSpace(auto) || auto.Equals("None", StringComparison.OrdinalIgnoreCase) ? prop : "";
            }

            bool IsSelected(string id, bool isFrame)
            {
                if (!selected.Checked) return true;
                bool marked = false;
                Check(isFrame ? frames.GetSelected(id, ref marked) : shells.GetSelected(id, ref marked), $"Selection of {id}");
                return marked;
            }

            string ConcreteMaterial(string id, string prop, string kind, bool isFrame, out eShellType shellType)
            {
                shellType = default;
                if (!isFrame)
                {
                    bool opening = false;
                    Check(shells.GetOpening(id, ref opening), $"Read opening status of {id}");
                    if (opening) return "";
                }
                string material = "", notes = "", guid = "", overwrite = "";
                int color = 0;
                double thickness = 0;
                eSlabType slabType = default;
                eWallPropType wallType = default;
                int code = isFrame ? _model.PropFrame.GetMaterial(prop, ref material)
                    : kind == "Wall" ? _model.PropArea.GetWall(prop, ref wallType, ref shellType, ref material, ref thickness, ref color, ref notes, ref guid)
                    : _model.PropArea.GetSlab(prop, ref slabType, ref shellType, ref material, ref thickness, ref color, ref notes, ref guid);
                if (code != 0 || !isFrame && shellType is not (eShellType.ShellThin or eShellType.ShellThick or eShellType.Membrane)) return "";
                                overwrite = MaterialOverrideEvidence.Sentinel;
                int overrideRc = isFrame ? frames.GetMaterialOverwrite(id, ref overwrite) : shells.GetMaterialOverwrite(id, ref overwrite);
                if (isFrame && overrideRc == 1 && overwrite == MaterialOverrideEvidence.Sentinel && frameEmptyEvidence == null)
                    frameEmptyEvidence = MaterialOverrideEvidence.NativeEmptyFrameTable(_model);
                Require(MaterialOverrideEvidence.Resolve(overrideRc,overwrite,isFrame,frameEmptyEvidence==true,out overwrite,out bool reviewOnly),
                    $"Read material override of {id} failed (ETABS {overrideRc}); no verified default-material evidence.");
                usedMaterialFallback |= reviewOnly;
                if (!string.IsNullOrWhiteSpace(overwrite) && !overwrite.Equals("None", StringComparison.OrdinalIgnoreCase)) material = overwrite;
                eMatType type = default;
                int symmetry = 0;
                return _model.PropMaterial.GetTypeOAPI(material, ref type, ref symmetry) == 0 && type == eMatType.Concrete ? material : "";
            }

            double[] ComputeProposed(double[] before, string kind, bool isMembrane,double[]? sectionFactors=null)
            {
                if(isBase)return IsStiffnessReview.BaseReference(kind,basis.Text,before,isMembrane);
                if(isExact)return IsStiffnessReview.Propose(plan!,before,sectionFactors??throw new InvalidDataException("Actual section factors required."),isMembrane);
                if (allConcrete)
                {
                    var p = SetupReviewMath.ModifierPreset(kind, basis.Text);
                    return SetupReviewMath.Modifiers(before, kind, basis.Text == "Reset", p.Bending, p.Axial, p.Shear, p.Torsion, isMembrane, p.ReduceSlabInPlane);
                }
                return SetupReviewMath.Modifiers(before, kind, basis.Text == "Reset", (double)bend.Value, (double)axial.Value,
                    (double)shear.Value, (double)torsion.Value, isMembrane, slab.Checked);
            }

            string[] frameIds = [], areaIds = [];
            if (kinds.Any(k => k is "Beam" or "Column"))
            {
                int fc = 0;
                Check(frames.GetNameList(ref fc, ref frameIds), "List frame objects");
                if (fc == 0) frameIds = [];
            }
            if (kinds.Any(k => k is "Wall" or "Slab"))
            {
                int ac = 0;
                Check(shells.GetNameList(ref ac, ref areaIds), "List area objects");
                if (ac == 0) areaIds = [];
            }

            int skipped = 0, doubleCracked = 0;

            if (!writeSection)
            {
                var table = Table($"{basis.Text} • {category.Text} (Object mode)", "Category", "ID", "Storey", "Section",
                    "Section factors", "Object before", "Object after", "Effective (Sec × Obj)", "Action", "Reviewed code/load/mapping evidence");
                var edits = new List<(string Kind, bool IsFrame, string Id, string Prop, string Material, double[] Before, double[] Proposed, double[] Section)>();

                foreach (string kind in kinds)
                {
                    bool isFrame = kind is "Beam" or "Column";
                    foreach (string id in isFrame ? frameIds : areaIds)
                    {
                        if (!IsSelected(id, isFrame)) continue;
                        eFrameDesignOrientation ft = default;
                        eAreaDesignOrientation at = default;
                        Check(isFrame ? frames.GetDesignOrientation(id, ref ft) : shells.GetDesignOrientation(id, ref at), $"Orientation of {id}");
                        if (isFrame ? ft.ToString() != kind : at != (kind == "Wall" ? eAreaDesignOrientation.Wall : eAreaDesignOrientation.Floor)) continue;
                        string label = "", level = "";
                        Check(isFrame ? frames.GetLabelFromName(id, ref label, ref level) : shells.GetLabelFromName(id, ref label, ref level), $"Read storey of {id}");
                        if (!string.IsNullOrWhiteSpace(story.Text) && !level.Equals(story.Text.Trim(), StringComparison.OrdinalIgnoreCase)) continue;
                        string prop = ReadSectionName(id, isFrame);
                        if (string.IsNullOrEmpty(prop)) { skipped++; continue; }
                        string material = ConcreteMaterial(id, prop, kind, isFrame, out var shellType);
                        if (string.IsNullOrEmpty(material)) { skipped++; continue; }

                        var before = ReadMod(id, isFrame, false);
                        var secMods = ReadMod(prop, isFrame, true);
                        var change = ComputeProposed(before, kind, shellType == eShellType.Membrane,secMods);
                        var effective = SetupReviewMath.EffectiveProduct(secMods, change);
                        bool dbl = SetupReviewMath.HasDoubleReduction(secMods, change, isFrame);
                        if (dbl) doubleCracked++;
                        bool edit = !Same(before, change);
                        if (edit) edits.Add((kind, isFrame, id, prop, material, before, change, secMods));
                        string action = isReviewOnly?"REVIEW ONLY / NOT CHECKED":edit ? (dbl ? "Update (DOUBLE-CRACKED!)" : "Update") : (dbl ? "Unchanged (DOUBLE-CRACKED!)" : "Unchanged");
                        table.Rows.Add(kind, id, level, prop, Format(secMods), Format(before), Format(change), Format(effective), action,plan==null?reviewNote:plan.AdoptedEvidence+" | "+plan.LoadScope+" | "+plan.MappingEvidence);
                    }
                }

                string warn = doubleCracked > 0
                    ? $" WARNING: {doubleCracked} object(s) have BOTH section and object modifiers < 1.0 (double-cracking)! Switch Target to 'Section properties' or reset section modifiers."
                    : "";
                bool matBlocked = usedMaterialFallback && !confirmDefaultMat.Checked;
                if(matBlocked) warn += " ETABS 24.0.0 empty frame-material table corroborated; check 'Confirm ETABS 24 default section materials' above and preview again to enable Apply.";
                else if(usedMaterialFallback) warn += " Engineer confirmed default section materials (empty ETABS 24 frame overwrite table corroborated).";
                string order = "Frames: A/As2/As3/J/I22/I33/m/w | Shells: F11/F22/F12/M11/M22/M12/V13/V23/m/w";
                Present(table, $"Object mode: {edits.Count} proposed concrete object changes; skipped {skipped}.{warn}{reviewNote}\nOrder • {order}",
                    edits.Count == 0 || matBlocked || isReviewOnly || doubleCracked>0 ? null : () =>
                    {
                        foreach (var e in edits)
                        {
                            Require(IsSelected(e.Id, e.IsFrame) && ReadSectionName(e.Id, e.IsFrame) == e.Prop &&
                                ConcreteMaterial(e.Id, e.Prop, e.Kind, e.IsFrame, out _) == e.Material &&
                                Same(ReadMod(e.Id, e.IsFrame, false), e.Before) && Same(ReadMod(e.Prop, e.IsFrame, true), e.Section),
                                $"{e.Id} changed after preview. No assignments made.");
                        }
                        int completed = 0;
                        foreach (var e in edits)
                        {
                            var values = e.Proposed.ToArray();
                            Check(e.IsFrame ? frames.SetModifiers(e.Id, ref values) : shells.SetModifiers(e.Id, ref values),
                                $"Update {e.Kind} {e.Id} after {completed} assignments");
                            Require(Same(ReadMod(e.Id, e.IsFrame, false), e.Proposed), $"Readback mismatch on {e.Id}.");
                            completed++;
                        }
                    });
            }
            else
            {
                // Section property mode (PropFrame.SetModifiers / PropArea.SetModifiers) — clean ETABS practice avoiding double-cracking
                var table = Table($"{basis.Text} • {category.Text} (Section property mode)", "Category", "Section", "Objects",
                    "Section before", "Section after", "Sample Obj factors", "Effective (Sec × Obj)", "Action", "Reviewed code/load/mapping evidence");
                var secInfo = new Dictionary<(bool IsFrame, string Prop), (string Kind, bool IsMembrane, int ObjCount, double[] SampleObj, bool AnyObjReduced, bool CategoryConflict)>();

                foreach (string kind in kinds)
                {
                    bool isFrame = kind is "Beam" or "Column";
                    foreach (string id in isFrame ? frameIds : areaIds)
                    {
                        if (!IsSelected(id, isFrame)) continue;
                        eFrameDesignOrientation ft = default;
                        eAreaDesignOrientation at = default;
                        Check(isFrame ? frames.GetDesignOrientation(id, ref ft) : shells.GetDesignOrientation(id, ref at), $"Orientation of {id}");
                        if (isFrame ? ft.ToString() != kind : at != (kind == "Wall" ? eAreaDesignOrientation.Wall : eAreaDesignOrientation.Floor)) continue;
                        string label = "", level = "";
                        Check(isFrame ? frames.GetLabelFromName(id, ref label, ref level) : shells.GetLabelFromName(id, ref label, ref level), $"Read storey of {id}");
                        if (!string.IsNullOrWhiteSpace(story.Text) && !level.Equals(story.Text.Trim(), StringComparison.OrdinalIgnoreCase)) continue;
                        string prop = ReadSectionName(id, isFrame);
                        if (string.IsNullOrEmpty(prop)) { skipped++; continue; }
                        string material = ConcreteMaterial(id, prop, kind, isFrame, out var shellType);
                        if (string.IsNullOrEmpty(material)) { skipped++; continue; }

                        var objMods = ReadMod(id, isFrame, false);
                        int stiffCount = isFrame ? 6 : 8;
                        bool objReduced = objMods.Take(stiffCount).Any(v => v < 0.999999);
                        var key = (isFrame, prop);
                        if (!secInfo.TryGetValue(key, out var existing))
                        {
                            secInfo[key] = (kind, shellType == eShellType.Membrane, 1, objMods, objReduced, false);
                        }
                        else
                        {
                            bool conflict = existing.CategoryConflict || existing.Kind != kind;
                            secInfo[key] = (existing.Kind, existing.IsMembrane || shellType == eShellType.Membrane,
                                existing.ObjCount + 1, objReduced ? objMods : existing.SampleObj, existing.AnyObjReduced || objReduced, conflict);
                        }
                    }
                }

                var secEdits = new List<(string Kind, bool IsFrame, string Prop, double[] Before, double[] Proposed)>();
                int conflicts = 0;
                foreach (var ((isFrame, prop), info) in secInfo.OrderBy(p => p.Value.Kind).ThenBy(p => p.Key.Prop, StringComparer.OrdinalIgnoreCase))
                {
                    var before = ReadMod(prop, isFrame, true);
                    if (info.CategoryConflict)
                    {
                        conflicts++;
                        table.Rows.Add(info.Kind, prop, info.ObjCount, Format(before), Format(before), Format(info.SampleObj),
                            Format(SetupReviewMath.EffectiveProduct(before, info.SampleObj)), "SKIP (shared across categories — use Object mode)",reviewNote);
                        continue;
                    }
                    var change = ComputeProposed(before, info.Kind, info.IsMembrane);
                    var effective = SetupReviewMath.EffectiveProduct(change, info.SampleObj);
                    bool dbl = info.AnyObjReduced && change.Take(isFrame?6:8).Any(v=>v<.999999); // conservative section-wide hold; no sample-object blind spot
                    if (dbl) doubleCracked++;
                    bool edit = !Same(before, change);
                    if (edit) secEdits.Add((info.Kind, isFrame, prop, before, change));
                    string action = isReviewOnly?"REVIEW ONLY / NOT CHECKED":edit ? (dbl ? "Update section (Obj < 1.0!)" : "Update section") : "Unchanged";
                    table.Rows.Add(info.Kind, prop, info.ObjCount, Format(before), Format(change), Format(info.SampleObj), Format(effective), action,reviewNote);
                }

                string warn = (doubleCracked > 0 ? $" WARNING: {doubleCracked} section(s) have objects with Object modifiers < 1.0 (reset object modifiers to avoid double-cracking)." : "")
                            + (conflicts > 0 ? $" Skipped {conflicts} shared section(s) used by multiple categories." : "");
                bool matBlocked = usedMaterialFallback && !confirmDefaultMat.Checked;
                if(matBlocked) warn += " ETABS 24.0.0 empty frame-material table corroborated; check 'Confirm ETABS 24 default section materials' above and preview again to enable Apply.";
                else if(usedMaterialFallback) warn += " Engineer confirmed default section materials (empty ETABS 24 frame overwrite table corroborated).";
                string order = "Frames: A/As2/As3/J/I22/I33/m/w | Shells: F11/F22/F12/M11/M22/M12/V13/V23/m/w";
                Present(table, $"Section mode: {secEdits.Count} proposed concrete section property changes; skipped {skipped} objects.{warn} {reviewNote} Filtered section writes are held because shared properties can affect unselected objects.\nOrder • {order}",
                    secEdits.Count == 0 || matBlocked || isReviewOnly || doubleCracked>0 || selected.Checked || !string.IsNullOrWhiteSpace(story.Text) ? null : () =>
                    {
                        foreach (var e in secEdits)
                            Require(Same(ReadMod(e.Prop, e.IsFrame, true), e.Before), $"Section {e.Prop} changed after preview. No assignments made.");
                        int completed = 0;
                        foreach (var e in secEdits)
                        {
                            var values = e.Proposed.ToArray();
                            Check(e.IsFrame ? _model.PropFrame.SetModifiers(e.Prop, ref values) : _model.PropArea.SetModifiers(e.Prop, ref values),
                                $"Update section {e.Prop} after {completed} sections");
                            Require(Same(ReadMod(e.Prop, e.IsFrame, true), e.Proposed), $"Readback mismatch on section {e.Prop}.");
                            completed++;
                        }
                    });
            }
        });
    }
}
