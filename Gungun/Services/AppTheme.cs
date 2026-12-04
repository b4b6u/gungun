using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Gungun.Settings;

namespace Gungun.Services;

/// <summary>
/// Pushes a <see cref="ThemePalette"/> onto the brush instances the XAML already references. Every
/// window that is open - and every window opened later - repaints without being rebuilt.
/// </summary>
/// <remarks>
/// The palette itself lives in <see cref="ThemeCatalog"/> and is free of WinUI types, so the
/// contrast maths is unit tested. This class is only the adapter: palette token in, brush colour
/// out, plus the one knob the user controls live (card transparency).
/// </remarks>
public static class AppTheme
{
    public const string Paper = ThemeIds.Paper;
    public const string Meadow = ThemeIds.Meadow;
    public const string Sunset = ThemeIds.Sunset;
    public const string Midnight = ThemeIds.Midnight;
    public const string Obsidian = ThemeIds.Obsidian;
    public const string Fjord = ThemeIds.Fjord;
    public const string Ember = ThemeIds.Ember;
    public const string Orchid = ThemeIds.Orchid;
    public const string Graphite = ThemeIds.Graphite;
    public const string Aurora = ThemeIds.Aurora;
    public const string Default = ThemeIds.Default;

    public static IReadOnlyList<ThemePalette> Options => ThemeCatalog.All;

    /// <summary>
    /// Alpha every card brush is painted with. Cards are the one surface the user can make
    /// see-through on their own, independently of the window: 255 is solid.
    /// </summary>
    internal static byte CardAlpha { get; set; } = 0xFF;

    /// <summary>
    /// The palette id currently painted. Tracked so a caller can tell "same palette, new card
    /// alpha" apart from "nothing to do" without repainting twice.
    /// </summary>
    internal static string? Applied { get; private set; }

    public static ThemePalette? Find(string? id) => ThemeCatalog.Find(id);

    public static string Normalize(string? id) => ThemeIds.Normalize(id);

    /// <summary>
    /// Whether the palette is being painted for the light appearance.
    /// </summary>
    /// <remarks>
    /// The palettes describe a dark shell: their ink is light, their washes are white at low alpha.
    /// Painting them onto a white window produces white text on white, which is why the light theme
    /// used to look like nothing happened. The light flag flips those roles rather than shipping ten
    /// more palettes - the hue stays the user's accent, only the ink and the washes change side.
    /// </remarks>
    internal static bool IsLight { get; private set; }

    public static string NameOf(string? id) => Find(id)?.Name ?? "Paper";

    /// <summary>
    /// Repaints every themed brush in place. Unknown ids fall back to Paper so a hand-edited
    /// settings file can never leave the app half-themed.
    /// </summary>
    public static void Apply(string? id) => Apply(id, light: false);

