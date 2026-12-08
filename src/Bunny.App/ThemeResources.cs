using System.Windows;
using System.Windows.Media;
using Bunny.Core;

namespace Bunny.App;

internal static class ThemeResources
{
    private static AppTheme? current;

    public static void EnsureInitialized()
    {
        if (current is null) Apply(AppTheme.Dark);
    }

    public static void Apply(AppTheme theme)
    {
        if (!Enum.IsDefined(theme)) throw new ArgumentOutOfRangeException(nameof(theme));
        if (current == theme) return;
        var dark = theme == AppTheme.Dark;
        var palette = new (string Key, string Dark, string Light)[]
        {
            ("Canvas", "#1C1D21", "#FAFBFB"), ("SidebarSurface", "#17181B", "#F3F5F5"),
            ("Surface", "#25262B", "#FFFFFF"), ("Ink", "#F1F3F4", "#252B2C"),
            ("Muted", "#ADB2BA", "#626C6D"), ("Line", "#3D4048", "#E0E5E5"),
            ("Accent", "#67D8C3", "#087F75"), ("AccentInk", "#142522", "#FFFFFF"),
            ("HoverSurface", "#30363B", "#E8EEEE"), ("SelectedSurface", "#28463F", "#DDF2EE"),
            ("SubtleSurface", "#292E32", "#EFF6F4"), ("TabSurface", "#27292F", "#F0F3F3"),
            ("ScrollThumb", "#606772", "#B8C1C1"), ("ToggleTrack", "#626873", "#9DA6A8"),
            ("ToggleThumb", "#FFFFFF", "#FFFFFF"), ("Success", "#86DCA3", "#146B36"),
            ("Error", "#FF9A9A", "#B42332"), ("Warning", "#F4CB74", "#85610D"),
            ("OverlaySurface", "#242428", "#EFF3F3"), ("OverlayInk", "#FFF4F4", "#252B2C"),
            ("OverlayMuted", "#D8D0D0", "#566364"), ("ActionSurface", "#064706", "#087F75"),
            ("ActionInk", "#FFFFFF", "#FFFFFF")
        };
        foreach (var (key, darkColor, lightColor) in palette)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark ? darkColor : lightColor));
            brush.Freeze();
            Application.Current.Resources[key] = brush;
        }
        current = theme;
    }
}
