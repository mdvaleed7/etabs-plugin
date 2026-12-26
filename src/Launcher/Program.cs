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
        foreach (var target in EtabsInstanceDiscovery.DiscoverRunning(probeComModelNames: true))
        {
            if (target.IsAvailable)
                results.Add(new RunningEtabsInstance(target.Pid, target.VersionText, target.Started ?? DateTime.MinValue, target.ModelPath));
            else
                results.Add(target.ToString());
        }
        return results;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void ConnectAndRun(Window owner, RunningEtabsInstance selected)
    {
        DateTime? expectedStart = selected.Started == DateTime.MinValue ? null : selected.Started;
        var conn = EtabsInstanceDiscovery.AttachToPid(selected.Pid, expectedStart);
        var model = conn.Model;
        if (!string.Equals(selected.Model, conn.ModelPath, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The open model changed. Refresh and select the model again.");

        var hub = new FluentHubWindow { Owner = owner };
        cPluginCallback callback = null!; // Standalone sessions have no ETABS host plugin callback.
        string label = $"{(string.IsNullOrWhiteSpace(conn.ModelPath) ? "(Untitled)" : Path.GetFileName(conn.ModelPath))} (PID {conn.Pid})";
        hub.SetSapModel(ref model, ref callback, label, conn.Pid, conn.App);
        hub.ShowDialog();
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
}
