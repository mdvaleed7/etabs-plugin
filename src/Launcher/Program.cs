using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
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

        // Enable modern WinForms visual styles for hosted engineering studio dialogs alongside WPF-UI 4.3.0.
        System.Windows.Forms.Application.EnableVisualStyles();
        System.Windows.Forms.Application.SetCompatibleTextRenderingDefault(false);

        var app = new System.Windows.Application
        {
            ShutdownMode = ShutdownMode.OnMainWindowClose
        };
        app.Run(new FluentLauncherWindow());
        return 0;
    }
}

internal sealed record RunningEtabsInstance(int Pid, string Version, DateTime Started, string Model)
{
    public override string ToString() =>
        $"PID {Pid}  |  ETABS {Version}  |  {(string.IsNullOrWhiteSpace(Model) ? "(Untitled / New Model)" : Model)}";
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
    internal static void ConnectAndRun(Window owner, RunningEtabsInstance selected)
    {
        using var process = Process.GetProcessById(selected.Pid);
        if (process.StartTime != selected.Started)
            throw new InvalidOperationException("The selected ETABS session has ended.");
        var application = Attach(process);
        var model = application.SapModel;
        if (process.HasExited || !string.Equals(selected.Model, model.GetModelFilename(true), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The open model changed. Refresh and select the model again.");

        var hub = new FluentHubWindow { Owner = owner };
        cPluginCallback callback = null!; // Standalone sessions have no ETABS host plugin callback.
        string label = $"{Path.GetFileName(selected.Model)} (PID {selected.Pid})";
        hub.SetSapModel(ref model, ref callback, label);
        hub.ShowDialog();
        GC.KeepAlive(application);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void OpenWindStudioOffline()
    {
        using var form = new WindStudioForm(null);
        form.ShowDialog();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void OpenTallBuildingOffline()
    {
        using var form = new TallBuildingStudioForm(null);
        form.ShowDialog();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void OpenConfinementOffline()
    {
        using var form = new ConfinementWallStudioForm(null);
        form.ShowDialog();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void OpenShorteningOffline()
    {
        using var form = new AxialShorteningStudioForm();
        form.ShowDialog();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void OpenScheduleOffline()
    {
        using var form = new ColumnScheduleForm(null);
        form.ShowDialog();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static cOAPI Attach(Process process)
    {
        cHelper helper = new Helper();
        return helper.GetObjectProcess("CSI.ETABS.API.ETABSObject", process.Id)
            ?? throw new InvalidOperationException("Cannot attach to ETABS. Run both ETABS and EtabsHelper with the same elevation/rights.");
    }
}
