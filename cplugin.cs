using ETABSv1;
using System;
using System.Windows;

namespace CSiNET8PluginExample1
{
    public class cPlugin : cPluginContract
    {
        private static string _version = "2.2";
        private int errorCode = 0;

        public int Info(ref string Text)
        {
            Text =
                "EtabsHelper — Open-Source ETABS Structural Automation Plugin  v" + _version + " (WPF-UI 4.3.0 Fluent Design)" + Environment.NewLine +
                "Author: Anonymous (Open Source — MIT License)" + Environment.NewLine +
                Environment.NewLine +
                "Tall Building Design Suite (IS 16700:2023 | ACI 318-19 / ASCE 7-22 | Eurocode 2/8)" + Environment.NewLine +
                "  - Strictly isolated multi-jurisdiction checks, drift, torsion, P-Delta, SCWB & RC members" + Environment.NewLine +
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
                "  - Extracts ETABS slab panels, designs per IS 456:2000, and can push optimized thicknesses.";
            Text += Environment.NewLine + Environment.NewLine +
                "Member Selection & Releases" + Environment.NewLine +
                "  - Filter frame members by story and design type" + Environment.NewLine +
                "  - Assign, replace, and clear local-axis end releases with readback verification." + Environment.NewLine + Environment.NewLine +
                "Model Tables and Reports" + Environment.NewLine +
                "  - Preview ETABS tables and include selected tables in HTML, DOCX or PDF reports." + Environment.NewLine +
                "  - Export direct uniform loads in DXF or printable sheets." + Environment.NewLine +
                "  - Review worksheets, beam plans, design summaries and rectangular column schedules.";
            return 0;
        }

        public void Main(ref cSapModel sapModel, ref cPluginCallback pluginCallback)
        {
            try
            {
                var hub = new FluentHubWindow();
                hub.SetSapModel(ref sapModel, ref pluginCallback);
                hub.Show();
            }
            catch (Exception ex)
            {
                errorCode = 1;
                System.Windows.MessageBox.Show("Plugin startup error:\n" + ex.Message, "EtabsHelper", MessageBoxButton.OK, MessageBoxImage.Error);
                try { pluginCallback.Finish(errorCode); } catch { }
            }
        }
    }
}
