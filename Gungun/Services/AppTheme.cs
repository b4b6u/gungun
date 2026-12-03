using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Gungun.Services.Glass;
using Gungun.Settings;
using Windows.UI;

namespace Gungun.Services;

/// <summary>
/// One look for the whole app: the shell behind the notch, the four card colours, the ink that sits
/// on them and how the cards are built. A palette is applied by mutating the brushes the XAML already
/// references, so every window that is open - and every window opened later - repaints without being
/// rebuilt. Two card styles sit on top of the same palette: liquid glass (translucent, rim-lit) and
/// solid paper (opaque, grainier).
/// </summary>
public sealed record ThemePalette(
    string Id,
    string Name,
    string Hint,
    Color Shell,
    Color Mint,
    Color Lilac,
    Color Butter,
    Color Sky,
    Color Ink,
    Color GlassInk,
    Color Track,
    Color Active,
    Color ChartBar,
    Color ChartDone,
    Color Grid,
    Color Danger,
    Color BrandA,
    Color BrandB,
    Color DeepGreen);

public static class AppTheme
{
    public const string Glass = ThemeIds.Glass;
    public const string Graphite = ThemeIds.Graphite;
    public const string Meadow = ThemeIds.Meadow;
    public const string Sunset = ThemeIds.Sunset;
    public const string Midnight = ThemeIds.Midnight;
    public const string Default = ThemeIds.Default;

