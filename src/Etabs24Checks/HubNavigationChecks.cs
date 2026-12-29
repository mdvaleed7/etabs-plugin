using CSiNET8PluginExample1;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Button = System.Windows.Controls.Button;
using Border = System.Windows.Controls.Border;
using StackPanel = System.Windows.Controls.StackPanel;
using TextBlock = System.Windows.Controls.TextBlock;

internal static class HubNavigationChecks
{
    internal static int Run(string? renderOutput = null)
    {
        var hub = new FluentHubWindow();
        int checks = 0;
        void Must(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException(label);
            checks++; Console.WriteLine("OK " + label);
        }
        try
        {
            void Select(string name) => hub.CategoryPanel.Children.OfType<Button>().Single(x => (string)x.Content == name)
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Border[] Cards() => hub.ToolCardsPanel.Children.OfType<Border>().Where(x => x.Visibility == Visibility.Visible).ToArray();
            Button Open(Border card) => ((StackPanel)card.Child).Children.OfType<Button>().Single();
            string Name(Border card) => ((StackPanel)card.Child).Children.OfType<TextBlock>().ElementAt(1).Text;
            Must(hub.CategoryPanel.Children.OfType<Button>().Select(x => (string)x.Content).SequenceEqual(FluentHubWindow.Categories), "exact navigation categories");
            Must(Cards().Length == 0 && hub.HomeDashboard.Visibility == Visibility.Visible && hub.SearchPanel.Visibility == Visibility.Collapsed && hub.EmptyState.Visibility == Visibility.Collapsed, "Home dashboard only; no duplicate cards or search");
            var all = hub.ToolCardsPanel.Children.OfType<Border>().ToArray();
            Must(all.Length == 52 && all.Select(Name).Distinct().Count() == all.Length, "52 unique route titles");
            Must(all.Any(x => !Open(x).IsEnabled) && all.Any(x => Open(x).IsEnabled), "offline availability gate");
            Select("Seismic"); Must(Cards().Length == 16 && Cards().All(x => !Open(x).IsEnabled), "seismic routes; disconnected native tools disabled");
            Must(Cards().Count(x => Name(x).Contains("Stiffness")) == 1, "one stiffness workflow");
            hub.TxtSearch.Text = "upper/lower";
            Must(Cards().Length == 1 && Name(Cards()[0]).Contains("Stiffness"), "upper/lower search routes to stiffness");
            hub.TxtSearch.Text = "stiffness upper/lower";
            Must(Cards().Length == 1 && Name(Cards()[0]).Contains("Stiffness"), "search matches all words regardless of order");
            hub.TxtSearch.Text = "no such tool";
            Must(Cards().Length == 0 && hub.EmptyState.Visibility == Visibility.Visible, "explicit empty search state");
            hub.TxtSearch.Text = "";
            Select("Loads"); Must(Cards().Length == 4, "four loads workflows");
            Select("Model Tools"); Must(Cards().Length == 11, "eleven model tools");
            Select("Detailing"); Must(Cards().Length == 8, "eight detailing tools (including grouped cages, wall assemblies, slab strips)");
            Select("Foundations"); Must(Cards().Length == 1 && Open(Cards()[0]).IsEnabled, "foundation demands & SAFE handoff route available offline");
            hub.TxtSearch.Text = "SAFE handoff";
            Must(Cards().Length == 1 && Name(Cards()[0]).Contains("Foundation"), "SAFE handoff search routes to Foundations");
            hub.TxtSearch.Text = "";
            Select("Advanced"); Must(Cards().Length == 10, "ten advanced tools (including IS 16700 stability & backstay)");
            Select("Reports"); Must(Cards().Length == 2, "reports plus worksheets");
            hub.SelectCategory(FluentHubWindow.AllWorkflows);
            Must(Cards().Length == all.Length && hub.SearchLabel.Text == "Search all workflows", "Ctrl+K lists every workflow");
            hub.TxtSearch.Text = "SAFE handoff";
            Must(Cards().Length == 1 && Name(Cards()[0]).Contains("Foundation"), "search across all sections finds SAFE handoff");
            Select("Home"); Must(Cards().Length == 0 && hub.HomeDashboard.Visibility == Visibility.Visible, "return Home hides all route cards");
            Select("Seismic");
            var content = (FrameworkElement)hub.Content;
            foreach (var theme in new[]{ ApplicationTheme.Dark, ApplicationTheme.Light })
            {
                hub.ThemeToggle.IsChecked = theme == ApplicationTheme.Dark;
                foreach (var size in new[]{new System.Windows.Size(1040,660), new System.Windows.Size(1360,860)})
                {
                    content.Measure(size); content.Arrange(new Rect(size)); content.UpdateLayout();
                    content.Measure(size); content.Arrange(new Rect(size)); content.UpdateLayout();
                    var bitmap = new RenderTargetBitmap((int)size.Width,(int)size.Height,96,96,PixelFormats.Pbgra32);
                    bitmap.Render(content);
                    if (renderOutput != null)
                    {
                        Directory.CreateDirectory(renderOutput);
                        var encoder = new PngBitmapEncoder();
                        encoder.Frames.Add(BitmapFrame.Create(bitmap));
                        using var file = File.Open(Path.Combine(renderOutput, $"seismic-{theme}-{size.Width}x{size.Height}.png"), FileMode.CreateNew);
                        encoder.Save(file);
                    }
                    Must(hub.CategoryPanel.ActualWidth > 0 && hub.ToolCardsPanel.ActualWidth > 0 &&
                         hub.CategoryPanel.ActualHeight > 0 && bitmap.PixelWidth == size.Width,
                         $"offscreen {theme} layout {size.Width}x{size.Height}");
                }
            }
            Select("Home");
            foreach (var theme in new[]{ ApplicationTheme.Dark, ApplicationTheme.Light })
            {
                hub.ThemeToggle.IsChecked = theme == ApplicationTheme.Dark;
                var size = new System.Windows.Size(1040,660);
                content.Measure(size); content.Arrange(new Rect(size)); content.UpdateLayout();
                var bitmap = new RenderTargetBitmap(1040,660,96,96,PixelFormats.Pbgra32); bitmap.Render(content);
                Must(hub.HomeDashboard.ActualHeight > 0 && Cards().Length == 0 && hub.AnalysisSummary.Text.Contains("NOT CHECKED"), $"offscreen {theme} Home dashboard");
                if(renderOutput != null)
                {
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(bitmap));
                    using var file = File.Open(Path.Combine(renderOutput, $"home-{theme}-1040x660.png"),FileMode.CreateNew);
                    encoder.Save(file);
                }
            }
            checks += StiffnessUiChecks.Run(renderOutput);
            Console.WriteLine($"Passed {checks} navigation/setup checks; no ETABS attachment or visible window.");
            return 0;
        }
        catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally { hub.Close(); }
    }
}
