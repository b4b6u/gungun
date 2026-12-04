using System;
using Gungun.Settings;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The sentence under the card clarity slider is built from the same constant that paints the frost,
/// so it cannot describe a different app than the one running. These tests hold it to that number.
/// </summary>
public sealed class ShellCopyTests
{
    private static WorkspaceSettings Settings(string theme, string style) => new()
    {
        Theme = theme,
        AppStyle = style,
        Accent = AppearanceIds.Sky,
    };

    [Fact]
    public void The_card_hint_follows_the_switch_that_makes_it_true()
    {
        var settings = Settings(ThemeIds.Paper, AppearanceIds.Glass);
        settings.CardGlass = false;

        Assert.Contains("off", ShellCopy.CardClarityHint(settings), StringComparison.OrdinalIgnoreCase);

        settings.CardGlass = true;
        var percent = ShellCopy.CardFrostPercent(settings);
        Assert.Contains($"{percent}%", ShellCopy.CardClarityHint(settings), StringComparison.Ordinal);
        Assert.Equal((int)Math.Round(AppearanceComposition.CardVeil * 100), percent);
    }
}
