using Gungun.Settings;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The card surface is a setting in the same file a user can hand-edit, so it gets the same
/// treatment as the palette id: a known value survives, anything else lands on the shipped style.
/// </summary>
public sealed class CardStylesTests
{
    [Fact]
    public void TheShippedSurfaceIsLiquidGlass()
    {
        Assert.Equal("liquid", CardStyles.Default);
        Assert.Equal(CardStyles.Default, new WorkspaceSettings().CardStyle);
    }

    [Theory]
    [InlineData("liquid")]
    [InlineData("solid")]
    public void BothSurfacesSurviveNormalization(string id)
    {
        Assert.Contains(id, CardStyles.All);
        Assert.Equal(id, CardStyles.Normalize(id));
    }

    [Theory]
    [InlineData("glass")]
    [InlineData("")]
    [InlineData(null)]
    public void UnknownSurfaceFallsBackToGlass(string? id)
    {
        Assert.Equal(CardStyles.Default, CardStyles.Normalize(id));
    }

    [Fact]
    public void NamesAreForPeople()
    {
        Assert.Equal("Liquid glass", CardStyles.NameOf("liquid"));
        Assert.Equal("Solid paper", CardStyles.NameOf("SOLID"));
    }

    [Fact]
    public void ResetPutsTheGlassBack()
    {
        var settings = new WorkspaceSettings
        {
            CardStyle = CardStyles.Solid,
            GlassClarity = 100,
            GlassOutlines = false,
            GlassInteractive = false,
        };

        settings.Reset();

        Assert.Equal(CardStyles.Liquid, settings.CardStyle);
        Assert.Equal(55, settings.GlassClarity);
        Assert.True(settings.GlassOutlines);
        Assert.True(settings.GlassInteractive);
    }

    [Fact]
    public void ClarityIsClampedWhenSettingsAreNormalised()
    {
        var settings = new WorkspaceSettings { CardStyle = "paper", GlassClarity = 900 };
        settings.Normalize();

        Assert.Equal(CardStyles.Liquid, settings.CardStyle);
        Assert.Equal(100, settings.GlassClarity);
    }

    [Fact]
    public void TheAppearanceCarriesTheLookAsOneValue()
    {
        var settings = new WorkspaceSettings { Theme = ThemeIds.Midnight, CardStyle = CardStyles.Solid, GlassClarity = 25 };
        var appearance = Appearance.From(settings);

        Assert.Equal(ThemeIds.Midnight, appearance.Theme);
        Assert.False(appearance.IsLiquid);
        Assert.Equal(0.25, appearance.ClarityFraction, 6);

        var factory = Appearance.Factory;
        Assert.Equal(ThemeIds.Default, factory.Theme);
        Assert.True(factory.IsLiquid);
    }
}
