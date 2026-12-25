using System.Text.Json;
using System.Windows.Interop;
using W = System.Windows;
using C = System.Windows.Controls;
using M = System.Windows.Media;

namespace CSiNET8PluginExample1;

internal sealed record BeamLayerPreferences(string Width, string Depth, bool Share)
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EtabsHelper", "layers.json");

    private void Validate()
    {
        MultiLayerBeamReview.ReadLimits(Width, 40);
        if (!string.IsNullOrWhiteSpace(Depth)) MultiLayerBeamReview.ReadLimits(Depth, 6);
    }

    public static BeamLayerPreferences? Edit(IntPtr owner, double width, double depth, string widths, string depths, bool share)
    {
        var panel = new C.StackPanel { Margin = new W.Thickness(24) };
        var window = new W.Window { Title = "ETABS Helper  /  Beam layer preferences", Width = 650,
            MinWidth = 470, Height = 510, MinHeight = 370, WindowStartupLocation = W.WindowStartupLocation.CenterOwner,
            Content = new C.ScrollViewer { Content = panel, VerticalScrollBarVisibility = C.ScrollBarVisibility.Auto } };
        new WindowInteropHelper(window).Owner = owner;
        void Label(string text, int size = 14) => panel.Children.Add(new C.TextBlock
            { Text = text, FontSize = size, TextWrapping = W.TextWrapping.Wrap, Margin = new W.Thickness(0, 10, 0, 6) });
        C.TextBox Field(string text)
        {
            var field = new C.TextBox { Text = text, Padding = new W.Thickness(7), FontSize = 15 };
            panel.Children.Add(field);
            return field;
        }
        Label($"Beam section   {width:G6} × {depth:G6} mm", 21);
        Label("Enter minimum dimension in mm and count, starting at zero. Separate pairs with semicolons.");
        Label("Width and maximum bars per row   ·   Example  0:3;300:4;450:6");
        var w = Field(widths);
        Label("Depth and preferred layers per face   ·   Example  0:1;500:2  ·  Optional");
        var d = Field(depths);
        var shared = new C.CheckBox { Content = "Fit extra bars between fixed through bars where clearance permits",
            IsChecked = share, Margin = new W.Thickness(0, 16, 0, 8) };
        panel.Children.Add(shared);
        var summary = new C.TextBlock { TextWrapping = W.TextWrapping.Wrap, MinHeight = 50,
            Padding = new W.Thickness(10), Background = M.Brushes.AliceBlue, Foreground = M.Brushes.MidnightBlue };
        panel.Children.Add(summary);
        var row = new C.WrapPanel();
        panel.Children.Add(row);
        BeamLayerPreferences? accepted = null;
        BeamLayerPreferences Current()
        {
            var settings = new BeamLayerPreferences(w.Text.Trim(), d.Text.Trim(), shared.IsChecked == true);
            settings.Validate();
            return settings;
        }
        void Preview()
        {
            try
            {
                var p = Current();
                int bars = MultiLayerBeamReview.ReadLimits(p.Width, 40).Last(x => x.Width <= width).Count;
                string layers = p.Depth.Length == 0 ? "Use maximum" : MultiLayerBeamReview.ReadLimits(p.Depth, 6).Last(x => x.Width <= depth).Count.ToString();
                summary.Text = $"This section    ·    Up to {bars} bars per row    ·    Preferred layers  {layers}.  The hard layer limit still applies.";
            }
            catch (InvalidDataException ex) { summary.Text = ex.Message; }
        }
        w.TextChanged += (_, _) => Preview();
        d.TextChanged += (_, _) => Preview();
        Preview();
        void Button(string text, Action click)
        {
            var button = new C.Button { Content = text, Padding = new W.Thickness(12, 7, 12, 7), Margin = new W.Thickness(0, 16, 8, 0) };
            button.Click += (_, _) => { try { click(); } catch (Exception ex) { summary.Text = ex.Message; } };
            row.Children.Add(button);
        }
        Button("Load saved", () =>
        {
            if (!File.Exists(FilePath)) throw new InvalidDataException("Save a profile on this computer first.");
            if (new FileInfo(FilePath).Length > 8192) throw new InvalidDataException("Invalid saved profile size.");
            var p = JsonSerializer.Deserialize<BeamLayerPreferences>(File.ReadAllText(FilePath));
            if (p?.Width == null || p.Depth == null) throw new InvalidDataException("Incomplete profile.");
            p.Validate();
            w.Text = p.Width; d.Text = p.Depth; shared.IsChecked = p.Share; Preview();
        });
        Button("Save profile", () =>
        {
            var json = JsonSerializer.Serialize(Current());
            if (json.Length > 8192) throw new InvalidDataException("Profile is too long.");
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            string temp = FilePath + "." + Guid.NewGuid().ToString("N");
            try { File.WriteAllText(temp, json); File.Move(temp, FilePath, true); }
            finally { File.Delete(temp); }
            summary.Text = "Profile saved. Select Use settings to apply it to this beam.";
        });
        Button("Cancel", () => window.DialogResult = false);
        Button("Use settings", () => { accepted = Current(); window.DialogResult = true; });
        return window.ShowDialog() == true ? accepted : null;
    }
}
