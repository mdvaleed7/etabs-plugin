using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;

namespace EtabsHelperSetup;

internal static class Program
{
    internal const string AppName = "EtabsHelper";
    internal const string AppVersion = "2.1.0";
    internal const string Publisher = "Anonymous";
    internal const string PayloadResourceName = "EtabsHelperSetup.Payload.zip";
    internal const string UninstallRegPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\EtabsHelper";

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Any(a => a.Equals("--uninstall", StringComparison.OrdinalIgnoreCase)))
            return RunUninstall(args.Any(a => a.Equals("--silent", StringComparison.OrdinalIgnoreCase)));

        if (args.Any(a => a.Equals("--silent", StringComparison.OrdinalIgnoreCase)))
        {
            string? dirArg = args.FirstOrDefault(a => a.StartsWith("--dir=", StringComparison.OrdinalIgnoreCase))?[6..].Trim('"');
            string installDir = string.IsNullOrWhiteSpace(dirArg) ? DefaultInstallDir() : dirArg;
            bool noLaunch = args.Any(a => a.Equals("--no-launch", StringComparison.OrdinalIgnoreCase));
            try
            {
                string? apiDll = DetectEtabsApiDll();
                InstallerEngine.Install(installDir, apiDll, createDesktopShortcut: true, createStartMenu: true, registerUninstall: true, _ => { });
                Console.WriteLine($"Installed {AppName} to {installDir}");
                if (!noLaunch)
                    Process.Start(new ProcessStartInfo(Path.Combine(installDir, "EtabsHelper.exe")) { UseShellExecute = true });
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Silent installation failed: {ex.Message}");
                return 1;
            }
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new SetupWizardForm());
        return 0;
    }

    internal static string DefaultInstallDir() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", AppName);

    internal static string? DetectEtabsApiDll()
    {
        try
        {
            foreach (var proc in Process.GetProcessesByName("ETABS"))
            {
                using (proc)
                {
                    try
                    {
                        string? dir = Path.GetDirectoryName(proc.MainModule?.FileName);
                        if (!string.IsNullOrWhiteSpace(dir))
                        {
                            string p = Path.Combine(dir, "ETABSv1.dll");
                            if (File.Exists(p)) return p;
                        }
                    }
                    catch { }
                }
            }
        }
        catch { }

        string[] versions = ["ETABS 24", "ETABS 23", "ETABS 22", "ETABS 21", "ETABS 20"];
        foreach (string root in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"C:\Program Files" }.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(root)) continue;
            foreach (string ver in versions)
            {
                string candidate = Path.Combine(root, "Computers and Structures", ver, "ETABSv1.dll");
                if (File.Exists(candidate)) return candidate;
            }
        }
        return null;
    }

    private static int RunUninstall(bool silent)
    {
        if (!silent)
        {
            var confirm = MessageBox.Show(
                $"Uninstall {AppName} and remove its Desktop and Start Menu shortcuts?\r\n\r\nYour ETABS models and ETABS installation will not be touched.",
                $"{AppName} Uninstall", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (confirm != DialogResult.Yes) return 0;
        }
        try
        {
            InstallerEngine.Uninstall();
            if (!silent)
                MessageBox.Show($"Removed matching {AppName} files. Modified files and the running uninstaller are kept.", $"{AppName} Uninstall", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 0;
        }
        catch (Exception ex)
        {
            if (!silent)
                MessageBox.Show($"Uninstall error:\r\n{ex.Message}", $"{AppName} Uninstall", MessageBoxButtons.OK, MessageBoxIcon.Error);
            else
                Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }
}

internal static class InstallerEngine
{
    internal static void Install(
        string installDir,
        string? etabsApiDll,
        bool createDesktopShortcut,
        bool createStartMenu,
        bool registerUninstall,
        Action<string> report)
    {
        if (string.IsNullOrWhiteSpace(installDir))
            throw new ArgumentException("Choose a valid installation folder.");

        string fullInstallDir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(installDir));
        report($"Preparing installation folder: {fullInstallDir}");
        Directory.CreateDirectory(fullInstallDir);

        report("Extracting EtabsHelper application files...");
        using (var archive = Payload())
            InstallFiles(archive, fullInstallDir);

        string appExe = Path.Combine(fullInstallDir, "EtabsHelper.exe");
        if (!File.Exists(appExe))
            throw new FileNotFoundException("EtabsHelper.exe was missing from installer payload.", appExe);

        // Copy installer executable as local uninstaller
        string uninstallerPath = Path.Combine(fullInstallDir, "Uninstall-EtabsHelper.exe");
        string? currentExe = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(currentExe) && File.Exists(currentExe) &&
            !string.Equals(Path.GetFullPath(currentExe), uninstallerPath, StringComparison.OrdinalIgnoreCase))
        {
            report("Installing uninstaller...");
            File.Copy(currentExe, uninstallerPath, overwrite: false);
        }

        // Persist detected/selected ETABSv1.dll path for EtabsHelper.exe first-run auto-connect
        if (!string.IsNullOrWhiteSpace(etabsApiDll) && File.Exists(etabsApiDll))
        {
            report($"Saving ETABSv1.dll location: {etabsApiDll}");
            string settingsDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Program.AppName);
            Directory.CreateDirectory(settingsDir);
            string json = JsonSerializer.Serialize(new { EtabsApiDllPath = Path.GetFullPath(etabsApiDll) }, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(Path.Combine(settingsDir, "settings.json"), json);
        }

        // Desktop shortcut
        if (createDesktopShortcut)
        {
            string desktopLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), $"{Program.AppName}.lnk");
            report($"Creating Desktop shortcut: {desktopLnk}");
            ManageShortcut(desktopLnk, appExe, fullInstallDir, "EtabsHelper — ETABS Structural Automation Development Preview");
        }

        // Start Menu shortcut
        if (createStartMenu)
        {
            string startDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Program.AppName);
            Directory.CreateDirectory(startDir);
            string startLnk = Path.Combine(startDir, $"{Program.AppName}.lnk");
            report($"Creating Start Menu shortcut: {startLnk}");
            ManageShortcut(startLnk, appExe, fullInstallDir, "EtabsHelper — ETABS Structural Automation Development Preview");
        }

        // Per-user Windows Installed Apps entry (no Admin/UAC required)
        if (registerUninstall)
        {
            report("Registering application in Windows Installed Apps (per-user)...");
            using var key = Registry.CurrentUser.CreateSubKey(Program.UninstallRegPath);
            key.SetValue("DisplayName", Program.AppName);
            key.SetValue("DisplayVersion", Program.AppVersion);
            key.SetValue("Publisher", Program.Publisher);
            key.SetValue("InstallLocation", fullInstallDir);
            key.SetValue("DisplayIcon", appExe);
            key.SetValue("UninstallString", $"\"{uninstallerPath}\" --uninstall");
            key.SetValue("QuietUninstallString", $"\"{uninstallerPath}\" --uninstall --silent");
            key.SetValue("NoModify", 1, RegistryValueKind.DWord);
            key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        }

        report("Installation complete.");
    }

    private static ZipArchive Payload() =>
        new(Assembly.GetExecutingAssembly().GetManifestResourceStream(Program.PayloadResourceName)
            ?? throw new InvalidOperationException("Setup has no embedded payload. Build with scripts/Build-Installer.ps1."), ZipArchiveMode.Read);

    // The published launcher has a flat file layout. Never take ownership of a whole folder.
    private static void CheckPayload(ZipArchive archive)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in archive.Entries)
        {
            string name = entry.FullName;
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || !seen.Add(name) ||
                !(name.StartsWith("EtabsHelper.", StringComparison.Ordinal) || name == "wind-settings.json"))
                throw new InvalidDataException($"Unexpected installer entry {name}.");
        }
        if (!seen.Contains("EtabsHelper.exe") || !seen.Contains("EtabsHelper.Plugin.dll"))
            throw new InvalidDataException("Incomplete EtabsHelper package.");
    }

    internal static void InstallFiles(ZipArchive archive, string directory)
    {
        CheckPayload(archive);
        if (File.GetAttributes(directory).HasFlag(FileAttributes.ReparsePoint) || Directory.EnumerateFileSystemEntries(directory).Any())
            throw new IOException("Choose an empty, dedicated application folder. Existing files have been left alone.");
        foreach (var entry in archive.Entries)
            entry.ExtractToFile(Path.Combine(directory, entry.FullName), overwrite: false);
    }

    internal static void RemoveFiles(ZipArchive archive, string directory)
    {
        CheckPayload(archive);
        if (File.GetAttributes(directory).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("Cannot uninstall through a linked folder.");
        foreach (var entry in archive.Entries)
        {
            string path = Path.Combine(directory, entry.FullName);
            var file = new FileInfo(path);
            if (!file.Exists || file.Attributes.HasFlag(FileAttributes.ReparsePoint) || file.Length != entry.Length) continue;
            using var contents = entry.Open();
            using var expected = new MemoryStream();
            contents.CopyTo(expected);
            if (File.ReadAllBytes(path).AsSpan().SequenceEqual(expected.ToArray())) File.Delete(path);
        }
    }

    internal static void Uninstall()
    {
        string? directory;
        using (var key = Registry.CurrentUser.OpenSubKey(Program.UninstallRegPath))
            directory = key?.GetValue("InstallLocation") as string;
        if (string.IsNullOrWhiteSpace(directory) || !Path.IsPathFullyQualified(directory))
            throw new InvalidOperationException("No registered installation was found.");

        string uninstaller = Path.Combine(directory, "Uninstall-EtabsHelper.exe");
        if (!string.Equals(Environment.ProcessPath, uninstaller, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Use the registered uninstaller in Windows Installed Apps.");

        using (var archive = Payload())
            RemoveFiles(archive, directory);

        string exe = Path.Combine(directory, "EtabsHelper.exe");
        string menu = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Program.AppName);
        foreach (var folder in new[] { Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), menu })
        {
            string link = Path.Combine(folder, $"{Program.AppName}.lnk");
            if (File.Exists(link)) ManageShortcut(link, exe, directory, "", remove: true);
        }
        Registry.CurrentUser.DeleteSubKey(Program.UninstallRegPath, throwOnMissingSubKey: false);
    }

    private static void ManageShortcut(string shortcutPath, string targetExe, string workingDir, string description, bool remove = false)
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell")
            ?? throw new InvalidOperationException("Windows Script Host (WScript.Shell) is unavailable for shortcut creation.");
        dynamic shell = Activator.CreateInstance(shellType)!;
        dynamic? shortcut = null;
        try
        {
            shortcut = shell.CreateShortcut(shortcutPath);
            if (remove)
            {
                if (string.Equals((string)shortcut.TargetPath, targetExe, StringComparison.OrdinalIgnoreCase))
                    File.Delete(shortcutPath);
                return;
            }
            if (File.Exists(shortcutPath) && !string.Equals((string)shortcut.TargetPath, targetExe, StringComparison.OrdinalIgnoreCase))
                return;
            shortcut.TargetPath = targetExe;
            shortcut.WorkingDirectory = workingDir;
            shortcut.Description = description;
            shortcut.IconLocation = $"{targetExe},0";
            shortcut.Save();
        }
        finally
        {
            if (shortcut != null) Marshal.FinalReleaseComObject(shortcut);
            Marshal.FinalReleaseComObject(shell);
        }
    }
}

