using System;
using System.Collections.Generic;
using System.Linq;

namespace Gungun.Settings;

/// <summary>
/// One resolved look for the whole app. Every colour that carries text is derived here, from the
/// surfaces it will actually sit on, so no palette can ship unreadable lettering.
/// </summary>
/// <param name="Shell">The notch itself.</param>
/// <param name="ShellText">Wordmark, tabs and icons on the shell.</param>
/// <param name="ShellTextMuted">Secondary shell labels, still at body-text contrast.</param>
/// <param name="ShellHover">Hover wash over a shell button.</param>
/// <param name="ShellPressed">The same wash, stronger, while a shell button is held down.</param>
/// <param name="ShellBorder">The hairline a shell button grows on hover and press, so its hit target
/// is visible on every palette, including the ones whose hover wash nearly vanishes into the shell.</param>
/// <param name="ShellDisabled">Glyph and label of a shell button that cannot be pressed. Solved to stay
/// findable against the shell and the raised tab, because a control that disappears is worse than one
/// that is merely quiet.</param>
/// <param name="Mint">Card surfaces, one per lane; the order is the lane order.</param>
/// <param name="Ink">Primary text and icons on the cards and their rows.</param>
/// <param name="InkMuted">Secondary text on the cards.</param>
/// <param name="InkFaint">Hints and placeholders on the cards.</param>
/// <param name="Row">Task/note row strip over a card.</param>
/// <param name="RowStroke">Hairline inside a row.</param>
/// <param name="Chip">Quiet chip and circular button surface.</param>
/// <param name="ChipHover">Chip surface under the pointer.</param>
/// <param name="ChipPressed">Chip surface while pressed.</param>
/// <param name="ChipStrong">Selected chip and primary action; always a light pill.</param>
/// <param name="ChipStrongText">Text on <paramref name="ChipStrong"/>.</param>
/// <param name="DeepGreen">Accent action colour on a card (play, progress, pin).</param>
/// <param name="ToggleTrack">The "on" track of a switch, dark enough for its light knob.</param>
/// <param name="ToggleKnob">The "on" knob of a switch.</param>
public sealed record ThemePalette(
    string Id,
    string Name,
    string Hint,
    ThemeColor Shell,
    ThemeColor ShellText,
    ThemeColor ShellTextMuted,
    ThemeColor ShellHover,
    ThemeColor ShellPressed,
    ThemeColor ShellBorder,
    ThemeColor ShellDisabled,
    ThemeColor Mint,
    ThemeColor Lilac,
    ThemeColor Butter,
    ThemeColor Sky,
    ThemeColor Ink,
    ThemeColor InkMuted,
    ThemeColor InkFaint,
    ThemeColor Row,
    ThemeColor RowStroke,
    ThemeColor Chip,
    ThemeColor ChipHover,
    ThemeColor ChipPressed,
    ThemeColor ChipStrong,
    ThemeColor ChipStrongText,
    ThemeColor Track,
    ThemeColor Active,
    ThemeColor ChartBar,
    ThemeColor ChartDone,
    ThemeColor ChartPlanned,
    ThemeColor Grid,
    ThemeColor PillTrack,
    ThemeColor Selection,
    ThemeColor Danger,
    ThemeColor BrandA,
    ThemeColor BrandB,
    ThemeColor DeepGreen,
    ThemeColor DeepGreenSoft,
    ThemeColor ToggleTrack,
    ThemeColor ToggleKnob)
{
    /// <summary>The four card surfaces in lane order.</summary>
    public ThemeColor[] Cards => new[] { Mint, Lilac, Butter, Sky };
}

/// <summary>
/// The palettes offered in Settings, built once at startup. A palette is authored as seven
/// decisions - a shell, four card hues, an ink hue, a brand and two accents - and everything else
/// is derived with a measured contrast floor, so new palettes cannot regress legibility.
/// </summary>
/// <remarks>
/// Card hues carry each palette's identity; the ink is only a hue reference. The derivation picks
/// its polarity (dark ink on pastel cards, light ink on deep ones), then raises contrast until the
/// worst card and the worst row strip both clear AAA, which is why Midnight's light ink no longer
/// lands on the old 55%-white rows.
/// </remarks>
public static class ThemeCatalog
{
    /// <summary>Primary text target: WCAG AAA for normal text.</summary>
    public const double PrimaryContrast = 7.5;

