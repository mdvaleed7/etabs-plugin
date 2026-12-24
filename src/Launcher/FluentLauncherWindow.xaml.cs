using System.IO;
using System.Windows;
using System.Windows.Controls;
using Button = System.Windows.Controls.Button;
using Control = System.Windows.Controls.Control;
using System.Windows.Input;
using System.Windows.Media;
using CSiNET8PluginExample1;
using Microsoft.Win32;
using Color = System.Windows.Media.Color;
using MessageBox = System.Windows.MessageBox;
using MessageBoxButton = System.Windows.MessageBoxButton;
using MessageBoxImage = System.Windows.MessageBoxImage;
using MessageBoxResult = System.Windows.MessageBoxResult;

namespace EtabsHelperApp;

public partial class FluentLauncherWindow : Window
{
    private bool _initializing = true;

    public FluentLauncherWindow()
    {
        FluentThemeHelper.ApplyToWindow(this, ApplicationTheme.Dark);
        InitializeComponent();
        _initializing = false;
        Loaded += (_, _) => RefreshInstances();
    }

    private void OnThemeToggled(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        var theme = ThemeToggle.IsChecked == true ? ApplicationTheme.Dark : ApplicationTheme.Light;
        FluentThemeHelper.ApplyToWindow(this, theme);
    }

    private void UpdateApiStatus()
    {
        string? path = EtabsApiResolver.CurrentApiDllPath;
        if (EtabsApiResolver.RestartRequired)
        {
            TxtApiPath.Text = path ?? "";
            TxtApiStatus.Text = "Restart required to switch API";
            TxtApiStatus.Foreground = new SolidColorBrush(Color.FromRgb(220, 38, 38));
        }
        else if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
        {
            TxtApiPath.Text = path;
            TxtApiStatus.Text = "Ready";
            TxtApiStatus.Foreground = new SolidColorBrush(Color.FromRgb(22, 163, 74));
        }
        else
        {
            TxtApiPath.Text = "(Not detected — click Browse ETABSv1.dll...)";
            TxtApiStatus.Text = "Locate ETABSv1.dll";
            TxtApiStatus.Foreground = new SolidColorBrush(Color.FromRgb(220, 38, 38));
        }
    }

    private void BrowseApiDll()
    {
        var open = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Locate ETABSv1.dll in your CSI ETABS installation folder",
            Filter = "CSI ETABS API (ETABSv1.dll)|ETABSv1.dll",
            InitialDirectory = Directory.Exists(@"C:\Program Files\Computers and Structures")
                ? @"C:\Program Files\Computers and Structures"
                : Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)
        };
        if (open.ShowDialog(this) != true) return;
        try
        {
            EtabsApiResolver.SetCustomApiDllPath(open.FileName);
            RefreshInstances();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private bool EnsureApiAvailable()
    {
        UpdateApiStatus();
        if (EtabsApiResolver.RestartRequired)
        {
            MessageBox.Show(this, "Showing the loaded API. Restart EtabsHelper to use the saved selection.", Title, MessageBoxButton.OK, MessageBoxImage.Information);
            return false;
        }
        if (!string.IsNullOrWhiteSpace(EtabsApiResolver.CurrentApiDllPath)) return true;

        var res = MessageBox.Show(this,
            "ETABSv1.dll was not found in the standard CSI ETABS folders.\r\n\r\n" +
            "Would you like to browse to your local ETABSv1.dll now?",
            Title, MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (res == MessageBoxResult.Yes) BrowseApiDll();
        return !EtabsApiResolver.RestartRequired && !string.IsNullOrWhiteSpace(EtabsApiResolver.CurrentApiDllPath);
    }

    private void RunWithApi(Action action)
    {
        if (!EnsureApiAvailable()) return;
        try { action(); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void RefreshInstances()
    {
        BtnConnect.IsEnabled = false;
        LstInstances.Items.Clear();
        UpdateApiStatus();

        if (EtabsApiResolver.RestartRequired)
        {
            LstInstances.Items.Add("Showing the loaded API. Restart EtabsHelper to use the saved selection.");
            return;
        }
        if (string.IsNullOrWhiteSpace(EtabsApiResolver.CurrentApiDllPath))
        {
            LstInstances.Items.Add("Locate ETABSv1.dll above, open a model in ETABS, then click Refresh Running Models.");
            return;
        }

        var models = EtabsConnector.ListRunningInstances();
        UpdateApiStatus();
        if (EtabsApiResolver.RestartRequired)
        {
            LstInstances.Items.Add("Showing the loaded API. Restart EtabsHelper to use the saved selection.");
            return;
        }

        foreach (var item in models) LstInstances.Items.Add(item);

        if (LstInstances.Items.Count == 0)
            LstInstances.Items.Add("No running ETABS instance found. Open a model in ETABS, then click 'Refresh Running Models'.");
        else if (LstInstances.Items.Count == 1 && LstInstances.Items[0] is RunningEtabsInstance)
            LstInstances.SelectedIndex = 0;
    }

    private void Connect()
    {
        if (LstInstances.SelectedItem is not RunningEtabsInstance selected) return;
        RunWithApi(() => EtabsConnector.ConnectAndRun(this, selected));
        RefreshInstances();
    }

    private void BtnBrowseApi_Click(object sender, RoutedEventArgs e) => BrowseApiDll();
    private void BtnRefresh_Click(object sender, RoutedEventArgs e) => RefreshInstances();
    private void BtnConnect_Click(object sender, RoutedEventArgs e) => Connect();
    private void BtnTallOffline_Click(object sender, RoutedEventArgs e) => RunWithApi(EtabsConnector.OpenTallBuildingOffline);
    private void BtnWindOffline_Click(object sender, RoutedEventArgs e) => RunWithApi(EtabsConnector.OpenWindStudioOffline);
    private void BtnConfOffline_Click(object sender, RoutedEventArgs e) => RunWithApi(EtabsConnector.OpenConfinementOffline);
    private void BtnShortOffline_Click(object sender, RoutedEventArgs e) => RunWithApi(EtabsConnector.OpenShorteningOffline);
    private void BtnScheduleOffline_Click(object sender, RoutedEventArgs e) => RunWithApi(EtabsConnector.OpenScheduleOffline);

    private void LstInstances_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        BtnConnect.IsEnabled = LstInstances.SelectedItem is RunningEtabsInstance;

    private void LstInstances_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (BtnConnect.IsEnabled) Connect();
    }
}
