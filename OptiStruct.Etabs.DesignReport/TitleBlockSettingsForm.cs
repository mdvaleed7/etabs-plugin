using System.Drawing;
using System.Windows.Forms;

namespace CSiNET8PluginExample1;

/// <summary>
/// Persistent Title Block, Company Logo, Paper Layout and Number Format settings dialog.
/// Shared by FluentHubWindow, ReportComposerForm and LoadingDiagramStudioForm.
/// </summary>
internal sealed class TitleBlockSettingsForm : Form
{
    private readonly ReportBranding _working;
    private readonly string? _customPath;

    private readonly TextBox _company = new() { Multiline = true, Height = 58, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill };
    private readonly TextBox _project = new() { Dock = DockStyle.Fill };
    private readonly TextBox _projectRef = new() { Dock = DockStyle.Fill };
    private readonly TextBox _revision = new() { Dock = DockStyle.Fill };
    private readonly TextBox _client = new() { Dock = DockStyle.Fill };
    private readonly TextBox _designedBy = new() { Dock = DockStyle.Fill };
    private readonly TextBox _designedOrg = new() { Dock = DockStyle.Fill };
    private readonly TextBox _checkedBy = new() { Dock = DockStyle.Fill };
    private readonly TextBox _approvedBy = new() { Dock = DockStyle.Fill };

    private readonly PictureBox _logoPreview = new()
    {
        Size = new Size(160, 68),
        SizeMode = PictureBoxSizeMode.Zoom,
        BorderStyle = BorderStyle.FixedSingle,
        BackColor = Color.White
    };
    private readonly Label _logoStatus = new() { AutoSize = true, MaximumSize = new Size(320, 36) };
    private readonly NumericUpDown _logoWidthCm = new() { Minimum = 1, Maximum = 10, DecimalPlaces = 1, Increment = 0.5m, Width = 70 };
    private readonly CheckBox _showLogoInHeader = new() { Text = "Show logo & company in running page header", AutoSize = true };

