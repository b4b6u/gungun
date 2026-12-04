using Gungun.Settings;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The shipping look is part of the product, not a preference: a new profile, a missing or
/// unreadable settings file, and Reset to default all have to land on Liquid glass with the four
/// pastel Paper cards. These tests fail the moment a fallback drifts back to a flat or faded look.
/// </summary>
public sealed class DefaultAppearanceTests
{
    [Fact]
    public void NewProfileDefaultsToLiquidGlass()
    {
        var settings = new WorkspaceSettings();

        Assert.Equal(ThemeIds.Paper, settings.Theme);
        Assert.Equal(AppearanceIds.Liquid, settings.AppStyle);
        Assert.Equal(AppearanceIds.Liquid, AppearanceIds.DefaultStyle);
        Assert.True(settings.CardGlass);
        Assert.Equal(0, settings.CardClarity);
    }

    [Fact]
    public void ResetRestoresLiquidGlassAndThePaperPalette()
    {
        var settings = new WorkspaceSettings
        {
            Theme = ThemeIds.Midnight,
            AppStyle = AppearanceIds.Solid,
        };

        settings.Reset();

        Assert.Equal(ThemeIds.Paper, settings.Theme);
        Assert.Equal(AppearanceIds.Liquid, settings.AppStyle);
        Assert.True(settings.CardGlass);
        Assert.Equal(0, settings.CardClarity);
    }

    [Fact]
    public void PaperUsesTheCanonicalFourCardPalette()
    {
        var paper = ThemeCatalog.Find(ThemeIds.Paper);

        Assert.NotNull(paper);
        Assert.Equal(ThemeColor.Rgb(0x9CC3A6), paper!.Mint);
        Assert.Equal(ThemeColor.Rgb(0xB8A9E0), paper.Lilac);
        Assert.Equal(ThemeColor.Rgb(0xDFDC7A), paper.Butter);
        Assert.Equal(ThemeColor.Rgb(0x9CC1DF), paper.Sky);
    }
}
