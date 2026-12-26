using System.Diagnostics;
using System.Text.Json;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using FlaUI.UIA3;

namespace OptiStruct.AutoVerify.GuiTests;

/// <summary>
/// G6: Real Windows Desktop GUI Verification via FlaUI.UIA3.
/// Verifies that clicking buttons produces the mathematically correct state transition in the real UI,
/// NOT merely that the window opens without crashing.
/// </summary>
[Trait("Gate", "G6")]
public sealed class FoundationHandoffFlaUiTests
{
    private static string ResolveHarnessExe()
    {
        string? envPath = Environment.GetEnvironmentVariable("OPTISTRUCT_UIHARNESS_EXE");
        if (!string.IsNullOrWhiteSpace(envPath) && File.Exists(envPath))
            return envPath;

        string dir = AppContext.BaseDirectory;
        for (int i = 0; i < 8; i++)
        {
            string candidate = Path.Combine(dir, "src", "OptiStruct.AutoVerify.UiHarness", "bin", "Release", "net8.0-windows", "OptiStruct.AutoVerify.UiHarness.exe");
            if (File.Exists(candidate)) return candidate;
            var parent = Directory.GetParent(dir);
            if (parent == null) break;
            dir = parent.FullName;
        }
        throw new FileNotFoundException("Could not locate OptiStruct.AutoVerify.UiHarness.exe. Build UiHarness in Release first.");
    }

