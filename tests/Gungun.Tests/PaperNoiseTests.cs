using Gungun.Services.Glass;
using Gungun.Settings;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The paper grain is generated, so the things worth pinning are the ones a shipped texture would
/// have to satisfy: it is the same every run, it tiles, and it actually varies.
/// </summary>
public sealed class PaperNoiseTests
{
    [Fact]
    public void TheSameSeedProducesTheSameGrain()
    {
        var first = PaperNoise.Build(64, 64);
        var second = PaperNoise.Build(64, 64);

        Assert.Equal(first, second);
    }

    [Fact]
    public void ADifferentSeedProducesADifferentGrain()
    {
        var first = PaperNoise.Build(64, 64, seed: 1);
        var second = PaperNoise.Build(64, 64, seed: 2);

        Assert.NotEqual(first, second);
    }

    [Fact]
    public void PixelsArePremultipliedAndInRange()
    {
        var pixels = PaperNoise.Build(48, 32);
        Assert.Equal(48 * 32 * 4, pixels.Length);

        for (var offset = 0; offset < pixels.Length; offset += 4)
        {
            Assert.Equal(pixels[offset], pixels[offset + 1]);
            Assert.Equal(pixels[offset], pixels[offset + 2]);
            Assert.True(pixels[offset] <= pixels[offset + 3], "Premultiplied colour cannot exceed its alpha.");
        }
    }

    [Fact]
    public void TheTileActuallyVaries()
    {
        var pixels = PaperNoise.Build(64, 64);
        var distinct = new HashSet<byte>();
        for (var offset = 3; offset < pixels.Length; offset += 4)
        {
            distinct.Add(pixels[offset]);
        }

        Assert.True(distinct.Count > 32, "Grain needs a real spread of speckles to read as paper.");
    }

    [Fact]
    public void BothSpeckColoursAppear()
    {
        var pixels = PaperNoise.Build(64, 64);
        var light = false;
        var dark = false;

        for (var offset = 0; offset < pixels.Length; offset += 4)
        {
            if (pixels[offset + 3] == 0)
            {
                continue;
            }

            if (pixels[offset] > 0)
            {
                light = true;
            }
            else
            {
                dark = true;
            }
        }

        Assert.True(light, "Light specks are what show on an opaque card.");
        Assert.True(dark, "Dark specks are what show on a dark glass card.");
    }

    [Fact]
    public void GrainIsHeldBackOnGlassAndStrongerOnPaper()
    {
        Assert.Equal(0.035, PaperNoise.OpacityFor(CardStyles.Liquid), 6);
        Assert.Equal(0.075, PaperNoise.OpacityFor(CardStyles.Solid), 6);

        // Both inside the brief: 3-5% on glass, 6-8% on paper.
        Assert.InRange(PaperNoise.OpacityFor(CardStyles.Liquid), 0.03, 0.05);
        Assert.InRange(PaperNoise.OpacityFor(CardStyles.Solid), 0.06, 0.08);
    }

    [Fact]
    public void ASillySizeIsRejectedRatherThanReturningRubbish()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PaperNoise.Build(4, 4));
    }
}
