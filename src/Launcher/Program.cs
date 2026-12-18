using System.Diagnostics;
using CSiNET8PluginExample1;
using ETABSv1;

namespace EtabsLauncher;

internal sealed class InstancePicker : Form
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new InstancePicker());
    }

    private sealed record Instance(int Pid, DateTime Started, string Model)
    {
        public override string ToString() =>
            $"PID {Pid}    {(string.IsNullOrWhiteSpace(Model) ? "(Untitled)" : Model)}";
    }

    private readonly ListBox _instances = new()
    {
        Dock = DockStyle.Fill, HorizontalScrollbar = true, IntegralHeight = false,
        AccessibleName = "Running ETABS 24 instances"
    };
    private readonly Button _connect = new() { Text = "Connect", AutoSize = true, Enabled = false };

    private InstancePicker()
    {
        Text = "Connect to ETABS 24";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(500, 280);
        ClientSize = new Size(760, 330);
        Padding = new Padding(16);
        var refresh = new Button { Text = "Refresh", AutoSize = true };
        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(0, 10, 0, 0)
        };
        var offline = new Button { Text = "Column schedule (offline)", AutoSize = true };
        offline.Click += (_, _) =>
        {
            using var form = new ColumnScheduleForm(null);
            form.ShowDialog(this);
        };
        actions.Controls.AddRange([_connect, refresh, offline]);
        Controls.Add(_instances);
        Controls.Add(actions);
        Controls.Add(new Label
        {
            Text = "Choose an open model. Changes made in the plugin affect that live ETABS session.",
            Dock = DockStyle.Top, Height = 48
        });
        _instances.SelectedIndexChanged += (_, _) => _connect.Enabled = _instances.SelectedItem is Instance;
        _connect.Click += (_, _) => Connect();
        refresh.Click += (_, _) => RefreshInstances();
        Shown += (_, _) => RefreshInstances();
        AcceptButton = _connect;
    }

    private static cOAPI Attach(Process process)
    {
        if (process.MainModule?.FileVersionInfo.ProductMajorPart != 24)
            throw new InvalidOperationException("Only ETABS 24 is supported.");
        cHelper helper = new Helper();
        return helper.GetObjectProcess("CSI.ETABS.API.ETABSObject", process.Id)
            ?? throw new InvalidOperationException("Cannot attach. Run both programs with the same access rights.");
    }

    private void RefreshInstances()
    {
        _connect.Enabled = false;
        _instances.Items.Clear();
        foreach (var process in Process.GetProcessesByName("ETABS").OrderBy(p => p.Id))
        {
            using (process)
            {
                try
                {
                    var started = process.StartTime;
                    string path = Attach(process).SapModel.GetModelFilename(true);
                    _instances.Items.Add(new Instance(process.Id, started, path));
                }
                catch (Exception ex)
                {
                    _instances.Items.Add($"PID {process.Id}    Unavailable — {ex.Message}");
                }
            }
        }
        if (_instances.Items.Count == 0)
            _instances.Items.Add("Open a model in ETABS 24, then choose Refresh.");
    }

    private void Connect()
    {
        if (_instances.SelectedItem is not Instance selected) return;
        try
        {
            using var process = Process.GetProcessById(selected.Pid);
            if (process.StartTime != selected.Started)
                throw new InvalidOperationException("The selected ETABS session has ended.");
            var application = Attach(process);
            var model = application.SapModel;
            if (process.HasExited || !string.Equals(selected.Model, model.GetModelFilename(true),
                    StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The model changed. Select the current model again.");

            using var plugin = new Form1();
            cPluginCallback callback = null!; // Standalone sessions have no ETABS plugin callback.
            plugin.SetSapModel(ref model, ref callback);
            plugin.Text = $"{selected} — {plugin.Text}";
            plugin.ShowDialog(this);
            GC.KeepAlive(application);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        RefreshInstances();
    }
}