    private readonly ComboBox _paper = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 80 };
    private readonly ComboBox _orientation = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
    private readonly CheckBox _roundResults = new() { Text = "Format numeric results to fixed decimal places", AutoSize = true };
    private readonly NumericUpDown _decimals = new() { Minimum = 0, Maximum = 6, Width = 60 };
    private readonly CheckBox _trimZeros = new() { Text = "Drop trailing zeros (small nonzero values kept exact)", AutoSize = true };

    internal ReportBranding Result { get; private set; }

    public TitleBlockSettingsForm(ReportBranding? initial = null, string? customSavePath = null)
    {
        _customPath = customSavePath;
        _working = (initial ?? ReportBranding.Load(customSavePath)).Clone();
        Result = _working.Clone();

        Text = "Report Title Block, Branding & Number Format";
        Size = new Size(760, 660);
        MinimumSize = new Size(680, 580);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = false;

        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(16) };
        var stack = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1
        };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        // 1. Company & Logo
        var grpCompany = new GroupBox { Text = "Company & Logo", Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(10), Margin = new Padding(0, 0, 0, 10) };
        var compGrid = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2 };
        compGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140));
        compGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        AddField(compGrid, 0, "Company / Address", _company);

        var logoRow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        var btnBrowseLogo = new Button { Text = "Choose logo…", AutoSize = true };
        var btnClearLogo = new Button { Text = "Remove logo", AutoSize = true };
        btnBrowseLogo.Click += (_, _) => BrowseLogo();
        btnClearLogo.Click += (_, _) => { _working.ClearLogo(); RefreshLogoPreview(); };
        var logoControls = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, Margin = new Padding(10, 0, 0, 0) };
        var logoButtons = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0) };
        logoButtons.Controls.AddRange([btnBrowseLogo, btnClearLogo]);
        var logoWidthRow = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 4, 0, 0) };
        logoWidthRow.Controls.AddRange([new Label { Text = "Logo width (cm):", AutoSize = true, Margin = new Padding(0, 5, 4, 0) }, _logoWidthCm]);
        logoControls.Controls.AddRange([logoButtons, _logoStatus, logoWidthRow, _showLogoInHeader]);
        logoRow.Controls.AddRange([_logoPreview, logoControls]);
        AddField(compGrid, 1, "Company logo", logoRow);
        grpCompany.Controls.Add(compGrid);

        // 2. Project & Sign-off Metadata
        var grpProject = new GroupBox { Text = "Project & Sign-Off Fields (Title Block)", Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(10), Margin = new Padding(0, 0, 0, 10) };
        var projGrid = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 4 };
        projGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 115));
        projGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        projGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 115));
        projGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        AddPair(projGrid, 0, "Project name", _project, "Project / Doc ref", _projectRef);
        AddPair(projGrid, 1, "Client", _client, "Revision", _revision);
        AddPair(projGrid, 2, "Designed by", _designedBy, "Organisation", _designedOrg);
        AddPair(projGrid, 3, "Checked by", _checkedBy, "Approved by", _approvedBy);
        grpProject.Controls.Add(projGrid);

        // 3. Default Paper & Number Format
        var grpFormat = new GroupBox { Text = "Default Paper Layout & Number Format", Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(10), Margin = new Padding(0, 0, 0, 10) };
        var fmtStack = new FlowLayoutPanel { Dock = DockStyle.Top, FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
        var paperRow = new FlowLayoutPanel { AutoSize = true };
        _paper.Items.AddRange(["A4", "A3"]);
        _orientation.Items.AddRange(["Portrait", "Landscape"]);
        paperRow.Controls.AddRange([
            new Label { Text = "Default report paper:", AutoSize = true, Margin = new Padding(0, 6, 6, 0) },
            _paper,
            new Label { Text = "Orientation:", AutoSize = true, Margin = new Padding(14, 6, 6, 0) },
            _orientation
        ]);
        var decRow = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 6, 0, 0) };
        decRow.Controls.AddRange([
            _roundResults,
            new Label { Text = "Places (0–6):", AutoSize = true, Margin = new Padding(12, 5, 4, 0) },
            _decimals
        ]);
        fmtStack.Controls.AddRange([paperRow, decRow, _trimZeros]);
        grpFormat.Controls.Add(fmtStack);

        var note = new Label
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            MaximumSize = new Size(680, 0),
            ForeColor = UiTheme.Muted,
            Text = "Saved locally for all future ETABS Helper sessions (%AppData%\\EtabsHelper\\branding.json). Rounding affects displayed floating-point outputs only; calculation inputs and SHA-256 provenance digests always preserve full unrounded precision."
        };

        stack.Controls.Add(grpCompany, 0, 0);
        stack.Controls.Add(grpProject, 0, 1);
        stack.Controls.Add(grpFormat, 0, 2);
        stack.Controls.Add(note, 0, 3);
        scroll.Controls.Add(stack);

        // Docked bottom bar (never clipped)
        var bottom = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(12, 8, 12, 10),
            AutoSize = true,
            BackColor = Color.White
        };
        var btnCancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true, MinimumSize = new Size(92, 32) };
        var btnSave = new Button { Text = "Save Title Block", AutoSize = true, MinimumSize = new Size(140, 32) };
        UiTheme.StylePrimaryButton(btnSave);
        btnSave.Click += (_, _) => SaveAndClose();
        bottom.Controls.AddRange([btnCancel, btnSave]);
        AcceptButton = btnSave;
        CancelButton = btnCancel;

        Controls.AddRange([scroll, bottom]);
        UiTheme.Apply(this);
        UiTheme.StylePrimaryButton(btnSave);
        Populate();
    }

    private static void AddField(TableLayoutPanel grid, int row, string label, Control control)
    {
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 6, 8, 4) }, 0, row);
        control.Margin = new Padding(0, 3, 0, 6);
        grid.Controls.Add(control, 1, row);
    }

    private static void AddPair(TableLayoutPanel grid, int row, string l1, Control c1, string l2, Control c2)
    {
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.Controls.Add(new Label { Text = l1, AutoSize = true, Margin = new Padding(0, 6, 6, 4) }, 0, row);
        c1.Margin = new Padding(0, 3, 12, 6);
        grid.Controls.Add(c1, 1, row);
        grid.Controls.Add(new Label { Text = l2, AutoSize = true, Margin = new Padding(0, 6, 6, 4) }, 2, row);
        c2.Margin = new Padding(0, 3, 0, 6);
        grid.Controls.Add(c2, 3, row);
    }

    private void Populate()
    {
        _company.Text = _working.Company;
        _project.Text = _working.ProjectName;
        _projectRef.Text = _working.ProjectRef;
        _revision.Text = _working.Revision;
        _client.Text = _working.Client;
        _designedBy.Text = _working.DesignedBy;
        _designedOrg.Text = _working.DesignedByOrg;
        _checkedBy.Text = _working.CheckedBy;
        _approvedBy.Text = _working.ApprovedBy;
        _logoWidthCm.Value = (decimal)Math.Clamp(_working.LogoWidthCm, 1.0, 10.0);
        _showLogoInHeader.Checked = _working.ShowLogoInHeader;
        _paper.SelectedIndex = string.Equals(_working.PaperSize, "A3", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        _orientation.SelectedIndex = _working.Landscape ? 1 : 0;
        _roundResults.Checked = _working.RoundResults;
        _decimals.Value = Math.Clamp(_working.DecimalPlaces, 0, 6);
        _trimZeros.Checked = _working.TrimTrailingZeros;
        _decimals.Enabled = _trimZeros.Enabled = _roundResults.Checked;
        _roundResults.CheckedChanged += (_, _) => _decimals.Enabled = _trimZeros.Enabled = _roundResults.Checked;
        RefreshLogoPreview();
    }

    private void RefreshLogoPreview()
    {
        _logoPreview.Image?.Dispose();
        _logoPreview.Image = null;
        byte[]? bytes = _working.TryGetLogoBytes();
        if (bytes != null)
        {
            using var ms = new MemoryStream(bytes);
            using var img = Image.FromStream(ms);
            _logoPreview.Image = new Bitmap(img);
            _logoStatus.Text = $"{_working.LogoFilename} ({img.Width}×{img.Height} px)";
        }
        else
        {
            _logoStatus.Text = "No logo set (optional PNG/JPG).";
        }
    }

    private void BrowseLogo()
    {
        using var open = new OpenFileDialog
        {
            Title = "Select company logo image",
            Filter = "Images (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp"
        };
        if (open.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            _working.SetLogoFromFile(open.FileName);
            RefreshLogoPreview();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void SaveAndClose()
    {
        try
        {
            _working.Company = _company.Text.Trim();
            _working.ProjectName = _project.Text.Trim();
            _working.ProjectRef = _projectRef.Text.Trim();
            _working.Revision = _revision.Text.Trim();
            _working.Client = _client.Text.Trim();
            _working.DesignedBy = _designedBy.Text.Trim();
            _working.DesignedByOrg = _designedOrg.Text.Trim();
            _working.CheckedBy = _checkedBy.Text.Trim();
            _working.ApprovedBy = _approvedBy.Text.Trim();
            _working.LogoWidthCm = (double)_logoWidthCm.Value;
            _working.ShowLogoInHeader = _showLogoInHeader.Checked;
            _working.PaperSize = _paper.SelectedItem?.ToString() ?? "A4";
            _working.Landscape = _orientation.SelectedIndex == 1;
            _working.RoundResults = _roundResults.Checked;
            _working.DecimalPlaces = (int)_decimals.Value;
            _working.TrimTrailingZeros = _trimZeros.Checked;
            _working.Save(_customPath);
            Result = _working.Clone();
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not save title block settings:\r\n{ex.Message}", Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _logoPreview.Image?.Dispose();
        base.Dispose(disposing);
    }
}
