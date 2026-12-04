using System.Runtime.InteropServices;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Gungun.Services.Fonts;
using Gungun.Settings;
using Windows.System.Power;
using Windows.UI;
using Windows.UI.ViewManagement;

namespace Gungun.Services;

/// <summary>
/// Turns the appearance settings into pixels: the shell tint, the element theme, the card fills
/// and the app's font family.
/// </summary>
/// <remarks>
/// The glass is two settings deep: <see cref="TintColor"/> paints the accent tint with the clarity
/// setting as its alpha, and <see cref="CardAlpha"/> gives the text-bearing surfaces their own. Both
/// are surface alpha over the window's acrylic backdrop, which is what lets the desktop through -
/// the window itself is never faded, so text, logos and buttons stay opaque at any clarity.
/// </remarks>
public static class AppearanceService
{
    /// <summary>The typeface every style falls back to when no imported font is in use.</summary>
    public const string SystemFontFamily = "Segoe UI Variable Text";

    /// <summary>Raised after any appearance setting lands, so open windows can restyle themselves.</summary>
    public static event EventHandler? Changed;

    private static readonly List<WeakReference<FrameworkElement>> Roots = new();

    public static IReadOnlyList<string> AccentOrder => AppearanceIds.Accents;

    public static string AccentName(string id, string? customHex = null) =>
        AppearanceIds.IsCustomAccent(id) && AppearanceAccents.Parse(customHex) is { } custom
            ? $"Custom {AppearanceAccents.ToHex(custom)}"
            : AppearanceAccents.NameOf(id);

    public static Color AccentColor(WorkspaceSettings settings) =>
        AppearanceAccents.Resolve(settings.Accent, settings.AccentCustom).ToColor();

    public static Color AccentColor(string id) => AppearanceAccents.ColorOf(id).ToColor();

    /// <summary>
    /// The clearest the glass slider goes, as a percentage of see-through. The number lives with the
    /// composition maths so the settings file clamp, the slider and the tint ramp all read it from one
    /// place.
    /// </summary>
    public const int MaxClarity = AppearanceComposition.MaxClarity;

    /// <summary>0 (fully tinted) to 1 (as clear as the slider goes).</summary>
    public static double Clarity(WorkspaceSettings settings) =>
        Math.Clamp(settings.GlassClarity, 0, MaxClarity) / 100.0;

    /// <summary>
    /// The shell colour: the accent pulled most of the way to black so picking Sage still reads as
    /// the notch rather than a green bar, with clarity spent on this fill's alpha.
    /// </summary>
    /// <remarks>
    /// Fading the window itself is what washed the shell out: a constant window alpha multiplies
    /// every pixel, so lettering, logos and buttons faded along with the glass. The window instead
    /// carries an acrylic backdrop, which composites the desktop behind the XAML, and this tint
    /// sits on top of it. Only surfaces are translucent; the content drawn over them is opaque.
    ///
    /// The alpha is the clarity ramp and nothing else. It used to be floored at the point where the
    /// shell's own lettering would fail WCAG 2.1 over a white desktop, which meant the slider stopped
    /// at 78 % tinted and said so; the ceiling now lives at the other end instead - see
    /// <see cref="MaxClarity"/> - so a clear shell is the desktop showing through without ever losing
    /// the last of its tint.
    /// </remarks>
    /// <summary>
    /// Whether these settings ask for the light appearance, following the system when they say
    /// "system" so the shell agrees with the settings window instead of disagreeing with it.
    /// </summary>
    public static bool IsLightAppearance(WorkspaceSettings settings) => settings.AppTheme switch
    {
        AppearanceIds.Light => true,
        AppearanceIds.Dark => false,
        _ => SystemAppearanceService.IsLightTheme,
    };

    public static Color TintColor(WorkspaceSettings settings)
    {
        // Windows can ask for no see-through at all; that outranks the slider, because the person
        // who flipped it did so about the whole desktop, not about one app's preferences.
        if (SystemAppearanceService.Current.ForceOpaque)
        {
            var opaque = AppearanceAccents.ShellPaint(settings.AppStyle, settings.Accent, settings.AccentCustom);
            return opaque.WithAlpha(0xFF).ToColor();
        }

        var palette = ThemeCatalog.Find(settings.Theme) ?? ThemeCatalog.All[0];
        var paint = AppearanceComposition.ShellPaintFloor(
            AppearanceAccents.ShellPaint(settings.AppStyle, settings.Accent, settings.AccentCustom),
            palette);

        if (IsLightAppearance(settings))
        {
            // The same accent, flipped to the light side of the palette: the shell becomes a tint of
            // white pulled 12 % towards the user's colour rather than a near-black slab. The alpha
            // floor is raised because dark ink on a clear white fill loses contrast faster than
            // light ink on a clear dark fill does.
            var lightPaint = ThemeColor.White
                .Lerp(paint.Opaque(), 0.12)
                .WithAlpha(Math.Max(ShellAlpha(settings), LightShellAlpha));
            return lightPaint.ToColor();
        }

        return paint.WithAlpha(ShellAlpha(settings)).ToColor();
    }

