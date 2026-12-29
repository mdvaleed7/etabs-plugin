using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using ETABSv1;

namespace CSiNET8PluginExample1;

/// <summary>
/// Reusable per-tool ETABS model switcher bar (StructDesk parity for Wind, Stiffness, Loading Diagram, Confinement).
/// Allows an individual studio to connect to or switch between running ETABS models (e.g., SLS vs ULS)
/// independently of FluentHubWindow without closing the tool, while safely managing per-tool COM ownership.
/// </summary>
internal sealed class ToolModelPickerBar : Panel
{
    private cSapModel? _model;
    private cOAPI? _ownedApp;
    private int _pid;
    private string _modelDisplay = "Offline Mode";

    private readonly Label _dot = new()
    {
        AutoSize = true,
        Text = "●",
        Font = new Font("Segoe UI", 10f, FontStyle.Bold),
        Margin = new Padding(2, 3, 4, 0)
    };
    private readonly Label _lblModel = new()
    {
        AutoSize = true,
        Font = new Font("Segoe UI", 8.8f, FontStyle.Bold),
        Margin = new Padding(0, 5, 10, 0)
    };
    private readonly Button _btnSwitch = new()
    {
        Text = "Switch ETABS model…",
        AutoSize = true,
        MinimumSize = new Size(140, 26),
        Margin = new Padding(0, 1, 8, 1)
    };
    private readonly Label _lblHint = new()
    {
        AutoSize = true,
        ForeColor = UiTheme.Muted,
        Font = new Font("Segoe UI", 8.2f),
        Margin = new Padding(0, 6, 0, 0)
    };

    private readonly string originalWorkspace = SessionReportStore.ActiveKey;

    internal cSapModel? CurrentModel => _model;
    internal int CurrentPid => _pid;
    internal string CurrentModelName => _modelDisplay;

    internal event Action<cSapModel?, int, string>? ModelChanged;

    internal ToolModelPickerBar(cSapModel? initialModel, string hintText = "Independent of Hub — pick any open ETABS instance (e.g. ULS or SLS model).")
    {
        Dock = DockStyle.Top;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(6, 3, 6, 3);
        BackColor = Color.FromArgb(238, 243, 250);

        var flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            WrapContents = true,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        _lblHint.Text = hintText;
        _btnSwitch.Click += (_, _) => OpenSwitcher();
        UiTheme.StyleSecondaryButton(_btnSwitch);

        flow.Controls.AddRange([_dot, _lblModel, _btnSwitch, _lblHint]);
        Controls.Add(flow);

        SetModel(initialModel, pid: 0, ownedApp: null, raiseEvent: false);
    }

    internal void SetModel(cSapModel? model, int pid, cOAPI? ownedApp, bool raiseEvent)
    {
        if (!ReferenceEquals(_ownedApp, ownedApp))
            ReleaseOwnedApp();

        _model = model;
        _ownedApp = ownedApp;
        _pid = pid;
        string path = "";

        if (_model == null)
        {
            _modelDisplay = "Offline Mode";
            _dot.ForeColor = Color.FromArgb(148, 163, 184);
            _lblModel.Text = "ETABS Model: Offline Mode";
            _lblModel.ForeColor = UiTheme.Muted;
        }
        else
        {
            try { path = _model.GetModelFilename(true) ?? ""; } catch { }
            _modelDisplay = string.IsNullOrWhiteSpace(path) ? "(Unsaved / Connected Model)" : Path.GetFileName(path);
            _dot.ForeColor = Color.FromArgb(22, 163, 74);
            string pidText = _pid > 0 ? $" (PID {_pid})" : "";
            _lblModel.Text = $"ETABS Model: {_modelDisplay}{pidText}";
            _lblModel.ForeColor = UiTheme.NavyDark;
        }

        if (raiseEvent)
        {
            var context = SessionReportStore.ModelKey(_pid, path, _model);
            SessionReportStore.SelectWorkspace(context);
            ModelChanged?.Invoke(_model, _pid, _modelDisplay);
        }
    }

    internal void RefreshBinding() => SetModel(_model, _pid, _ownedApp, raiseEvent: true);

    internal void UseHubPid(int pid)
    {
        if (_model != null && _pid == 0 && pid > 0) SetModel(_model, pid, _ownedApp, raiseEvent: false);
    }

    private void OpenSwitcher()
    {
        using var dlg = new ModelSwitcherDialog(_pid, EtabsInstanceDiscovery.IsHostedInsideEtabsProcess());
        if (dlg.ShowDialog(FindForm()) != DialogResult.OK) return;

        try
        {
            if (dlg.SwitchToOffline)
            {
                SetModel(null, 0, null, raiseEvent: true);
                return;
            }
            if (dlg.SelectedTarget is { } target)
            {
                var conn = EtabsInstanceDiscovery.AttachToSelection(target);
                SetModel(conn.Model, conn.Pid, conn.App, raiseEvent: true);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(FindForm(), $"Could not switch ETABS model:\r\n{ex.Message}",
                "Switch ETABS Model", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void ReleaseOwnedApp()
    {
        if (_ownedApp != null && Marshal.IsComObject(_ownedApp))
        {
            try { Marshal.ReleaseComObject(_ownedApp); } catch { }
        }
        _ownedApp = null;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            ReleaseOwnedApp();
            SessionReportStore.SelectWorkspace(originalWorkspace);
        }
        base.Dispose(disposing);
    }
}