internal sealed class SetupWizardForm : Form
{
    private readonly TextBox _installDirBox = new() { Width = 470 };
    private readonly TextBox _apiDllBox = new() { Width = 470 };
    private readonly CheckBox _chkDesktop = new() { Text = "Create Desktop shortcut (EtabsHelper)", Checked = true, AutoSize = true };
    private readonly CheckBox _chkStartMenu = new() { Text = "Create Start Menu shortcut", Checked = true, AutoSize = true };
    private readonly CheckBox _chkRegister = new() { Text = "Register in Windows Installed Apps (per-user, no Admin required)", Checked = true, AutoSize = true };
    private readonly CheckBox _chkLaunch = new() { Text = "Launch EtabsHelper when setup finishes", Checked = true, AutoSize = true };
    private readonly ProgressBar _progress = new() { Dock = DockStyle.Bottom, Height = 18, Style = ProgressBarStyle.Continuous };
    private readonly TextBox _log = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, Font = new Font("Consolas", 8.5f) };
    private readonly Button _btnInstall = new()
    {
        Text = "Install EtabsHelper", AutoSize = true, Padding = new Padding(14, 6, 14, 6),
        BackColor = Color.FromArgb(15, 76, 129), ForeColor = Color.White, FlatStyle = FlatStyle.Flat
    };
    private readonly Button _btnClose = new() { Text = "Cancel", AutoSize = true, Padding = new Padding(12, 6, 12, 6) };

    internal SetupWizardForm()
    {
        Text = $"{Program.AppName} Setup v{Program.AppVersion}";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        ClientSize = new Size(680, 500);
        Padding = new Padding(16);

        var title = new Label
        {
            Text = $"{Program.AppName} Setup  (v{Program.AppVersion} — Development Preview • Author: {Program.Publisher})",
            Font = new Font("Segoe UI", 12f, FontStyle.Bold),
            ForeColor = Color.FromArgb(15, 60, 110),
            Dock = DockStyle.Top, Height = 30
        };
        var subtitle = new Label
        {
            Text = "Installs EtabsHelper as a Windows desktop app, saves your local ETABSv1.dll path, and creates a Desktop shortcut to connect to running ETABS models.",
            Dock = DockStyle.Top, Height = 36, ForeColor = Color.FromArgb(55, 70, 88)
        };

        // Install directory group
        var grpDir = new GroupBox { Text = "1. Installation Folder (Recommended: Per-User AppData — No Admin Prompt)", Dock = DockStyle.Top, Height = 96, Padding = new Padding(10) };
        _installDirBox.Location = new Point(12, 24);
        _installDirBox.Text = Program.DefaultInstallDir();
        var btnBrowseDir = new Button { Text = "Browse…", Location = new Point(490, 22), Width = 90 };
        btnBrowseDir.Click += (_, _) =>
        {
            using var dlg = new FolderBrowserDialog { SelectedPath = _installDirBox.Text, Description = "Select installation folder for EtabsHelper" };
            if (dlg.ShowDialog(this) == DialogResult.OK) _installDirBox.Text = dlg.SelectedPath;
        };
        var btnRecDir = new Button { Text = "Recommended (%LocalAppData%\\Programs\\EtabsHelper)", Location = new Point(12, 56), AutoSize = true };
        btnRecDir.Click += (_, _) => _installDirBox.Text = Program.DefaultInstallDir();
        var btnCFolder = new Button { Text = @"Use C:\EtabsHelper", Location = new Point(350, 56), AutoSize = true };
        btnCFolder.Click += (_, _) => _installDirBox.Text = @"C:\EtabsHelper";
        grpDir.Controls.AddRange([_installDirBox, btnBrowseDir, btnRecDir, btnCFolder]);

        // ETABSv1.dll group
        var grpApi = new GroupBox { Text = "2. Local CSI ETABSv1.dll Location (Auto-Detected — Never Bundled)", Dock = DockStyle.Top, Height = 64, Padding = new Padding(10) };
        _apiDllBox.Location = new Point(12, 24);
        _apiDllBox.Text = Program.DetectEtabsApiDll() ?? "";
        var btnBrowseApi = new Button { Text = "Browse…", Location = new Point(490, 22), Width = 90 };
        btnBrowseApi.Click += (_, _) =>
        {
            using var dlg = new OpenFileDialog
            {
                Title = "Locate ETABSv1.dll",
                Filter = "CSI ETABS API (ETABSv1.dll)|ETABSv1.dll|All DLLs (*.dll)|*.dll"
            };
            if (dlg.ShowDialog(this) == DialogResult.OK) _apiDllBox.Text = dlg.FileName;
        };
        grpApi.Controls.AddRange([_apiDllBox, btnBrowseApi]);

        // Options group
        var grpOpt = new GroupBox { Text = "3. Shortcuts & Options", Dock = DockStyle.Top, Height = 108, Padding = new Padding(10) };
        var optFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        optFlow.Controls.AddRange([_chkDesktop, _chkStartMenu, _chkRegister, _chkLaunch]);
        grpOpt.Controls.Add(optFlow);

        // Log box
        var grpLog = new GroupBox { Text = "Setup Status", Dock = DockStyle.Fill, Padding = new Padding(8) };
        grpLog.Controls.Add(_log);

        // Bottom bar
        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 8, 0, 0) };
        actions.Controls.AddRange([_btnInstall, _btnClose]);

        _btnClose.Click += (_, _) => Close();
        _btnInstall.Click += (_, _) => RunInstall();

        Controls.Add(grpLog);
        Controls.Add(grpOpt);
        Controls.Add(grpApi);
        Controls.Add(grpDir);
        Controls.Add(subtitle);
        Controls.Add(title);
        Controls.Add(_progress);
        Controls.Add(actions);
        AcceptButton = _btnInstall;
    }

    private void RunInstall()
    {
        _btnInstall.Enabled = false;
        _log.Clear();
        _progress.Value = 10;
        try
        {
            string dir = _installDirBox.Text.Trim();
            string api = _apiDllBox.Text.Trim();
            InstallerEngine.Install(dir, api, _chkDesktop.Checked, _chkStartMenu.Checked, _chkRegister.Checked, msg =>
            {
                _log.AppendText(msg + Environment.NewLine);
                if (_progress.Value < 90) _progress.Value += 15;
                Application.DoEvents();
            });
            _progress.Value = 100;
            _btnClose.Text = "Finish";
            MessageBox.Show(this,
                $"{Program.AppName} was installed cleanly to:\r\n{dir}\r\n\r\nUse the Desktop shortcut '{Program.AppName}' to connect to any running ETABS model.",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Information);

            if (_chkLaunch.Checked)
            {
                string exe = Path.Combine(dir, "EtabsHelper.exe");
                if (File.Exists(exe))
                    Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
            }
            Close();
        }
        catch (Exception ex)
        {
            _log.AppendText("ERROR: " + ex.Message + Environment.NewLine);
            _progress.Value = 0;
            _btnInstall.Enabled = true;
            MessageBox.Show(this, $"Installation failed:\r\n{ex.Message}\r\n\r\nTip: If installing directly to C:\\, try the Recommended %LocalAppData% folder or run as Administrator.",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
