using System.Windows.Forms;
using CSiNET8PluginExample1;

namespace OptiStruct.AutoVerify.UiHarness;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        string target = args.Length > 0 ? args[0] : "foundation";
        using Form form = target.ToLowerInvariant() switch
        {
            "foundation" => new FoundationHandoffForm(null),
            _ => throw new ArgumentException($"Unsupported UiHarness target '{target}'.")
        };
        Application.Run(form);
    }
}
