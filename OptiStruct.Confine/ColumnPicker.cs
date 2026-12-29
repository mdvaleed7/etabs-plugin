using ETABSv1;

namespace CSiNET8PluginExample1;

internal static class ColumnPicker
{
    internal static (string Mark, double WidthMm, double DepthMm, bool Round)? Select(IWin32Window owner, cSapModel model)
    {
        using var dialog = new Form
        {
            Text = "Choose an ETABS concrete column", StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(960, 510), MinimumSize = new Size(690, 330), ShowInTaskbar = false
        };
        var grid = new DataGridView
        {
            Dock = DockStyle.Fill, ReadOnly = true, MultiSelect = false, RowHeadersVisible = false,
            AllowUserToAddRows = false, AllowUserToDeleteRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells
        };
        foreach (string title in new[] { "Storey", "Label", "ID", "Section", "Material", "Width (mm)", "Depth (mm)", "Availability",
            "ETABS section reinforcement (read only, size IDs, not design results)" })
            grid.Columns.Add(title, title);
        var use = new Button { Text = "Use dimensions", AutoSize = true, Enabled = false, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
        bar.Controls.AddRange([cancel, use]);
        var note = new Label { Dock = DockStyle.Top, Height = 48, Padding = new Padding(6) };
        dialog.Controls.AddRange([grid, bar, note]);
        dialog.CancelButton = cancel;
        dialog.AcceptButton = use;
        grid.SelectionChanged += (_, _) => use.Enabled = grid.SelectedRows.Count == 1 && grid.SelectedRows[0].Tag != null;
        dialog.Shown += (_, _) => grid.ClearSelection();
        try
        {
            var units = model.GetPresentUnits();
            double mm = GravityUnits.From(units).Metres * 1000;
            var frames = model.FrameObj;
            string[] ids = [], labels = [], stories = [];
            int count = 0, eligible = 0, unknown = 0;
            bool? verifiedEmpty = null;
            var rebar = new Dictionary<string, string>(StringComparer.Ordinal);
            if (frames.GetLabelNameList(ref count, ref ids, ref labels, ref stories) != 0 || count < 0 ||
                (ids?.Length ?? 0) != count || (labels?.Length ?? 0) != count || (stories?.Length ?? 0) != count)
                throw new InvalidOperationException("Could not read the frame list from ETABS.");

            for (int i = 0; i < count; i++)
            {
                string id = ids[i];
                var orientation = eFrameDesignOrientation.Null;
                if (string.IsNullOrWhiteSpace(id) || frames.GetDesignOrientation(id, ref orientation) != 0)
                {
                    unknown++;
                    continue;
                }
                if (orientation != eFrameDesignOrientation.Column) continue;
                string section = "", material = "";
                double width = 0, depth = 0;
                string reason = ReadSection(model, id, mm, ref section, ref material, ref width, ref depth, out bool circle, ref verifiedEmpty);
                if (reason == "" && !rebar.ContainsKey(section))
                    rebar.Add(section, RebarSettings(model.PropFrame, section, mm));
                int index = grid.Rows.Add(stories[i], labels[i], id, section, material, reason == "" ? width : null,
                    reason == "" ? depth : null, reason == "" ? circle ? "Circular" : "Rectangular" : reason,
                    reason == "" ? rebar[section] : "NOT CHECKED");
                if (reason != "") continue;
                grid.Rows[index].Tag = ($"{labels[i]} - {stories[i]} (ID {id})", width, depth, circle);
                eligible++;
            }
            if (model.GetPresentUnits() != units)
                throw new InvalidOperationException("ETABS units changed during the read. Reopen the picker.");
            note.Text = $"Width = T2 along local 3. Depth = T3 along local 2. Circular sections show the diameter twice.\n" +
                        $"{eligible} of {grid.Rows.Count} columns available. Frames with unreadable orientation: {unknown}.";
        }
        catch (Exception ex)
        {
            MessageBox.Show(owner, ex.Message, dialog.Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return null;
        }
        if (dialog.ShowDialog(owner) != DialogResult.OK || grid.SelectedRows.Count != 1) return null;
        return ((string, double, double, bool)?)grid.SelectedRows[0].Tag;
    }

    internal static string RebarSettings(cPropFrame props, string section, double mm)
    {
        string steel = "", ties = "", bar = "", tie = "";
        int layout = 0, confinement = 0, circular = 0, n3 = 0, n2 = 0, t3 = 0, t2 = 0;
        double cover = 0, spacing = 0;
        bool design = false;
        try
        {
            int rc = props.GetRebarColumn(section, ref steel, ref ties, ref layout, ref confinement,
                ref cover, ref circular, ref n3, ref n2, ref bar, ref tie, ref spacing, ref t3, ref t2, ref design);
            if (rc != 0) return $"NOT CHECKED (CSI {rc})";
        }
        catch (System.Runtime.InteropServices.COMException ex)
        {
            return $"NOT CHECKED (COM {ex.ErrorCode:X8})";
        }
        cover *= mm;
        spacing *= mm;
        if (!double.IsFinite(cover) || cover < 0 || !double.IsFinite(spacing) || spacing <= 0 ||
            string.IsNullOrWhiteSpace(bar) || string.IsNullOrWhiteSpace(tie) ||
            n3 < 0 || n2 < 0 || circular < 0 || (circular == 0 && (n3 == 0 || n2 == 0)))
            return "NOT CHECKED (incomplete section settings)";
        return FormattableString.Invariant(
            $"{(design ? "Design" : "Check")} mode | N3/N2/circle {n3}/{n2}/{circular} | bar {bar} | cover {cover:G8} mm | tie {tie} @ {spacing:G8} mm");
    }

    internal static string ReadSection(cSapModel model, string id, double mm, ref string section,
        ref string material, ref double width, ref double depth)
    {
        bool? verifiedEmpty = null;
        return ReadSection(model, id, mm, ref section, ref material, ref width, ref depth, ref verifiedEmpty);
    }

    // A locked batch can reuse the empty-table result only within its own verified model snapshot.
    internal static string ReadSection(cSapModel model, string id, double mm, ref string section,
        ref string material, ref double width, ref double depth, ref bool? verifiedEmpty)
    {
        string reason = ReadSection(model, id, mm, ref section, ref material, ref width, ref depth, out bool circle, ref verifiedEmpty);
        return reason.Length == 0 && circle ? "Beam trials require rectangular sections." : reason;
    }

    private static string ReadSection(cSapModel model, string id, double mm, ref string section,
        ref string material, ref double width, ref double depth, out bool circle, ref bool? verifiedEmpty)
    {
        circle = false;
        string auto = "", file = "", notes = "", guid = "", overwrite = MaterialOverrideEvidence.Sentinel;
        int colour = 0, symmetry = 0;
        eFramePropType shape = default;
        eMatType type = default;
        if (model.FrameObj.GetSection(id, ref section, ref auto) != 0 || string.IsNullOrWhiteSpace(section))
            return "Section unavailable";
        if (!string.IsNullOrWhiteSpace(auto)) return $"Auto select ({auto})";
        if (model.PropFrame.GetTypeOAPI(section, ref shape) != 0) return "Unknown shape";
        if (shape.ToString() == "Circle")
        {
            if (model.PropFrame.GetCircle(section, ref file, ref material, ref depth,
                ref colour, ref notes, ref guid) != 0) return "Circle unavailable";
            width = depth;
            circle = true;
        }
        else
        {
            if (shape != eFramePropType.Rectangular) return shape.ToString();
            if (model.PropFrame.GetRectangle(section, ref file, ref material, ref depth, ref width,
                ref colour, ref notes, ref guid) != 0) return "Rectangle unavailable";
        }
        // ETABS 24 can leave the output untouched when its frame overwrite table is empty.
        // Only use section material for a preview after the independent table and roster checks.
        int rc = model.FrameObj.GetMaterialOverwrite(id, ref overwrite);
        bool empty = rc == 1 && overwrite == MaterialOverrideEvidence.Sentinel &&
            (verifiedEmpty ??= MaterialOverrideEvidence.NativeEmptyFrameTable(model));
        if (!MaterialOverrideEvidence.Resolve(rc, overwrite, true, empty, out string actual, out _))
            return "Cannot verify overwrite";
        if (!string.Equals(actual, "None", StringComparison.OrdinalIgnoreCase)) material = actual;
        if (string.IsNullOrWhiteSpace(material) || model.PropMaterial.GetTypeOAPI(material, ref type, ref symmetry) != 0)
            return "Unknown material";
        if (type != eMatType.Concrete) return "Non-concrete";
        width *= mm;
        depth *= mm;
        return double.IsFinite(width) && double.IsFinite(depth) && width > 0 && depth > 0 ? "" : "Invalid dimensions";
    }
}
