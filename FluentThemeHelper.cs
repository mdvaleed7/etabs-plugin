using System.Windows;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;
using Wpf.Ui.Markup;

namespace CSiNET8PluginExample1;

/// <summary>
/// Window-scoped WPF-UI 4.3.0 (lepoco/wpfui) Fluent Design theme injector.
/// Safely merges ThemesDictionary and ControlsDictionary directly onto each Window so
/// Fluent styling works identically inside CSI ETABS (where Application.Current may be null)
/// and in the standalone EtabsHelper desktop launcher.
/// </summary>
public static class FluentThemeHelper
{
    public static void ApplyToWindow(FrameworkElement root, ApplicationTheme theme = ApplicationTheme.Dark)
    {
        root.Resources.MergedDictionaries.Clear();
        root.Resources.MergedDictionaries.Add(new ThemesDictionary { Theme = theme });
        root.Resources.MergedDictionaries.Add(new ControlsDictionary());

        if (root is FluentWindow fw)
            fw.WindowBackdropType = WindowBackdropType.Mica;

        if (System.Windows.Application.Current != null)
        {
            try { ApplicationThemeManager.Apply(theme); }
            catch { /* Window-scoped resources already active */ }
        }
    }
}
