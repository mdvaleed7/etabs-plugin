using System.Data;

namespace CSiNET8PluginExample1;

// The standalone tools have no parent report. An owned modal form may be several levels deep.
internal static partial class ScheduleExport
{
    internal static void Save(IWin32Window owner, DataTable table, DataTable? inputs = null)
    {
        var form = (owner as Control)?.FindForm();
        while (form != null && form is not Form1) form = form.Owner;
        if (form is Form1 host)
        {
            using var choice = new Form
            {
                Text = "Export table", StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
                ShowInTaskbar = false, ClientSize = new(510, 120), Padding = new(12)
            };
            var save = new Button { Text = "Save as file…", DialogResult = DialogResult.OK, Size = new(140, 34) };
            var add = new Button { Text = "Add to report", DialogResult = DialogResult.Yes, Size = new(150, 34) };
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Size = new(105, 34) };
            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
            bar.Controls.AddRange([save, add, cancel]);
            choice.Controls.AddRange([new Label
            {
                Dock = DockStyle.Fill, Text = "Save a separate file or keep the result and supplied calculation basis together in the Reports tab for this session."
            }, bar]);
            choice.AcceptButton = save;
            choice.CancelButton = cancel;
            var answer = choice.ShowDialog(owner);
            if (answer == DialogResult.Yes)
            {
                try
                {
                    host.AddToReport(table, inputs);
                    MessageBox.Show(owner, "Added to Reports. The copy stays unchanged until removed or the session closes.",
                        "Reports", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex) { MessageBox.Show(owner, ex.Message, "Reports", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                return;
            }
            if (answer != DialogResult.OK) return;
        }
        SaveFile(owner, table, inputs);
    }
}

public partial class Form1
{
    private readonly ListBox _sections = new() { Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true };
    private readonly TextBox _project = new() { AccessibleName = "Project", Width = 210 };
    private readonly TextBox _reference = new() { AccessibleName = "Document number", Width = 160 };
    private readonly TextBox _revision = new() { AccessibleName = "Revision", Width = 90 };
    private readonly TextBox _author = new() { AccessibleName = "Prepared by", Width = 180 };
    private readonly CheckBox _includeLogs = new() { Text = "Session logs", AutoSize = true, Checked = true };
    private readonly CheckBox _includeSlabs = new() { Text = "Slab screening", AutoSize = true, Checked = true };
    private readonly CheckBox _includeTables = new() { Text = "Checked Model Tables", AutoSize = true, Checked = true };

    internal void AddToReport(DataTable table, DataTable? inputs)
    {
        // Preserve the result and its supplied basis in ONE immutable list entry.
        var capture=ReportCapture.Take(table,inputs,DateTimeOffset.UtcNow);
        _sections.SelectedIndex=_sections.Items.Add(capture);
    }

    private void AddDrawing()
    {
        using var dialog=new ReportDrawingForm(_sections.SelectedItem as ReportCapture);
        if(dialog.ShowDialog(this)!=DialogResult.OK||dialog.Drawing==null)return;
        try{
            ReportDrawing.ValidateRoster(_sections.Items.Cast<object>().Append(dialog.Drawing).ToArray());
            _sections.SelectedIndex=_sections.Items.Add(dialog.Drawing);
        }catch(InvalidDataException ex){MessageBox.Show(this,ex.Message,"Reports",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
    }

    private void MoveSection(int step)
    {
        int i = _sections.SelectedIndex;
        if (i < 0 || i + step < 0 || i + step >= _sections.Items.Count) return;
        var section = _sections.Items[i];
        if(step==0&&!ReportDrawing.MayRemove(_sections.Items.Cast<object>().ToArray(),section))
        {
            MessageBox.Show(this,"Remove associated drawing(s) before removing this captured result.","Reports",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            return;
        }
        _sections.Items.RemoveAt(i);
        if (step != 0) _sections.Items.Insert(i + step, section);
        _sections.SelectedIndex = Math.Min(i + step, _sections.Items.Count - 1);
    }
}