    public static readonly IReadOnlyList<ThemePalette> Options = new[]
    {
        new ThemePalette(
            Glass,
            "Liquid glass",
            "Frosted cards in four pastel tints, with a specular rim. The shipping look.",
            Color.FromArgb(0xFF, 0x0A, 0x0A, 0x0B),
            Color.FromArgb(0xFF, 0x8D, 0xBA, 0x98),
            Color.FromArgb(0xFF, 0xA3, 0x9C, 0xD0),
            Color.FromArgb(0xFF, 0xD2, 0xCA, 0x72),
            Color.FromArgb(0xFF, 0x8C, 0xB1, 0xCD),
            Color.FromArgb(0xFF, 0x10, 0x10, 0x11),
            Color.FromArgb(0xFF, 0xF5, 0xF5, 0xF7),
            Color.FromArgb(0xFF, 0x14, 0x16, 0x1A),
            Color.FromArgb(0xFF, 0x26, 0x2A, 0x31),
            Color.FromArgb(0xE6, 0xF5, 0xF5, 0xF7),
            Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF),
            Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF),
            Color.FromArgb(0xFF, 0xE0, 0x71, 0x6F),
            Color.FromArgb(0xFF, 0xF5, 0xF5, 0xF7),
            Color.FromArgb(0xFF, 0x9A, 0xA7, 0xC7),
            Color.FromArgb(0xFF, 0x7F, 0xA8, 0xD8)),
        new ThemePalette(
            Graphite,
            "Graphite",
            "Grey on grey, one thread of colour.",
            Color.FromArgb(0xFF, 0x0A, 0x0A, 0x0B),
            Color.FromArgb(0xFF, 0x2F, 0x3A, 0x38),
            Color.FromArgb(0xFF, 0x3E, 0x34, 0x42),
            Color.FromArgb(0xFF, 0x45, 0x3C, 0x24),
            Color.FromArgb(0xFF, 0x2C, 0x35, 0x45),
            Color.FromArgb(0xF2, 0xED, 0xED, 0xEF),
            Color.FromArgb(0xF2, 0xED, 0xED, 0xEF),
            Color.FromArgb(0xFF, 0x16, 0x16, 0x17),
            Color.FromArgb(0xFF, 0x3A, 0x3A, 0x3C),
            Color.FromArgb(0xE6, 0xED, 0xED, 0xEF),
            Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF),
            Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF),
            Color.FromArgb(0xFF, 0xE0, 0x7A, 0x7E),
            Color.FromArgb(0xFF, 0xE9, 0xE9, 0xEC),
            Color.FromArgb(0xFF, 0x8E, 0x8E, 0x93),
            Color.FromArgb(0xFF, 0x9C, 0x7B, 0xD8)),
        new ThemePalette(
            Meadow,
            "Meadow",
            "Greener cards, a colder black, brand in moss.",
            Color.FromArgb(0xFF, 0x07, 0x13, 0x0E),
            Color.FromArgb(0xFF, 0x9C, 0xC9, 0xA4),
            Color.FromArgb(0xFF, 0xB6, 0xC9, 0x8F),
            Color.FromArgb(0xFF, 0xE0, 0xCB, 0x86),
            Color.FromArgb(0xFF, 0x93, 0xB6, 0xA8),
            Color.FromArgb(0xF2, 0x16, 0x24, 0x1B),
            Color.FromArgb(0xFF, 0xF3, 0xF7, 0xF1),
            Color.FromArgb(0xFF, 0x15, 0x24, 0x1B),
            Color.FromArgb(0xFF, 0x2F, 0x4A, 0x38),
            Color.FromArgb(0xE6, 0x1C, 0x2A, 0x22),
            Color.FromArgb(0xFF, 0x14, 0x1F, 0x17),
            Color.FromArgb(0x1A, 0x0A, 0x1A, 0x12),
            Color.FromArgb(0xFF, 0xD8, 0x6B, 0x6B),
            Color.FromArgb(0xC8, 0xE6, 0xF2, 0xB6),
            Color.FromArgb(0x66, 0x9C, 0xC9, 0x6A),
            Color.FromArgb(0xFF, 0x3F, 0x7A, 0x4F)),
        new ThemePalette(
            Sunset,
            "Sunset",
            "Warm cards, ink browned, an orange bar.",
            Color.FromArgb(0xFF, 0x14, 0x0A, 0x0C),
            Color.FromArgb(0xFF, 0xE7, 0xA8, 0x81),
            Color.FromArgb(0xFF, 0xD9, 0xA2, 0xB4),
            Color.FromArgb(0xFF, 0xEF, 0xC9, 0x8A),
            Color.FromArgb(0xFF, 0xC1, 0xA7, 0xD6),
            Color.FromArgb(0xF2, 0x2A, 0x14, 0x18),
            Color.FromArgb(0xFF, 0xFF, 0xF2, 0xEE),
            Color.FromArgb(0xFF, 0x24, 0x14, 0x16),
            Color.FromArgb(0xFF, 0x4A, 0x2A, 0x2C),
            Color.FromArgb(0xE6, 0x30, 0x18, 0x1A),
            Color.FromArgb(0xFF, 0x1E, 0x10, 0x12),
            Color.FromArgb(0x1A, 0x20, 0x08, 0x0A),
            Color.FromArgb(0xFF, 0xD9, 0x5A, 0x4E),
            Color.FromArgb(0xFF, 0xF3, 0xB4, 0x7E),
            Color.FromArgb(0xFF, 0xF6, 0x57, 0x2D),
            Color.FromArgb(0xFF, 0x9A, 0x3B, 0x33)),
        new ThemePalette(
            Midnight,
            "Midnight",
            "Dark cards and light ink, for a dim room.",
            Color.FromArgb(0xFF, 0x04, 0x07, 0x0A),
            Color.FromArgb(0xFF, 0x24, 0x30, 0x39),
            Color.FromArgb(0xFF, 0x2C, 0x2A, 0x3C),
            Color.FromArgb(0xFF, 0x37, 0x33, 0x2A),
            Color.FromArgb(0xFF, 0x23, 0x34, 0x3F),
            Color.FromArgb(0xF2, 0xEE, 0xF2, 0xEC),
            Color.FromArgb(0xF2, 0xEE, 0xF2, 0xEC),
            Color.FromArgb(0xFF, 0x12, 0x17, 0x1C),
            Color.FromArgb(0xFF, 0x2A, 0x32, 0x3C),
            Color.FromArgb(0xE6, 0xD8, 0xE2, 0xEA),
            Color.FromArgb(0xFF, 0xF2, 0xF6, 0xFA),
            Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF),
            Color.FromArgb(0xFF, 0xFF, 0x8C, 0x8C),
            Color.FromArgb(0xFF, 0x7F, 0xD3, 0xFF),
            Color.FromArgb(0xFF, 0x4A, 0x7B, 0xD0),
            Color.FromArgb(0xFF, 0x9C, 0xC9, 0xA4))
    };

    public static ThemePalette? Find(string? id) =>
        Options.FirstOrDefault(option => string.Equals(option.Id, id, StringComparison.OrdinalIgnoreCase));

    public static string Normalize(string? id) => ThemeIds.Normalize(id);

    public static string NameOf(string? id) => Find(id)?.Name ?? Options[0].Name;

    /// <summary>
    /// The single repaint path. Mutates every themed brush in place from one <see cref="Appearance"/>,
    /// so the workspace, the settings window, the preview inside it and anything opened later all
    /// agree. Unknown ids fall back to the shipping look so a hand-edited settings file can never
    /// leave the app half-themed.
    /// </summary>
    public static void Apply(Appearance appearance)
    {
        var palette = Find(appearance.Theme) ?? Options[0];
        var liquid = appearance.IsLiquid;
        var clarity = appearance.ClarityFraction;

        // Glass is the one palette shown with opaque pastel card bodies even in Liquid mode. The
        // reference look pairs those four tints with dark ink; a dark veil behind 20-30% tint
        // would turn them into different, much darker colours. The liquid backdrop, specular rim
        // and pointer catchlights stay on, so the cards still read as glass rather than flat paper.
        var pastelLiquid = liquid && string.Equals(palette.Id, ThemeIds.Glass, StringComparison.Ordinal);
        var ink = pastelLiquid ? palette.Ink : liquid ? palette.GlassInk : palette.Ink;
        var (tintAlpha, veil) = GlassOptic.LiquidFill(clarity);

        Set("GungunShellBrush", palette.Shell);
        Set("GungunShellTextBrush", Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF));
        Set("GungunShellTextMutedBrush", Color.FromArgb(0x7A, 0xFF, 0xFF, 0xFF));
        Set("GungunHoverBrush", Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF));

        // The veil is what keeps light ink legible over a bright wallpaper: liquid glass is a
        // frosted pane over the veil, and the optic model caps both ends so contrast never drops.
        Set("GungunShellVeilBrush", Color.FromArgb(liquid ? AlphaOf(veil) : (byte)0x00, 0x00, 0x00, 0x00));

        SetCard("GungunMintCardBrush", palette.Mint, appearance, tintAlpha, pastelLiquid);
        SetCard("GungunLilacCardBrush", palette.Lilac, appearance, tintAlpha, pastelLiquid);
        SetCard("GungunButterCardBrush", palette.Butter, appearance, tintAlpha, pastelLiquid);
        SetCard("GungunSkyCardBrush", palette.Sky, appearance, tintAlpha, pastelLiquid);

        Set("GungunInkBrush", ink);

        // Secondary ink is derived, not fixed: the dimmest colour that still clears AA on the
        // lightest card of this palette. A hard 54% alpha would be 3:1 on Warm Sand and invisible
        // on Graphite.
        var inkRgb = pastelLiquid ? ToRgb(ink) : liquid ? GlassOptic.GlassInk : ToRgb(ink);
        var muted = GlassOptic.MutedFor(inkRgb, WorstCard(palette, liquid, clarity, inkRgb));
        Set("GungunInkMutedBrush", ToColor(muted, 0xFF));
        Set("GungunInkFaintBrush", WithAlpha(ink, 0x59));

        // A text field that takes focus must keep the card's ink, not the shell's: on a dark card
        // the stock focus foreground would paint near-black text on near-black.
        Set("TextControlForegroundFocused", ink);
        Set("TextControlForegroundPointerOver", ink);

        Set("GungunRowBrush", Color.FromArgb(0x8C, 0xFF, 0xFF, 0xFF));
        Set("GungunRowStrokeBrush", Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
        Set("GungunChipBrush", Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF));
        Set("GungunChipActiveBrush", Color.FromArgb(0xE6, 0xFF, 0xFF, 0xFF));

        Set("GungunTabTrackBrush", palette.Track);
        SetRaised("GungunTabActiveBrush", palette.Active, appearance.Outlines);

        Set("GungunChartBarBrush", pastelLiquid ? palette.Mint : palette.ChartBar);
        Set("GungunChartCompletedBrush", pastelLiquid ? palette.Sky : palette.ChartDone);
        Set("GungunChartPlannedBrush", WithAlpha(ink, 0x33));
        Set("GungunChartGridBrush", pastelLiquid ? WithAlpha(ink, 0x24) : palette.Grid);

        Set("GungunPillTrackBrush", Color.FromArgb(0x26, 0x00, 0x00, 0x00));
        Set("GungunDangerBrush", palette.Danger);
        Set("GungunDeepGreenBrush", palette.DeepGreen);
        Set("GungunDeepGreenSoftBrush", WithAlpha(palette.DeepGreen, 0x2E));
        Set("GungunTransparentBrush", Color.FromArgb(0x00, 0x00, 0x00, 0x00));

        if (Lookup("GungunBrandBrush") is LinearGradientBrush brand && brand.GradientStops.Count >= 2)
        {
            brand.GradientStops[0].Color = palette.BrandA;
            brand.GradientStops[1].Color = palette.BrandB;
        }

        // The blur behind the shell is a platform brush; it takes the same appearance values so
        // switching to solid paper turns it into the opaque shell in one place.
        if (Lookup("GungunGlassBackdropBrush") is LiquidGlassBrush backdrop)
        {
            backdrop.FallbackColor = palette.Shell;
            backdrop.Clarity = clarity;
            backdrop.Enabled = liquid;
        }
    }

    /// <summary>
    /// The card secondary ink has to survive: the one closest to the ink in luminance. That is the
    /// lightest card for light ink (Graphite and Midnight) and the darkest one for dark ink (Glass,
    /// Meadow, Sunset). Taking "the lightest" for every palette dimmed the secondary ink to 3.2:1 on
    /// the darkest glass card - below AA - while the light card it was measured against looked fine.
    /// </summary>
    private static Rgb WorstCard(ThemePalette palette, bool liquid, double clarity, Rgb ink)
    {
        var worst = Rgb.Black;
        var worstContrast = double.MaxValue;

        foreach (var color in new[] { palette.Mint, palette.Lilac, palette.Butter, palette.Sky })
        {
            var tint = ToRgb(color);
            var card = liquid ? GlassOptic.CardOver(Rgb.White, tint, clarity) : tint;
            var contrast = GlassOptic.Contrast(ink, card);
            if (contrast < worstContrast)
            {
                worstContrast = contrast;
                worst = card;
            }
        }

        return worst;
    }

    private static Rgb ToRgb(Color color) => Rgb.FromBytes(color.R, color.G, color.B);

    private static Color ToColor(Rgb color, byte alpha) =>
        Color.FromArgb(alpha, Channel(color.R), Channel(color.G), Channel(color.B));

    private static byte Channel(double value) => (byte)Math.Clamp(Math.Round(value * 255.0), 0, 255);

    private static void SetCard(string key, Color body, Appearance appearance, double tintAlpha, bool opaque = false)
    {
        if (Lookup(key) is not LinearGradientBrush gradient || gradient.GradientStops.Count < 4)
        {
            return;
        }

        var liquid = appearance.IsLiquid;
        var fill = liquid && !opaque ? WithAlpha(body, AlphaOf(tintAlpha)) : body;

        // Top catchlight, body, body, bottom bounce. The 1px specular line lives in the first
        // stop; Glass outlines off leaves only a whisper of it.
        gradient.GradientStops[0].Color = Color.FromArgb(
            appearance.Outlines ? (byte)(liquid ? 0x5C : 0x3D) : (byte)0x14,
            0xFF, 0xFF, 0xFF);
        gradient.GradientStops[1].Color = fill;
        gradient.GradientStops[2].Color = fill;
        gradient.GradientStops[3].Color = Color.FromArgb(liquid ? (byte)0x12 : (byte)0x1F, 0xFF, 0xFF, 0xFF);
    }

    /// <summary>The raised thumb of the tab switcher: stronger top shine, glass body underneath.</summary>
    private static void SetRaised(string key, Color body, bool outlines)
    {
        if (Lookup(key) is not LinearGradientBrush gradient || gradient.GradientStops.Count < 3)
        {
            return;
        }

        gradient.GradientStops[0].Color = Color.FromArgb(outlines ? (byte)0xA6 : (byte)0x40, 0xFF, 0xFF, 0xFF);
        gradient.GradientStops[1].Color = body;
        gradient.GradientStops[2].Color = WithAlpha(body, 0x59);
    }

    private static byte AlphaOf(double value) => (byte)Math.Clamp(Math.Round(value * 255.0), 0, 255);

    private static Color WithAlpha(Color color, byte alpha) => Color.FromArgb(alpha, color.R, color.G, color.B);

    private static void Set(string key, Color color)
    {
        if (Lookup(key) is SolidColorBrush brush)
        {
            brush.Color = color;
        }
    }

    /// <summary>
    /// The shell's backdrop brush, or null when the theme has not been loaded. Exposed so the window
    /// can hold the brush live only while it has something on screen (see LiquidGlassBrush.Live).
    /// </summary>
    internal static LiquidGlassBrush? Backdrop => Lookup("GungunGlassBackdropBrush") as LiquidGlassBrush;

    /// <summary>
    /// Finds a resource in the app's dictionary, merged dictionaries included - StaticResource in
    /// XAML resolves to those same brush instances, so changing one changes every user of it.
    /// </summary>
    private static object? Lookup(string key)
    {
        if (Application.Current is null)
        {
            return null;
        }

        return Lookup(Application.Current.Resources, key);
    }

    private static object? Lookup(ResourceDictionary dictionary, string key)
    {
        if (dictionary.TryGetValue(key, out var direct))
        {
            return direct;
        }

        foreach (var merged in dictionary.MergedDictionaries)
        {
            var found = Lookup(merged, key);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }
}
