using Gungun.Settings;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// A theme id comes from settings.json, which a user can hand-edit and an older build can write.
/// Whatever it says, the app has to end up on a look it actually ships.
/// </summary>
public sealed class ThemeIdsTests
{
    [Fact]
    public void ShippingLookIsGlass()
    {
        Assert.Equal("glass", ThemeIds.Default);
        Assert.Equal(ThemeIds.Default, new WorkspaceSettings().Theme);
    }

    [Theory]
    [InlineData("glass")]
    [InlineData("graphite")]
    [InlineData("meadow")]
    [InlineData("sunset")]
    [InlineData("midnight")]
    public void EveryOfferedThemeSurvivesNormalization(string id)
    {
        Assert.Contains(id, ThemeIds.All);
        Assert.Equal(id, ThemeIds.Normalize(id));
    }

    [Theory]
    [InlineData("dark")]
    [InlineData("GLASS ")]
    [InlineData("")]
    [InlineData(null)]
    public void UnknownThemeFallsBackToTheShippingLook(string? id)
    {
        Assert.Equal(ThemeIds.Default, ThemeIds.Normalize(id));
    }

    [Theory]
    [InlineData("paper")]
    [InlineData(" paper ")]
    [InlineData("Paper")]
    public void TheRetiredPastelPaletteLandsOnGlass(string id)
    {
        // settings.json written before this build names the palette that shipped in 1.0.4.
        Assert.Equal(ThemeIds.Glass, ThemeIds.Normalize(id));
    }

    [Fact]
    public void IdsAreCaseInsensitive()
    {
        Assert.Equal("midnight", ThemeIds.Normalize("Midnight"));
    }

    [Fact]
    public void ResetRestoresTheShippingLook()
    {
        var settings = new WorkspaceSettings { Theme = ThemeIds.Sunset };

        settings.Reset();

        Assert.Equal(ThemeIds.Default, settings.Theme);
    }
}
