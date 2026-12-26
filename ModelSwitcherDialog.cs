using System.Drawing;
using System.Windows.Forms;

namespace CSiNET8PluginExample1;

/// <summary>
/// Modal ETABS instance picker allowing in-place model switching (or switching to Offline Mode)
/// directly from FluentHubWindow without closing or restarting the plugin.
/// </summary>
internal sealed class ModelSwitcherDialog : Form
{
    private readonly int _currentPid;
    private readonly bool _hostedInEtabs;
    private readonly ListBox _list = new()
    {
        Dock = DockStyle.Fill,
        IntegralHeight = false,
        HorizontalScrollbar = true,
        Font = new Font("Segoe UI", 9.5f)
    };
    private readonly Label _status = new()
    {
        Dock = DockStyle.Bottom,
        Height = 28,
        TextAlign = ContentAlignment.MiddleLeft,
        ForeColor = UiTheme.Muted
    };
    private readonly Button _btnRefresh = new() { Text = "Refresh", AutoSize = true, MinimumSize = new Size(88, 32) };
    private readonly Button _btnOffline = new() { Text = "Switch to Offline Mode", AutoSize = true, MinimumSize = new Size(165, 32) };
    private readonly Button _btnConnect = new() { Text = "Connect", AutoSize = true, MinimumSize = new Size(100, 32), Enabled = false };
    private readonly Button _btnCancel = new() { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true, MinimumSize = new Size(86, 32) };

    internal bool SwitchToOffline { get; private set; }
    internal EtabsInstanceDiscovery.RunningEtabsTarget? SelectedTarget { get; private set; }

    public ModelSwitcherDialog(int currentPid, bool hostedInEtabs, bool skipInitialScan = false)
    {
        _currentPid = currentPid;
        _hostedInEtabs = hostedInEtabs;

        Text = "Connect / Switch ETABS Model";
        Size = new Size(680, 400);
        MinimumSize = new Size(560, 340);
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;

        var header = new Label
        {
            Dock = DockStyle.Top,
            Height = 48,
            Padding = new Padding(14, 10, 14, 4),
            ForeColor = UiTheme.Ink,
            Text = "Select any running ETABS instance (listed by PID, version, model filename and folder) to switch the active workspace in place. Existing report captures retain their original source model provenance."
        };

        var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(14, 4, 14, 6) };
        body.Controls.Add(_list);
        body.Controls.Add(_status);

        var bottom = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            Padding = new Padding(12, 8, 12, 10),
            BackColor = Color.White
        };

        _btnRefresh.Click += (_, _) => ScanInstances();
        _btnOffline.Click += (_, _) =>
        {
            SwitchToOffline = true;
            SelectedTarget = null;
            DialogResult = DialogResult.OK;
            Close();
        };
        _btnConnect.Click += (_, _) => AcceptSelection();
        _list.SelectedIndexChanged += (_, _) => UpdateConnectState();
        _list.DoubleClick += (_, _) => { if (_btnConnect.Enabled) AcceptSelection(); };

        bottom.Controls.AddRange([_btnCancel, _btnConnect, _btnOffline, _btnRefresh]);
        AcceptButton = _btnConnect;
        CancelButton = _btnCancel;

        Controls.AddRange([body, header, bottom]);
        UiTheme.Apply(this);
        UiTheme.StylePrimaryButton(_btnConnect);

        if (!skipInitialScan)
            Shown += (_, _) => ScanInstances();
    }

    internal void LoadTargetsForTest(IEnumerable<EtabsInstanceDiscovery.RunningEtabsTarget> targets)
    {
        PopulateList(targets.ToList());
    }

    private void ScanInstances()
    {
        Cursor = Cursors.WaitCursor;
        _status.Text = "Scanning running ETABS instances…";
        try
        {
            var found = EtabsInstanceDiscovery.DiscoverRunning(probeComModelNames: true);
            PopulateList(found);
        }
        catch (Exception ex)
        {
            _status.Text = "Scan failed: " + ex.Message;
        }
        finally
        {
            Cursor = Cursors.Default;
        }
    }

    private void PopulateList(List<EtabsInstanceDiscovery.RunningEtabsTarget> found)
    {
        _list.Items.Clear();
        if (found.Count == 0)
        {
            _list.Items.Add("No running ETABS process detected. Open a model in ETABS and click Refresh, or use Offline Mode.");
            _status.Text = "0 running ETABS instances found.";
            UpdateConnectState();
            return;
        }

        int selectIdx = 0;
        for (int i = 0; i < found.Count; i++)
        {
            _list.Items.Add(found[i]);
            if (_currentPid > 0 && found[i].Pid == _currentPid) selectIdx = i;
        }
        _list.SelectedIndex = selectIdx;
        int avail = found.Count(f => f.IsAvailable);
        _status.Text = $"{found.Count} ETABS process(es) detected ({avail} attachable)" +
                       (_hostedInEtabs ? "  ·  Running inside ETABS Tools menu" : "");
        UpdateConnectState();
    }

    private void UpdateConnectState()
    {
        if (_list.SelectedItem is EtabsInstanceDiscovery.RunningEtabsTarget target)
        {
            string? clash = EtabsInstanceDiscovery.CheckVersionClash(target);
            _btnConnect.Enabled = target.IsAvailable && clash == null;
            if (clash != null) _status.Text = clash;
            else if (!target.IsAvailable) _status.Text = target.Error ?? "Instance unavailable.";
            else _status.Text = target.Pid == _currentPid
                ? $"PID {target.Pid} is the currently connected model — click Connect to refresh handle."
                : $"Ready to switch to PID {target.Pid} ({target.DisplayModel}).";
        }
        else
        {
            _btnConnect.Enabled = false;
        }
    }

    private void AcceptSelection()
    {
        if (_list.SelectedItem is not EtabsInstanceDiscovery.RunningEtabsTarget target) return;
        string? clash = EtabsInstanceDiscovery.CheckVersionClash(target);
        if (clash != null)
        {
            MessageBox.Show(this, clash, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (!target.IsAvailable)
        {
            MessageBox.Show(this, target.Error ?? "Selected ETABS instance cannot be attached.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        SwitchToOffline = false;
        SelectedTarget = target;
        DialogResult = DialogResult.OK;
        Close();
    }
}