    /// <summary>Repaints every themed brush in place, for the requested appearance.</summary>
    public static void Apply(string? id, bool light)
    {
        var palette = Find(id) ?? ThemeCatalog.All[0];
        Applied = palette.Id;
        IsLight = light;

        Set("GungunShellBrush", palette.Shell);
        Set("GungunShellTextBrush", palette.ShellText);
        Set("GungunShellTextMutedBrush", palette.ShellTextMuted);
        Set("GungunHoverBrush", palette.ShellHover);

        // Button states on the shell. Every shell button paints itself from these, so a palette
        // cannot ship a hover wash or a disabled glyph that sinks into the notch.
        Set("GungunShellPressedBrush", palette.ShellPressed);
        Set("GungunShellBorderBrush", palette.ShellBorder);
        Set("GungunShellDisabledBrush", palette.ShellDisabled);

        // A card's clear end is frost, not a vanished fill: the brush carries the fill and the veil
        // folded into one alpha, so a card stays one brush while the desktop comes through it. The
        // frost sits on the lettering's side - white under dark ink, black under light ink - which
        // is what keeps a deep palette's pale text from washing out over a bright desktop.
        var veil = AppearanceComposition.CardVeilColor(palette);
        Set("GungunMintCardBrush", AppearanceComposition.CardPaint(palette.Mint, CardAlpha, veil));
        Set("GungunLilacCardBrush", AppearanceComposition.CardPaint(palette.Lilac, CardAlpha, veil));
        Set("GungunButterCardBrush", AppearanceComposition.CardPaint(palette.Butter, CardAlpha, veil));
        Set("GungunSkyCardBrush", AppearanceComposition.CardPaint(palette.Sky, CardAlpha, veil));

        Set("GungunInkBrush", palette.Ink);
        Set("GungunInkMutedBrush", palette.InkMuted);
        Set("GungunInkFaintBrush", palette.InkFaint);

        Set("GungunRowBrush", palette.Row);
        Set("GungunRowStrokeBrush", palette.RowStroke);
        Set("GungunChipBrush", palette.Chip);
        Set("GungunChipHoverBrush", palette.ChipHover);
        Set("GungunChipPressedBrush", palette.ChipPressed);
        Set("GungunChipActiveBrush", palette.ChipStrong);
        Set("GungunChipStrongTextBrush", palette.ChipStrongText);

        Set("GungunTabTrackBrush", palette.Track);
        Set("GungunTabActiveBrush", palette.Active);
        Set("GungunTabActiveTextBrush", palette.ShellText);
        Set("GungunTabInactiveTextBrush", palette.ShellTextMuted);
        Set("GungunPillTrackBrush", palette.PillTrack);

        Set("GungunChartBarBrush", palette.ChartBar);
        Set("GungunChartCompletedBrush", palette.ChartDone);
        Set("GungunChartPlannedBrush", palette.ChartPlanned);
        Set("GungunChartGridBrush", palette.Grid);

        Set("GungunDangerBrush", palette.Danger);
        Set("GungunDeepGreenBrush", palette.DeepGreen);
        Set("GungunDeepGreenSoftBrush", palette.DeepGreenSoft);
        Set("GungunSelectionBrush", palette.Selection);

        // Switch chrome: the "on" track has to stay distinguishable from the row it sits on and
        // still hold a light knob, which a fixed dark track could not do on the deep palettes.
        Set("ToggleSwitchFillOn", palette.ToggleTrack);
        Set("ToggleSwitchFillOnPointerOver", palette.ToggleTrack.Lerp(ThemeColor.White, 0.08));
        Set("ToggleSwitchFillOnPressed", palette.ToggleTrack.Lerp(ThemeColor.Black, 0.08));
        Set("ToggleSwitchStrokeOn", palette.ToggleTrack);
        Set("ToggleSwitchStrokeOnPointerOver", palette.ToggleTrack.Lerp(ThemeColor.White, 0.08));
        Set("ToggleSwitchKnobFillOn", palette.ToggleKnob);
        Set("GungunTransparentBrush", ThemeColor.Argb(0x00000000));

        // Text fields inherit the palette too: their default chrome paints a dark slab on focus,
        // which is what used to happen to dictation on a pastel card.
        Set("TextControlForegroundFocused", palette.Ink);
        Set("TextControlForegroundPointerOver", palette.Ink);

        if (Lookup("GungunBrandBrush") is LinearGradientBrush brand && brand.GradientStops.Count >= 2)
        {
            brand.GradientStops[0].Color = palette.BrandA.ToColor();
            brand.GradientStops[1].Color = palette.BrandB.ToColor();
        }

        // The board's columns follow the same fill alpha the cards do, so "card transparency off"
        // means the week board is solid too - it used to keep its own fixed 8 % wash whatever the
        // setting said, which is how a chat window behind the shell wrote through the board.
        Set(
            "GungunWeekColumnBrush",
            AppearanceComposition.CardPaint(
                light ? LightColumn : DarkColumn,
                CardAlpha,
                light ? ThemeColor.White : ThemeColor.Black));
        Set("GungunBoardScrimBrush", light ? LightScrim : DarkScrim);
        Set("GungunBoardHeaderBrush", light ? LightHeader : DarkHeader);

        if (light)
        {
            ApplyLightRoles(palette);
        }
    }