    /// <summary>Secondary text floor: WCAG AA for normal text.</summary>
    public const double SecondaryContrast = 4.6;

    /// <summary>Hints and placeholders. They are still text, so they take the AA text floor, not the large-text one.</summary>
    public const double FaintContrast = 4.6;

    public static IReadOnlyList<ThemePalette> All { get; } = Build();

    public static ThemePalette? Find(string? id) =>
        All.FirstOrDefault(palette => string.Equals(palette.Id, id, StringComparison.OrdinalIgnoreCase));

    private static ThemePalette[] Build() => new[]
    {
        // ---- Free palettes: pastel paper, the look the app shipped with ---------------------
        Create(
            ThemeIds.Paper,
            "Paper",
            "The shipping look: pastel cards on the black notch.",
            shell: ThemeColor.Rgb(0x000000),
            mint: ThemeColor.Rgb(0x9CC3A6),
            lilac: ThemeColor.Rgb(0xB8A9E0),
            butter: ThemeColor.Rgb(0xDFDC7A),
            sky: ThemeColor.Rgb(0x9CC1DF),
            ink: ThemeColor.Rgb(0x1B241C),
            track: ThemeColor.Rgb(0x1C1F24),
            active: ThemeColor.Rgb(0x3B424B),
            chartBar: ThemeColor.Argb(0xE6232530),
            chartDone: ThemeColor.Rgb(0x1A1A1A),
            danger: ThemeColor.Rgb(0xC04B53),
            brandA: ThemeColor.Rgb(0xBDF3D3),
            brandB: ThemeColor.Rgb(0x5FC189),
            deepGreen: ThemeColor.Rgb(0x2E6B4A)),

        Create(
            ThemeIds.Meadow,
            "Meadow",
            "Greener cards, a colder black, brand in moss.",
            shell: ThemeColor.Rgb(0x07130E),
            mint: ThemeColor.Rgb(0xA4CDA9),
            lilac: ThemeColor.Rgb(0xBCCF95),
            butter: ThemeColor.Rgb(0xE4D092),
            sky: ThemeColor.Rgb(0x9BBEAE),
            ink: ThemeColor.Rgb(0x16241B),
            track: ThemeColor.Rgb(0x15241B),
            active: ThemeColor.Rgb(0x2F4A38),
            chartBar: ThemeColor.Argb(0xE61C2A22),
            chartDone: ThemeColor.Rgb(0x141F17),
            danger: ThemeColor.Rgb(0xD86B6B),
            brandA: ThemeColor.Argb(0xC8E6F2B6),
            brandB: ThemeColor.Argb(0x669CC96A),
            deepGreen: ThemeColor.Rgb(0x3F7A4F)),

        Create(
            ThemeIds.Sunset,
            "Sunset",
            "Warm cards, ink browned, an orange bar.",
            shell: ThemeColor.Rgb(0x140A0C),
            mint: ThemeColor.Rgb(0xEBB08B),
            lilac: ThemeColor.Rgb(0xDEACC0),
            butter: ThemeColor.Rgb(0xF1D09A),
            sky: ThemeColor.Rgb(0xC7AFDB),
            ink: ThemeColor.Rgb(0x2A1418),
            track: ThemeColor.Rgb(0x241416),
            active: ThemeColor.Rgb(0x4A2A2C),
            chartBar: ThemeColor.Argb(0xE630181A),
            chartDone: ThemeColor.Rgb(0x1E1012),
            danger: ThemeColor.Rgb(0xD95A4E),
            brandA: ThemeColor.Rgb(0xF3B47E),
            brandB: ThemeColor.Rgb(0xF6572D),
            deepGreen: ThemeColor.Rgb(0x9A3B33)),

        // ---- Pro palettes: deep cards, light ink -------------------------------------------
        Create(
            ThemeIds.Midnight,
            "Midnight",
            "Dark cards and light ink, for a dim room.",
            shell: ThemeColor.Rgb(0x04070A),
            mint: ThemeColor.Rgb(0x24403A),
            lilac: ThemeColor.Rgb(0x3B2E50),
            butter: ThemeColor.Rgb(0x4A3B21),
            sky: ThemeColor.Rgb(0x1E3A54),
            ink: ThemeColor.Rgb(0xEEF2EC),
            track: ThemeColor.Rgb(0x12171C),
            active: ThemeColor.Rgb(0x2A323C),
            chartBar: ThemeColor.Argb(0xE6D8E2EA),
            chartDone: ThemeColor.Rgb(0xF2F6FA),
            danger: ThemeColor.Rgb(0xFF8C8C),
            brandA: ThemeColor.Rgb(0x7FD3FF),
            brandB: ThemeColor.Rgb(0x4A7BD0),
            deepGreen: ThemeColor.Rgb(0x9CC9A4)),

        Create(
            ThemeIds.Obsidian,
            "Obsidian",
            "Monochrome slate, one accent, nothing to distract.",
            shell: ThemeColor.Rgb(0x05060A),
            mint: ThemeColor.Rgb(0x2E3639),
            lilac: ThemeColor.Rgb(0x38343F),
            butter: ThemeColor.Rgb(0x3D3A31),
            sky: ThemeColor.Rgb(0x2C3B48),
            ink: ThemeColor.Rgb(0xF1F2F4),
            track: ThemeColor.Rgb(0x14161B),
            active: ThemeColor.Rgb(0x2E3239),
            chartBar: ThemeColor.Rgb(0xE8EAEE),
            chartDone: ThemeColor.Rgb(0xBFC6D1),
            danger: ThemeColor.Rgb(0xFF7B72),
            brandA: ThemeColor.Rgb(0xE6E8EC),
            brandB: ThemeColor.Rgb(0x8B93A1),
            deepGreen: ThemeColor.Rgb(0x9BA4B4)),

        Create(
            ThemeIds.Fjord,
            "Fjord",
            "Cold water blues for a bright room.",
            shell: ThemeColor.Rgb(0x03080C),
            mint: ThemeColor.Rgb(0x23454A),
            lilac: ThemeColor.Rgb(0x2E3A5E),
            butter: ThemeColor.Rgb(0x41462F),
            sky: ThemeColor.Rgb(0x1D3D57),
            ink: ThemeColor.Rgb(0xEAF4F8),
            track: ThemeColor.Rgb(0x102028),
            active: ThemeColor.Rgb(0x2B4A5C),
            chartBar: ThemeColor.Rgb(0x8FD3E8),
            chartDone: ThemeColor.Rgb(0x3E7F9B),
            danger: ThemeColor.Rgb(0xFF8A80),
            brandA: ThemeColor.Rgb(0x6FD0E8),
            brandB: ThemeColor.Rgb(0x2E7DA6),
            deepGreen: ThemeColor.Rgb(0x7FC3A5)),

        Create(
            ThemeIds.Ember,
            "Ember",
            "Burnt orange cards on a coal shell.",
            shell: ThemeColor.Rgb(0x0C0504),
            mint: ThemeColor.Rgb(0x4E2C22),
            lilac: ThemeColor.Rgb(0x472A44),
            butter: ThemeColor.Rgb(0x51401C),
            sky: ThemeColor.Rgb(0x2B3040),
            ink: ThemeColor.Rgb(0xF8EDE7),
            track: ThemeColor.Rgb(0x1A0D0A),
            active: ThemeColor.Rgb(0x5A2F22),
            chartBar: ThemeColor.Rgb(0xFFB07C),
            chartDone: ThemeColor.Rgb(0xC4562E),
            danger: ThemeColor.Rgb(0xFF6B5E),
            brandA: ThemeColor.Rgb(0xFFA35C),
            brandB: ThemeColor.Rgb(0xD2412A),
            deepGreen: ThemeColor.Rgb(0xE0A063)),

        Create(
            ThemeIds.Orchid,
            "Orchid",
            "Violet cards and a lilac brand, for the late shift.",
            shell: ThemeColor.Rgb(0x07040C),
            mint: ThemeColor.Rgb(0x2E2A46),
            lilac: ThemeColor.Rgb(0x452F5C),
            butter: ThemeColor.Rgb(0x4A3826),
            sky: ThemeColor.Rgb(0x23394C),
            ink: ThemeColor.Rgb(0xF3EDFA),
            track: ThemeColor.Rgb(0x150F20),
            active: ThemeColor.Rgb(0x3B2C55),
            chartBar: ThemeColor.Rgb(0xC9A6FF),
            chartDone: ThemeColor.Rgb(0x8E63C9),
            danger: ThemeColor.Rgb(0xFF7EA3),
            brandA: ThemeColor.Rgb(0xB98CFF),
            brandB: ThemeColor.Rgb(0x6C42C7),
            deepGreen: ThemeColor.Rgb(0x9C7BD8)),

        Create(
            ThemeIds.Graphite,
            "Graphite",
            "Grey on grey, with one amber thread.",
            shell: ThemeColor.Rgb(0x0A0A0B),
            mint: ThemeColor.Rgb(0x2F3A38),
            lilac: ThemeColor.Rgb(0x3E3442),
            butter: ThemeColor.Rgb(0x453C24),
            sky: ThemeColor.Rgb(0x2C3545),
            ink: ThemeColor.Rgb(0xEDEDEF),
            track: ThemeColor.Rgb(0x161617),
            active: ThemeColor.Rgb(0x3A3A3C),
            chartBar: ThemeColor.Rgb(0xF0B429),
            chartDone: ThemeColor.Rgb(0x9A7A1E),
            danger: ThemeColor.Rgb(0xFF7369),
            brandA: ThemeColor.Rgb(0xF0B429),
            brandB: ThemeColor.Rgb(0x8A6D1B),
            deepGreen: ThemeColor.Rgb(0xB99A3E)),

        Create(
            ThemeIds.Aurora,
            "Aurora",
            "Green-teal cards under a mint-to-blue brand.",
            shell: ThemeColor.Rgb(0x03090B),
            mint: ThemeColor.Rgb(0x21413B),
            lilac: ThemeColor.Rgb(0x32304F),
            butter: ThemeColor.Rgb(0x38442A),
            sky: ThemeColor.Rgb(0x1E3A50),
            ink: ThemeColor.Rgb(0xE8F7F2),
            track: ThemeColor.Rgb(0x0E1A1C),
            active: ThemeColor.Rgb(0x24494A),
            chartBar: ThemeColor.Rgb(0x63E6BE),
            chartDone: ThemeColor.Rgb(0x2F9E8F),
            danger: ThemeColor.Rgb(0xFF7A8A),
            brandA: ThemeColor.Rgb(0x63E6BE),
            brandB: ThemeColor.Rgb(0x5B8DEF),
            deepGreen: ThemeColor.Rgb(0x57C9A8)),
    };