    /// <summary>
    /// The least opaque the light shell is allowed to paint. A dark shell can go quite clear and keep
    /// its light ink; a white one with dark ink starts failing 4.5:1 well before that.
    /// </summary>
    private const byte LightShellAlpha = 0xF2;

    /// <summary>The tint alpha for these settings: the clarity ramp, straight through.</summary>
    public static byte ShellAlpha(WorkspaceSettings settings) =>
        AppearanceComposition.ShellTintAlpha((int)Math.Round(Clarity(settings) * 100));


    /// <summary>
    /// How much of the desktop the card fills let through, 0 being an unfinished surface and 100
    /// being as clear as the fill goes. Content inside a card (text, the checkbox, the row buttons)
    /// is drawn over the fill and is never part of this alpha.
    /// </summary>
    /// <remarks>
    /// The slider spends its whole range, and the range is real: a card that merely thinned its own
    /// fill could never be clearer than the point where its dark ink still read over a black desktop,
    /// which is about 99 % - a slider that looked broken because it was. What moves instead is the
    /// frost under the fill (see <see cref="AppearanceComposition.CardVeil"/>): the desktop comes
    /// through, tinted and softened, and the lettering keeps the surface it needs.
    /// </remarks>
    public static byte CardAlpha(WorkspaceSettings settings)
    {
        if (SystemAppearanceService.Current.ForceOpaque)
        {
            return 0xFF;
        }

        if (!settings.CardGlass || settings.AppStyle == AppearanceIds.Solid)
        {
            return 0xFF;
        }

        return AppearanceComposition.CardClearAlpha(settings.CardClarity);
    }

    /// <summary>Whether the shell may animate, given both the user's wish and Windows' answer.</summary>
    public static bool AnimationsAllowed(WorkspaceSettings settings) =>
        SystemAppearanceService.Current.AnimationsAllowed(settings.HeroAnimations);

    /// <summary>Whether the decorative 1 px edge is drawn: only the glass finish has one.</summary>
    public static bool ShowEdges(WorkspaceSettings settings) =>
        settings.GlassOutlines && settings.AppStyle == AppearanceIds.Glass;

    /// <summary>Whether the liquid glass rim and sheen are drawn.</summary>
    public static bool ShowLiquid(WorkspaceSettings settings) =>
        settings.AppStyle == AppearanceIds.Liquid;

    /// <summary>
    /// How much the shell's hairline is strengthened as the tint goes. The rim is what says where the
    /// notch is; while the glass is tinted it is a decorative 13 %, and at the clear end it is the only
    /// shape cue left, so it is drawn up to three times as strong.
    /// </summary>
    public static double EdgeBoost(WorkspaceSettings settings)
    {
        var over = Math.Clamp((Clarity(settings) - 0.6) / ((MaxClarity / 100.0) - 0.6), 0, 1);
        return 1 + (over * 2.0);
    }

    /// <summary>
    /// The same answer as <see cref="ShowLiquid"/>, for windows that have no settings of their own -
    /// the shelf strip and the level pill are two - and ask it again each time they appear.
    /// </summary>
    public static bool LiquidActive { get; private set; }

    /// <summary>The appearance most recently applied, so a window opened later can match it.</summary>
    private static ElementTheme RequestedTheme { get; set; } = ElementTheme.Default;

    /// <summary>Remembers a root so a theme change can reach every open window.</summary>
    public static void Register(FrameworkElement root)
    {
        Roots.RemoveAll(reference => !reference.TryGetTarget(out _));
        Roots.Add(new WeakReference<FrameworkElement>(root));

        // A window that opens after the last Apply would otherwise sit on ElementTheme.Default -
        // that is the settings window, which is created on demand and used to open light-on-dark.
        root.RequestedTheme = RequestedTheme;
    }

