using ETABSv1;
using CSiNET8PluginExample1;
using System;
using System.Windows;

// Match EtabsHelper.Plugin.dll and its assembly simple name for CSI plugin discovery.
namespace EtabsHelper.Plugin
{
    public class cPlugin : cPluginContract
    {
        private static string _version = "2.2";

        public int Info(ref string Text)
        {
            Text =
                "EtabsHelper — ETABS Structural Automation Development Preview  v" + _version + " (Windows WPF)" + Environment.NewLine +
                "Source-only development preview — no production qualification" + Environment.NewLine +
                Environment.NewLine +
                "Tall Building Design Suite (IS 16700:2023 | ACI 318-19 / ASCE 7-22 | Eurocode 2/8)" + Environment.NewLine +
                "  - Scoped live geometry/result extraction and separate manual scenario screening; unverified checks are NOT_CHECKED" + Environment.NewLine +
                "  - Multi-code concrete stiffness modifiers (ULS, SLS, Upper/Lower Bound) with double-cracking guard" + Environment.NewLine +
                Environment.NewLine +
                "Building Configuration" + Environment.NewLine +
                "  - Seismic zone, soil type, importance factor I, R factor" + Environment.NewLine +
                "  - Occupancy-based live load, SDL, cladding, parapet" + Environment.NewLine +
                Environment.NewLine +
                "Load Definition" + Environment.NewLine +
                "  - Create load patterns, cases, gravity assignments, and combinations" + Environment.NewLine +
                "  - IS 875 Part 5 ULS and IS 456 service combinations" + Environment.NewLine +
                Environment.NewLine +
                "Wind Automation" + Environment.NewLine +
                "  - IS 875 Part 3 wind story forces from wind-settings.json" + Environment.NewLine +
                "  - Load patterns, cases, point loads, optional rules, and combinations" + Environment.NewLine +
                Environment.NewLine +
                "Slab Designer" + Environment.NewLine +
                "  - Extracts ETABS slab panels, screens trial panels under limited IS 456:2000 assumptions; independent verification is required.";
            Text += Environment.NewLine + Environment.NewLine +
                "Member Selection & Releases" + Environment.NewLine +
                "  - Filter frame members by story and design type" + Environment.NewLine +
                "  - Review per-end secondary and other release candidates; production assignment remains held." + Environment.NewLine + Environment.NewLine +
                "Model Tables and Reports" + Environment.NewLine +
                "  - Preview ETABS tables and include selected tables in HTML, DOCX or PDF reports." + Environment.NewLine +
                "  - Export direct loads and separately attributed shell load-set evidence; native completeness requires review." + Environment.NewLine +
                "  - Review worksheets, beam plans, design summaries and rectangular column schedules.";
            return 0;
        }

        public void Main(ref cSapModel sapModel, ref cPluginCallback pluginCallback)
        {
            var hostCallback = pluginCallback;
            var completion = new PluginCompletion(hostCallback is null ? null : code => hostCallback.Finish(code));
            try
            {
                if (System.Threading.Thread.CurrentThread.GetApartmentState() != System.Threading.ApartmentState.STA)
                    throw new InvalidOperationException("ETABS must open this WPF plugin on its STA UI thread.");
                var window = new FluentHubWindow();
                window.SetHostCompletion(completion);
                cPluginCallback noAdditionalCallback = null!;
                window.SetSapModel(ref sapModel, ref noAdditionalCallback);
                window.Show();
            }
            catch (Exception ex)
            {
                completion.Complete(1);
                try { System.Windows.MessageBox.Show("Plugin startup error:\n" + ex.Message, "ETABS plugin", MessageBoxButton.OK, MessageBoxImage.Error); }
                catch { }
            }
        }
    }
}