using System.Diagnostics;
using System.Runtime.CompilerServices;
using CSiNET8PluginExample1;
using ETABSv1;

namespace EtabsHelperApp;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // Register ETABSv1.dll runtime resolver BEFORE JIT-compiling any method referencing ETABSv1.
        EtabsApiResolver.Install();

        if (args.Any(a => a.Equals("--verify-resolver", StringComparison.OrdinalIgnoreCase)))
        {
            string? dll = EtabsApiResolver.CurrentApiDllPath;
            if (string.IsNullOrWhiteSpace(dll))
            {
                Console.Error.WriteLine("ETABSv1.dll not found on this machine.");
                return 2;
            }
            string version = EtabsConnector.VerifyApiLoads();
            if (EtabsApiResolver.RestartRequired)
            {
                Console.Error.WriteLine($"Expected {dll} but loaded {EtabsApiResolver.CurrentApiDllPath}.");
                return 3;
            }
            Console.WriteLine($"ETABSv1.dll resolved cleanly: {dll}");
            Console.WriteLine($"Assembly verified: {version}");
            return 0;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new InstancePicker());
        return 0;
    }
}

internal sealed record RunningEtabsInstance(int Pid, string Version, DateTime Started, string Model)
{
    public override string ToString() =>
        $"PID {Pid}  |  ETABS {Version}  |  {(string.IsNullOrWhiteSpace(Model) ? "(Untitled / New Model)" : Model)}";
}

internal sealed class InstancePicker : Form
{
    private readonly TextBox _apiPathBox = new() { ReadOnly = true, Width = 540, Anchor = AnchorStyles.Left | AnchorStyles.Right };
    private readonly Label _apiStatus = new() { AutoSize = true, Margin = new Padding(6, 6, 4, 2) };
    private readonly ListBox _instances = new()
    {
        Dock = DockStyle.Fill, HorizontalScrollbar = true, IntegralHeight = false,
        Font = new Font("Segoe UI", 9.5f),
        AccessibleName = "Running ETABS instances"
    };
    private readonly Button _connect = new()
    {
        Text = "Connect to Running Model", AutoSize = true, Enabled = false,
        BackColor = Color.FromArgb(15, 76, 129), ForeColor = Color.White, FlatStyle = FlatStyle.Flat,
        Padding = new Padding(10, 4, 10, 4)
    };

    internal InstancePicker()
    {
        Text = "EtabsHelper — Connect to Running ETABS Model";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(720, 420);
        ClientSize = new Size(900, 480);
        BackColor = UiTheme.Surface;
        ForeColor = UiTheme.Ink;
        Font = new Font("Segoe UI", 9.0f);

        // Modern dark-navy header banner
        var headerBanner = UiTheme.CreateHeaderBanner(
            "EtabsHelper  v2.1",
            "Open-Source Structural Automation (Author: Anonymous)  •  Select a running ETABS model or open an offline studio",
            out var launcherBadge);
        launcherBadge.Text = "ETABS 22 / 23 / 24";

        var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(14), BackColor = UiTheme.Surface };