    [Fact]
    public void RunScreeningButton_ProducesCorrectPassNotCheckedAndFailOutcomes()
    {
        string exe = ResolveHarnessExe();
        using var app = Application.Launch(new ProcessStartInfo(exe, "foundation") { UseShellExecute = false });
        try
        {
            using var automation = new UIA3Automation();
            var window = app.GetMainWindow(automation, TimeSpan.FromSeconds(10));
            Assert.NotNull(window);

            // Switch to Tab 2: "2. Isolated Footing Screening (IS 456 / ACI 318)"
            var tabControl = window.FindFirstDescendant(cf => cf.ByAutomationId("FoundationTabs"))?.AsTab();
            Assert.NotNull(tabControl);
            var tab2 = tabControl.TabItems.First(t => t.Name.Contains("Isolated Footing Screening", StringComparison.OrdinalIgnoreCase));
            tab2.Select();

            var banner = Retry.WhileNull(
                () => window.FindFirstDescendant(cf => cf.ByAutomationId("LblScreenBanner")),
                TimeSpan.FromSeconds(5)).Result;
            Assert.NotNull(banner);
            string initialBanner = banner.Name;
            Assert.Contains("OVERALL: PASS", initialBanner);
            Assert.Contains("IS456_2000_IS1904", initialBanner);

            // Step 1: Uncheck Gross SBC confirmation -> click REAL BtnRunScreening -> banner MUST transition to NOT CHECKED!
            // If BtnRunScreening is disconnected or a no-op, banner remains "OVERALL: PASS" and this test FAILS!
            var chkGross = window.FindFirstDescendant(cf => cf.ByAutomationId("ChkGrossConfirmed"))?.AsCheckBox();
            Assert.NotNull(chkGross);
            chkGross.IsChecked = false;

            var btnRun = window.FindFirstDescendant(cf => cf.ByAutomationId("BtnRunScreening"))?.AsButton();
            Assert.NotNull(btnRun);
            var swClick1 = Stopwatch.StartNew();
            btnRun.Invoke();

            var notCheckedOk = Retry.WhileFalse(
                () => (window.FindFirstDescendant(cf => cf.ByAutomationId("LblScreenBanner"))?.Name ?? "").Contains("OVERALL: NOT CHECKED", StringComparison.Ordinal),
                TimeSpan.FromSeconds(4));
            swClick1.Stop();
            string afterUncheck = window.FindFirstDescendant(cf => cf.ByAutomationId("LblScreenBanner"))?.Name ?? "";
            Assert.True(notCheckedOk.Result, $"Clicking BtnRunScreening after unchecking Gross SBC must produce OVERALL: NOT CHECKED (actual: '{afterUncheck}').");

            // Step 2: Re-check Gross SBC, switch Code to ACI 318-19 -> click REAL BtnRunScreening ->
            // ACI 318-19 Table 22.5.5.1(c) size effect (lambda_s) governs one-way shear X at Util=1.091 -> OVERALL: FAIL!
            chkGross.IsChecked = true;
            var cmbCode = window.FindFirstDescendant(cf => cf.ByAutomationId("CmbCode"));
            Assert.NotNull(cmbCode);
            cmbCode.Focus();
            Keyboard.Press(VirtualKeyShort.DOWN);
            Wait.UntilInputIsProcessed(TimeSpan.FromMilliseconds(150));
            var swClick2 = Stopwatch.StartNew();
            btnRun.Invoke();

            var aciOk = Retry.WhileFalse(
                () =>
                {
                    string txt = window.FindFirstDescendant(cf => cf.ByAutomationId("LblScreenBanner"))?.Name ?? "";
                    return txt.Contains("ACI318_19", StringComparison.Ordinal)
                        && txt.Contains("One-Way Shear X", StringComparison.Ordinal)
                        && txt.Contains("OVERALL: FAIL", StringComparison.Ordinal);
                },
                TimeSpan.FromSeconds(4));
            swClick2.Stop();
            string afterAci = window.FindFirstDescendant(cf => cf.ByAutomationId("LblScreenBanner"))?.Name ?? "";
            Assert.True(aciOk.Result, $"Clicking BtnRunScreening after selecting ACI 318-19 must produce ACI318_19 + One-Way Shear X FAIL (actual: '{afterAci}').");

            // Step 3: Select C2_UPLIFT support -> click REAL BtnRunScreening -> banner MUST transition to C2_UPLIFT + Bearing FAIL!
            var cmbSupport = window.FindFirstDescendant(cf => cf.ByAutomationId("CmbSupport"));
            Assert.NotNull(cmbSupport);
            cmbSupport.Focus();
            Keyboard.Press(VirtualKeyShort.DOWN);
            Wait.UntilInputIsProcessed(TimeSpan.FromMilliseconds(150));
            var swClick3 = Stopwatch.StartNew();
            btnRun.Invoke();

            var failOk = Retry.WhileFalse(
                () =>
                {
                    string txt = window.FindFirstDescendant(cf => cf.ByAutomationId("LblScreenBanner"))?.Name ?? "";
                    return txt.Contains("C2_UPLIFT", StringComparison.Ordinal)
                        && txt.Contains("OVERALL: FAIL", StringComparison.Ordinal);
                },
                TimeSpan.FromSeconds(4));
            swClick3.Stop();
            string afterUplift = window.FindFirstDescendant(cf => cf.ByAutomationId("LblScreenBanner"))?.Name ?? "";
            Assert.True(failOk.Result, $"Clicking BtnRunScreening for C2_UPLIFT must produce C2_UPLIFT + OVERALL: FAIL (actual: '{afterUplift}').");

            double maxClickMs = Math.Round(Math.Max(swClick1.Elapsed.TotalMilliseconds,
                Math.Max(swClick2.Elapsed.TotalMilliseconds, swClick3.Elapsed.TotalMilliseconds)), 2);
            Assert.True(maxClickMs < 3500.0, $"GUI BtnRunScreening max latency {maxClickMs} ms exceeded 3500 ms responsiveness ceiling.");

            string? perfOut = Environment.GetEnvironmentVariable("OPTISTRUCT_GUI_PERF_OUT");
            if (!string.IsNullOrWhiteSpace(perfOut))
            {
                string? dir = Path.GetDirectoryName(perfOut);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                var payload = new
                {
                    click1_not_checked_ms = Math.Round(swClick1.Elapsed.TotalMilliseconds, 2),
                    click2_aci318_fail_ms = Math.Round(swClick2.Elapsed.TotalMilliseconds, 2),
                    click3_uplift_fail_ms = Math.Round(swClick3.Elapsed.TotalMilliseconds, 2),
                    max_click_latency_ms = maxClickMs
                };
                File.WriteAllText(perfOut, JsonSerializer.Serialize(payload));
            }
        }
        finally
        {
            try { app.Close(); } catch (Exception ex) { Trace.WriteLine($"UiHarness Close: {ex.Message}"); }
            try { if (!app.HasExited) app.Kill(); } catch (Exception ex) { Trace.WriteLine($"UiHarness Kill: {ex.Message}"); }
        }
    }
}