    /// <summary>
    /// Turns the authored decisions into the full token set. Everything a glyph can land on is
    /// measured, not guessed: the four cards and the row strips over them are the reference
    /// surfaces, and the ink tiers are solved against all of them at once.
    /// </summary>
    private static ThemePalette Create(
        string id,
        string name,
        string hint,
        ThemeColor shell,
        ThemeColor mint,
        ThemeColor lilac,
        ThemeColor butter,
        ThemeColor sky,
        ThemeColor ink,
        ThemeColor track,
        ThemeColor active,
        ThemeColor chartBar,
        ThemeColor chartDone,
        ThemeColor danger,
        ThemeColor brandA,
        ThemeColor brandB,
        ThemeColor deepGreen)
    {
        var cards = new[] { mint.Opaque(), lilac.Opaque(), butter.Opaque(), sky.Opaque() };
        var average = ThemeColor.Average(cards);
        var deep = average.Luminance < 0.3;

        // Rows and chips are translucent so they follow each lane's hue. A pastel card takes a
        // strong white wash; a deep card only a hint, or its light ink would sit on grey.
        var row = ThemeColor.White.WithAlpha(deep ? 0.09 : 0.52);
        var chip = ThemeColor.White.WithAlpha(deep ? 0.11 : 0.40);
        var chipHover = ThemeColor.White.WithAlpha(deep ? 0.18 : 0.56);
        var chipPressed = ThemeColor.White.WithAlpha(deep ? 0.24 : 0.66);
        var rowStroke = ThemeColor.White.WithAlpha(deep ? 0.13 : 0.22);

        var rows = SurfaceComposites(cards, row);
        var chips = SurfaceComposites(cards, chip);
        var textSurfaces = cards.Concat(rows).ToArray();

        var primary = ThemeColor.EnsureContrast(ink, textSurfaces, PrimaryContrast);
        var muted = ThemeColor.DeEmphasize(primary, average, textSurfaces, 0.55, SecondaryContrast);
        var faint = ThemeColor.DeEmphasize(primary, average, textSurfaces, 0.72, FaintContrast);
        // The selected chip and the primary action are always a light pill with dark lettering:
        // that reads as "the one thing to press" on pastel and on deep cards alike.
        var strong = ThemeColor.White.Lerp(brandA.Opaque(), 0.05).Opaque();
        var strongText = ThemeColor.EnsureContrast(average.Darken(0.86), new[] { strong }, 7.5);

        var shellText = ThemeColor.EnsureContrast(ThemeColor.White, new[] { shell, active }, 10);
        var shellMuted = ThemeColor.DeEmphasize(shellText, shell, new[] { shell, active }, 0.45, SecondaryContrast);

        // Shell button states. The washes are translucent white, so they lift the shell and the
        // raised tab by the same step and neither has to know which one it sits on; the disabled
        // ink is solved rather than picked, at the same 4.5:1 the static fallback in Theme.xaml
        // carries - the palette must never ship a quieter disabled glyph than the default one.
        var shellPressed = ThemeColor.White.WithAlpha(0.18);
        var shellBorder = ThemeColor.White.WithAlpha(0.16);
        var shellDisabled = ThemeColor.DeEmphasize(shellText, shell, new[] { shell, active }, 0.62, 4.5);

        // A selected tab must never become a surface its own label cannot sit on.
        if (shellText.Contrast(active) < SecondaryContrast)
        {
            active = DarkenUntil(active, shell, shellText, SecondaryContrast);
        }

        var action = ThemeColor.EnsureContrast(deepGreen, textSurfaces, SecondaryContrast);
        var alert = ThemeColor.EnsureContrast(danger, textSurfaces, SecondaryContrast);
        var done = ThemeColor.EnsureContrast(chartDone, chips, 3.2);

        return new ThemePalette(
            id,
            name,
            hint,
            shell,
            shellText,
            shellMuted,
            ThemeColor.White.WithAlpha(0.10),
            shellPressed,
            shellBorder,
            shellDisabled,
            cards[0],
            cards[1],
            cards[2],
            cards[3],
            primary,
            muted,
            faint,
            row,
            rowStroke,
            chip,
            chipHover,
            chipPressed,
            strong,
            strongText,
            track,
            active,
            chartBar,
            done,
            primary.WithAlpha(0x3D),
            primary.WithAlpha(0x1C),
            primary.WithAlpha(0x22),
            brandA.WithAlpha(0.35),
            alert,
            brandA,
            brandB,
            action,
            action.WithAlpha(0x33),
            // A deep palette's action colour is light, so its "on" track is that light colour and its
            // knob goes dark: the track has to stand off the card and the knob has to stand off the
            // track, and a dark track on a dark card does neither.
            action,
            deep ? action.Darken(0.78) : strong);
    }

    private static ThemeColor[] SurfaceComposites(IReadOnlyList<ThemeColor> cards, ThemeColor wash)
    {
        var composites = new ThemeColor[cards.Count];
        for (var i = 0; i < cards.Count; i++)
        {
            composites[i] = wash.Over(cards[i]);
        }

        return composites;
    }

    private static ThemeColor DarkenUntil(
        ThemeColor surface, ThemeColor towards, ThemeColor text, double floor)
    {
        for (var step = 0.1; step <= 0.7; step += 0.1)
        {
            var candidate = surface.Lerp(towards, step);
            if (text.Contrast(candidate) >= floor)
            {
                return candidate;
            }
        }

        return surface.Lerp(towards, 0.7);
    }
}
