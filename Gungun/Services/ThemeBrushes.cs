using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Gungun.Services;

/// <summary>
/// Brushes straight out of the app's theme dictionary. <see cref="AppTheme.Apply"/> repaints those
/// brush instances in place, so a window that hands one to an element follows a theme change while it
/// is open - no rebuild, no stale colours. The fallback only matters if a window is created before the
/// shell has painted.
/// </summary>
internal static class ThemeBrushes
{
    internal static Brush Of(string key, Color fallback)
    {
        if (Application.Current?.Resources is { } resources && Find(resources, key) is { } brush)
        {
            return brush;
        }

        return new SolidColorBrush(fallback);
    }

    /// <summary>
    /// The brush for <paramref name="key"/>, out of the theme dictionary the app repaints in place.
    /// </summary>
    /// <remarks>
    /// Always the "Default" dictionary's instance, never the "Light" one. Code-built rows are
    /// measured once, when they are built - a brush picked by the element's theme at that moment
    /// would keep whatever the theme happened to be then, and a page built before the light theme
    /// was applied would stay dark. Painting the same shared instance is what makes a live switch
    /// reach them, so <see cref="PaintSettings"/> writes the light values into that dictionary too.
    /// </remarks>
    internal static Brush Themed(DependencyObject? context, string key)
    {
        _ = context;

        var resources = Application.Current?.Resources;
        if (resources is null)
        {
            return new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0x00, 0xFF));
        }

        return FindThemed(resources, "Default", key)
            ?? Find(resources, key)
            ?? new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0x00, 0xFF));
    }

    /// <summary>The settings window's palette, dark and light. Alpha-exact.</summary>
    private static readonly (string Key, uint Dark, uint Light)[] SettingsRoles =
    {
        ("SettingsWindowBrush", 0xFF000000, 0xFFF7F7F9),
        ("SettingsCardBrush", 0xFF1C1C1E, 0xFFFFFFFF),
        ("SettingsRowBrush", 0xFF2C2C2E, 0xFFEFEFF4),
        ("SettingsInkBrush", 0xFFF2F2F7, 0xFF1C1C1E),
        ("SettingsMutedBrush", 0xFFAEAEB2, 0xFF5B5B60),
        ("SettingsDividerBrush", 0x14FFFFFF, 0x1A000000),
        ("SettingsAccentBrush", 0xFF0A84FF, 0xFF007AFF),
        ("SettingsPinkBrush", 0xFFFF2D55, 0xFFD70036),
        ("SettingsGoalBrush", 0xFF4D9BFF, 0xFF0A62C4),
        ("SettingsTextPrimaryBrush", 0xFFFFFFFF, 0xFF1C1C1E),
        ("SettingsTextInactiveBrush", 0xFFF2F2F7, 0xFF3A3A3C),
        ("SettingsTextSecondaryBrush", 0xFFAEAEB2, 0xFF5B5B60),
        ("SettingsTextTertiaryBrush", 0xFF8E8E93, 0xFF8A8A8E),
        ("ButtonHoverBackgroundBrush", 0xFF2C2C2E, 0xFFE9E9EE),
        ("ButtonPressedBackgroundBrush", 0xFF3A3A3C, 0xFFDCDCE3),
        ("ButtonDisabledForegroundBrush", 0xFF8E8E96, 0xFF9A9AA0),
        ("SettingsRailSeparatorBrush", 0x1FFFFFFF, 0x1F000000),
        ("SettingsSearchBrush", 0xFF1C1C1E, 0xFFFFFFFF),
    };

    /// <summary>
    /// Paints the settings palette for the requested appearance by mutating the one set of brush
    /// instances both XAML and code hold.
    /// </summary>
    /// <remarks>
    /// The XAML side could rely on the theme dictionaries swapping, and does for anything declared
    /// in markup. Code-built rows cannot: they resolve a brush once. Writing the light values into
    /// the same instances keeps both halves of the window in step, so a row the code creates is the
    /// same colour as the card the markup declares.
    /// </remarks>
    internal static void PaintSettings(bool light)
    {
        var resources = Application.Current?.Resources;
        if (resources is null)
        {
            return;
        }

        foreach (var (key, dark, lightValue) in SettingsRoles)
        {
            if (FindThemed(resources, "Default", key) is SolidColorBrush brush)
            {
                brush.Color = ToColor(light ? lightValue : dark);
            }

            // The Light dictionary stays correct too, so a markup element that has already switched
            // to it reads the same value as everything painted here.
            if (light && FindThemed(resources, "Light", key) is SolidColorBrush lightBrush)
            {
                lightBrush.Color = ToColor(lightValue);
            }
        }
    }

    private static Color ToColor(uint argb) => Color.FromArgb(
        (byte)(argb >> 24),
        (byte)(argb >> 16),
        (byte)(argb >> 8),
        (byte)argb);

    /// <summary>Walks merged dictionaries for a named theme dictionary, then for the key inside it.</summary>
    private static Brush? FindThemed(ResourceDictionary dictionary, string themeName, string key)
    {
        if (dictionary.ThemeDictionaries.TryGetValue(themeName, out var themed)
            && themed is ResourceDictionary theme
            && Find(theme, key) is { } brush)
        {
            return brush;
        }

        foreach (var merged in dictionary.MergedDictionaries)
        {
            if (FindThemed(merged, themeName, key) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>Walks merged dictionaries, exactly as <see cref="AppTheme"/>'s own lookup does.</summary>
    internal static Brush? Find(ResourceDictionary dictionary, string key)
    {
        if (dictionary.TryGetValue(key, out var direct) && direct is Brush brush)
        {
            return brush;
        }

        foreach (var merged in dictionary.MergedDictionaries)
        {
            if (Find(merged, key) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