    // ---- light appearance ---------------------------------------------------------------------
    //
    // Measured against the light shell (#F2F2F5 once the tint lands): shell ink 16.9:1, muted 5.4:1,
    // borders visible but quiet, washes dark-on-light instead of white-on-dark.
    private static readonly ThemeColor LightShellInk = ThemeColor.Rgb(0x14161A);
    private static readonly ThemeColor LightShellMuted = ThemeColor.Rgb(0x5C5C61);
    private static readonly ThemeColor LightHover = ThemeColor.Argb(0x14000000);
    private static readonly ThemeColor LightPressed = ThemeColor.Argb(0x1F000000);
    private static readonly ThemeColor LightBorder = ThemeColor.Argb(0x33000000);
    private static readonly ThemeColor LightRow = ThemeColor.Argb(0x8CFFFFFF);
    private static readonly ThemeColor LightRowStroke = ThemeColor.Argb(0x1A000000);
    private static readonly ThemeColor LightChip = ThemeColor.Argb(0x12000000);
    private static readonly ThemeColor LightChipHover = ThemeColor.Argb(0x1F000000);
    private static readonly ThemeColor LightChipPressed = ThemeColor.Argb(0x2B000000);
    private static readonly ThemeColor LightTrack = ThemeColor.Rgb(0xE8E8EE);
    private static readonly ThemeColor LightActive = ThemeColor.Rgb(0xFFFFFF);
    private static readonly ThemeColor LightGrid = ThemeColor.Argb(0x1A000000);
    private static readonly ThemeColor LightColumn = ThemeColor.Rgb(0xFAFAFC);
    private static readonly ThemeColor LightScrim = ThemeColor.Argb(0x59FFFFFF);
    private static readonly ThemeColor LightHeader = ThemeColor.Argb(0xD9FFFFFF);

    private static readonly ThemeColor DarkColumn = ThemeColor.Rgb(0x0C0D0F);
    private static readonly ThemeColor DarkScrim = ThemeColor.Argb(0x80050507);
    private static readonly ThemeColor DarkHeader = ThemeColor.Argb(0xB80B0B0C);

    /// <summary>
    /// Flips the roles that assume a dark surface. The accent hues are untouched: the person picked
    /// them, and a green chart on a white shell is the same green.
    /// </summary>
    private static void ApplyLightRoles(ThemePalette palette)
    {
        Set("GungunShellTextBrush", LightShellInk);
        Set("GungunShellTextMutedBrush", LightShellMuted);
        Set("GungunHoverBrush", LightHover);
        Set("GungunShellPressedBrush", LightPressed);
        Set("GungunShellBorderBrush", LightBorder);
        Set("GungunShellDisabledBrush", LightShellMuted);

        Set("GungunRowBrush", LightRow);
        Set("GungunRowStrokeBrush", LightRowStroke);
        Set("GungunChipBrush", LightChip);
        Set("GungunChipHoverBrush", LightChipHover);
        Set("GungunChipPressedBrush", LightChipPressed);
        Set("GungunChipStrongTextBrush", LightShellInk);

        Set("GungunTabTrackBrush", LightTrack);
        Set("GungunTabActiveBrush", LightActive);
        Set("GungunTabActiveTextBrush", LightShellInk);
        Set("GungunTabInactiveTextBrush", LightShellMuted);
        Set("GungunPillTrackBrush", LightTrack);

        Set("GungunChartGridBrush", LightGrid);

        // The accent's own "strong" fill carries light text on a dark palette; on white it has to
        // carry dark text, and the fill is the accent at full strength either way.
        Set("GungunSelectionBrush", palette.Selection);

        if (Lookup("ToggleSwitchKnobFillOn") is SolidColorBrush knob)
        {
            // A white knob on a light track disappears; the palette's knob colour is what the switch
            // is designed around, so it stays and only the off-state chrome is left alone.
            knob.Color = ThemeColor.White.ToColor();
        }
    }

    private static void Set(string key, ThemeColor color)
    {
        if (Lookup(key) is SolidColorBrush brush)
        {
            brush.Color = color.ToColor();
        }
    }

    /// <summary>
    /// Finds a resource in the app's dictionary, merged dictionaries included — StaticResource in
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