    /// <summary>Applies everything the settings describe. Called on each edit and once at startup.</summary>
    public static void Apply(WorkspaceSettings settings)
    {
        ApplyTheme(settings);

        // Cards first: repainting them re-applies the whole palette, which paints the shell with
        // the palette's own colour. The tint has to land afterwards or clarity is lost.
        ApplyCardGlass(settings);
        ApplyGlass(settings);
        LiquidActive = ShowLiquid(settings);
        Changed?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>
    /// Switches light/dark for this app only. <c>Application.RequestedTheme</c> cannot change after
    /// launch, so the theme is pushed onto each window's root element instead - that is what the
    /// XAML framework actually re-evaluates.
    /// </summary>
    public static void ApplyTheme(WorkspaceSettings settings)
    {
        var theme = settings.AppTheme switch
        {
            AppearanceIds.Light => ElementTheme.Light,
            AppearanceIds.Dark => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };

        RequestedTheme = theme;

        // The settings window is painted from one shared set of instances, so its palette is written
        // here rather than swapped: code-built rows cannot re-resolve a brush after they are built.
        ThemeBrushes.PaintSettings(IsLightAppearance(settings));

        foreach (var reference in Roots)
        {
            if (reference.TryGetTarget(out var root))
            {
                root.RequestedTheme = theme;
            }
        }
    }

    /// <summary>
    /// Repaints the card brushes at the current card transparency. The palette owns those brushes,
    /// so the palette is re-applied rather than poked at key by key - every tab, and every other
    /// window that borrows a card brush, picks the new fill up at once.
    /// </summary>
    public static void ApplyCardGlass(WorkspaceSettings settings)
    {
        // The floor moves with the palette - a deep theme needs a more opaque fill than a pastel
        // one - so a theme switch has to re-solve the alpha as well as repaint the brushes.
        var alpha = CardAlpha(settings);
        var theme = ThemeIds.Normalize(settings.Theme);

        // The appearance is part of the key: the same palette painted light is a different set of
        // brush colours, so a light/dark switch has to repaint even when the palette did not move.
        var light = IsLightAppearance(settings);

        if (AppTheme.CardAlpha == alpha
            && AppTheme.IsLight == light
            && string.Equals(AppTheme.Applied, theme, StringComparison.Ordinal))
        {
            return;
        }

        AppTheme.CardAlpha = alpha;
        AppTheme.Apply(theme, light);
    }

    /// <summary>
    /// Mutates the brush every window already references, so the tint changes everywhere at once
    /// without rebuilding a single visual.
    /// </summary>
    public static void ApplyGlass(WorkspaceSettings settings)
    {
        if (Application.Current.Resources["GungunShellBrush"] is SolidColorBrush shell)
        {
            shell.Color = TintColor(settings);
        }
    }

    /// <summary>
    /// Resolves the app's typeface once, before the first window loads its styles: the imported
    /// font if one is configured, otherwise Segoe UI Variable. This has to run at startup because
    /// the styles resolve the family when they are parsed, not on every paint.
    /// </summary>
    public static void ApplyStartupFont(WorkspaceSettings settings)
    {
        var family = SystemFontFamily;

        if (!settings.UseSystemFont && !string.IsNullOrWhiteSpace(settings.CustomFontPath))
        {
            var imported = CustomFont.TryLoad(settings.CustomFontPath);
            if (imported is not null)
            {
                family = imported;
            }
            else
            {
                // Never dress the fallback up as success: the log says which face is on screen,
                // and the settings page reads the same name back to the user.
                AppLogger.Log($"The imported font '{Path.GetFileName(settings.CustomFontPath)}' could not be used; the app is wearing {SystemFontFamily}.");
            }
        }

        if (Application.Current.Resources.ContainsKey("GungunUiFontFamily"))
        {
            Application.Current.Resources["GungunUiFontFamily"] = new FontFamily(family);
        }
        else
        {
            Application.Current.Resources.Add("GungunUiFontFamily", new FontFamily(family));
        }

        // One line that says which face actually won, so "the import did nothing" is answerable
        // from the log instead of by guessing at pixels.
        AppLogger.Log($"Typeface: {family} (imported: {family != SystemFontFamily}).");
    }

    /// <summary>
    /// The family name inside a font file, without registering it. Used to reject an import the app
    /// cannot address and to show the user the name the font calls itself.
    /// </summary>
    internal static string? ReadFontFamily(string? path)
    {
        try
        {
            return path is { Length: > 0 } && File.Exists(path)
                ? TrueTypeNameReader.ReadFamilyName(File.ReadAllBytes(path))
                : null;
        }
        catch (Exception ex)
        {
            AppLogger.Log("The font file could not be read", ex);
            return null;
        }
    }

    /// <summary>
    /// Private font registration. Loose .ttf/.otf files are not addressable by URI in this
    /// unpackaged app, so the file is registered with GDI before a FontFamily can find it by name.
    /// </summary>
    /// <remarks>
    /// Registration only registers: the family name comes from the file's own name table. If either
    /// half fails this answers null and the caller keeps the system font, rather than handing XAML a
    /// name it cannot resolve - which would quietly render Segoe UI under an imported label.
    /// </remarks>
    private static class CustomFont
    {
        private const uint Private = 0x10;

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode, EntryPoint = "AddFontResourceExW")]
        private static extern int AddFontResourceEx(string file, uint flags, IntPtr reserved);

        /// <summary>Registers the file and answers the family name, or null if either step fails.</summary>
        internal static string? TryLoad(string path)
        {
            try
            {
                var family = ReadFontFamily(path);
                if (family is null)
                {
                    AppLogger.Log($"The font '{Path.GetFileName(path)}' has no readable family name.");
                    return null;
                }

                if (AddFontResourceEx(path, Private, IntPtr.Zero) == 0)
                {
                    AppLogger.Log($"The font '{family}' could not be registered for this process.");
                    return null;
                }

                return family;
            }
            catch (Exception ex)
            {
                AppLogger.Log("The imported font could not be registered", ex);
                return null;
            }
        }
    }
}