        // ETABSv1.dll location card
        var apiPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(10, 8, 10, 8), Margin = new Padding(0, 0, 0, 10),
            BackColor = Color.White, WrapContents = true
        };
        var browseApi = new Button { Text = "Browse ETABSv1.dll…", AutoSize = true };
        UiTheme.StyleSecondaryButton(browseApi);
        browseApi.Click += (_, _) => BrowseApiDll();
        apiPanel.Controls.Add(new Label { Text = "ETABSv1.dll:", AutoSize = true, Font = new Font("Segoe UI", 9f, FontStyle.Bold), Margin = new Padding(0, 6, 4, 2) });
        apiPanel.Controls.Add(_apiPathBox);
        apiPanel.Controls.Add(browseApi);
        apiPanel.Controls.Add(_apiStatus);

        // Bottom actions
        var refresh = new Button { Text = "Refresh Running Models", AutoSize = true, Padding = new Padding(8, 4, 8, 4) };
        var windOffline = new Button { Text = "IS 875 Wind", AutoSize = true, Padding = new Padding(8, 4, 8, 4) };
        var tallOffline = new Button { Text = "Tall Building", AutoSize = true, Padding = new Padding(8, 4, 8, 4) };
        var confOffline = new Button { Text = "Confinement / Wall", AutoSize = true, Padding = new Padding(8, 4, 8, 4) };
        var shortOffline = new Button { Text = "Shortening", AutoSize = true, Padding = new Padding(8, 4, 8, 4) };
        var scheduleOffline = new Button { Text = "Column schedule", AutoSize = true, Padding = new Padding(8, 4, 8, 4) };
        foreach (var b in new[] { refresh, windOffline, tallOffline, confOffline, shortOffline, scheduleOffline }) UiTheme.StyleSecondaryButton(b);

        windOffline.Click += (_, _) => RunWithApi(() => EtabsConnector.OpenWindStudioOffline(this));
        tallOffline.Click += (_, _) => RunWithApi(() => EtabsConnector.OpenTallBuildingOffline(this));
        confOffline.Click += (_, _) => RunWithApi(() => EtabsConnector.OpenConfinementOffline(this));
        shortOffline.Click += (_, _) => RunWithApi(() => EtabsConnector.OpenShorteningOffline(this));
        scheduleOffline.Click += (_, _) => RunWithApi(() => EtabsConnector.OpenScheduleOffline(this));

        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(0, 10, 0, 0), BackColor = UiTheme.Surface
        };
        actions.Controls.AddRange([_connect, refresh, windOffline, tallOffline, confOffline, shortOffline, scheduleOffline]);

        body.Controls.Add(_instances);
        body.Controls.Add(actions);
        body.Controls.Add(apiPanel);
        _instances.BringToFront();
        Controls.Add(body);
        Controls.Add(headerBanner);
        body.BringToFront();

        _instances.SelectedIndexChanged += (_, _) => _connect.Enabled = _instances.SelectedItem is RunningEtabsInstance;
        _instances.DoubleClick += (_, _) => { if (_connect.Enabled) Connect(); };
        _connect.Click += (_, _) => Connect();
        refresh.Click += (_, _) => RefreshInstances();
        Shown += (_, _) => RefreshInstances();
        AcceptButton = _connect;
    }

    private void UpdateApiStatus()
    {
        string? path = EtabsApiResolver.CurrentApiDllPath;
        if (EtabsApiResolver.RestartRequired)
        {
            _apiPathBox.Text = path;
            _apiStatus.Text = "Showing the loaded API. Restart EtabsHelper to use the saved selection.";
            _apiStatus.ForeColor = Color.FromArgb(155, 28, 28);
        }
        else if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
        {
            _apiPathBox.Text = path;
            _apiStatus.Text = "Ready";
            _apiStatus.ForeColor = Color.FromArgb(20, 108, 67);
        }
        else
        {
            _apiPathBox.Text = "(Not detected — click Browse ETABSv1.dll…)";
            _apiStatus.Text = "Locate ETABSv1.dll";
            _apiStatus.ForeColor = Color.FromArgb(155, 28, 28);
        }
    }

    private void BrowseApiDll()
    {
        using var open = new OpenFileDialog
        {
            Title = "Locate ETABSv1.dll in your CSI ETABS installation folder",
            Filter = "CSI ETABS API (ETABSv1.dll)|ETABSv1.dll",
            InitialDirectory = Directory.Exists(@"C:\Program Files\Computers and Structures")
                ? @"C:\Program Files\Computers and Structures"
                : Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)
        };
        if (open.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            EtabsApiResolver.SetCustomApiDllPath(open.FileName);
            RefreshInstances();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private bool EnsureApiAvailable()
    {
        UpdateApiStatus();
        if (EtabsApiResolver.RestartRequired)
        {
            MessageBox.Show(this, _apiStatus.Text, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return false;
        }
        if (!string.IsNullOrWhiteSpace(EtabsApiResolver.CurrentApiDllPath)) return true;
        var res = MessageBox.Show(this,
            "ETABSv1.dll was not found in the standard CSI ETABS folders.\r\n\r\n" +
            "Would you like to browse to your local ETABSv1.dll now?",
            Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (res == DialogResult.Yes) BrowseApiDll();
        return !EtabsApiResolver.RestartRequired && !string.IsNullOrWhiteSpace(EtabsApiResolver.CurrentApiDllPath);
    }

    private void RunWithApi(Action action)
    {
        if (!EnsureApiAvailable()) return;
        try { action(); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private void RefreshInstances()
    {
        _connect.Enabled = false;
        _instances.Items.Clear();
        UpdateApiStatus();
        if (EtabsApiResolver.RestartRequired)
        {
            _instances.Items.Add(_apiStatus.Text);
            return;
        }

        if (string.IsNullOrWhiteSpace(EtabsApiResolver.CurrentApiDllPath))
        {
            _instances.Items.Add("Locate ETABSv1.dll above, open a model in ETABS, then click Refresh.");
            return;
        }

        var models = EtabsConnector.ListRunningInstances();
        UpdateApiStatus();
        if (EtabsApiResolver.RestartRequired)
        {
            _instances.Items.Add(_apiStatus.Text);
            return;
        }
        foreach (var item in models) _instances.Items.Add(item);

        if (_instances.Items.Count == 0)
            _instances.Items.Add("No running ETABS instance found. Open a model in ETABS, then click 'Refresh Running Models'.");
        else if (_instances.Items.Count == 1 && _instances.Items[0] is RunningEtabsInstance)
            _instances.SelectedIndex = 0;
    }

    private void Connect()
    {
        if (_instances.SelectedItem is not RunningEtabsInstance selected) return;
        RunWithApi(() => EtabsConnector.ConnectAndRun(this, selected));
        RefreshInstances();
    }
}

/// <summary>
/// Isolated COM connector class so ETABSv1 assembly resolution is deferred until after EtabsApiResolver.Install().
/// </summary>
internal static class EtabsConnector
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static string VerifyApiLoads()
    {
        cHelper helper = new Helper();
        return helper.GetType().Assembly.FullName ?? "ETABSv1";
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static List<object> ListRunningInstances()
    {
        var results = new List<object>();
        foreach (var process in Process.GetProcessesByName("ETABS").OrderBy(p => p.Id))
        {
            using (process)
            {
                try
                {
                    var started = process.StartTime;
                    string ver = process.MainModule?.FileVersionInfo.ProductVersion ?? "?";
                    string path = Attach(process).SapModel.GetModelFilename(true);
                    results.Add(new RunningEtabsInstance(process.Id, ver, started, path));
                }
                catch (Exception ex)
                {
                    results.Add($"PID {process.Id}  |  Unavailable — {ex.Message}");
                }
            }
        }
        return results;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void ConnectAndRun(IWin32Window owner, RunningEtabsInstance selected)
    {
        using var process = Process.GetProcessById(selected.Pid);
        if (process.StartTime != selected.Started)
            throw new InvalidOperationException("The selected ETABS session has ended.");
        var application = Attach(process);
        var model = application.SapModel;
        if (process.HasExited || !string.Equals(selected.Model, model.GetModelFilename(true), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The open model changed. Refresh and select the model again.");

        using var plugin = new Form1();
        cPluginCallback callback = null!; // Standalone sessions have no ETABS host plugin callback.
        plugin.SetSapModel(ref model, ref callback);
        plugin.Text = $"EtabsHelper — {Path.GetFileName(selected.Model)} (PID {selected.Pid})";
        plugin.ShowDialog(owner);
        GC.KeepAlive(application);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void OpenWindStudioOffline(IWin32Window owner)
    {
        using var form = new WindStudioForm(null);
        form.ShowDialog(owner);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void OpenTallBuildingOffline(IWin32Window owner)
    {
        using var form = new TallBuildingStudioForm(null);
        form.ShowDialog(owner);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void OpenConfinementOffline(IWin32Window owner)
    {
        using var form = new ConfinementWallStudioForm(null);
        form.ShowDialog(owner);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void OpenShorteningOffline(IWin32Window owner)
    {
        using var form = new AxialShorteningStudioForm();
        form.ShowDialog(owner);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void OpenScheduleOffline(IWin32Window owner)
    {
        using var form = new ColumnScheduleForm(null);
        form.ShowDialog(owner);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static cOAPI Attach(Process process)
    {
        cHelper helper = new Helper();
        return helper.GetObjectProcess("CSI.ETABS.API.ETABSObject", process.Id)
            ?? throw new InvalidOperationException("Cannot attach to ETABS. Run both ETABS and EtabsHelper with the same elevation/rights.");
    }
}
