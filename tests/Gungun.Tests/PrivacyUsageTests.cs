using Gungun.Services.Privacy;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// Reading of the per-app capture stamps behind the privacy lamps. The registry walk itself is a
/// few lines of Microsoft.Win32 that cannot run off Windows, so what is pinned down here is the
/// rule that decides whether a stamp means "in use".
/// </summary>
public sealed class PrivacyUsageTests
{
    [Fact]
    public void StartedAndNotStoppedIsLive()
    {
        Assert.True(PrivacyUsage.IsLive(new UsageStamp(Start: 133_000_000_000_000_000, Stop: 0)));
    }

    [Fact]
    public void StopStampMeansTheSessionEnded()
    {
        Assert.False(PrivacyUsage.IsLive(new UsageStamp(133_000_000_000_000_000, 133_000_000_500_000_000)));
    }

    [Fact]
    public void CapabilityNeverUsedIsNotLive()
    {
        Assert.False(PrivacyUsage.IsLive(new UsageStamp(0, 0)));
    }

    [Fact]
    public void ZeroStartWithAStopStampIsNotLive()
    {
        // Windows leaves a stop stamp behind on some uninstall paths with no start beside it.
        Assert.False(PrivacyUsage.IsLive(new UsageStamp(0, 133_000_000_500_000_000)));
    }

    [Fact]
    public void NegativeStartIsNotLive()
    {
        // FILETIME ticks are unsigned; a negative can only come from a hand-edited key.
        Assert.False(PrivacyUsage.IsLive(new UsageStamp(-5, 0)));
    }

    [Fact]
    public void AnyLiveFindsTheOneThatMatters()
    {
        var stamps = new[]
        {
            new UsageStamp(0, 0),
            new UsageStamp(1, 2),
            new UsageStamp(3, 0),
        };

        Assert.True(PrivacyUsage.AnyLive(stamps));
    }

    [Fact]
    public void AllStoppedIsQuiet()
    {
        var stamps = new[]
        {
            new UsageStamp(1, 2),
            new UsageStamp(3, 4),
            new UsageStamp(0, 0),
        };

        Assert.False(PrivacyUsage.AnyLive(stamps));
    }

    [Fact]
    public void NoAppsAtAllIsQuiet()
    {
        Assert.False(PrivacyUsage.AnyLive(Array.Empty<UsageStamp>()));
    }

    [Fact]
    public void RegistryValuesArriveAsLongs()
    {
        var stamp = PrivacyUsage.Stamp(133_000_000_000_000_000L, 0L);

        Assert.Equal(133_000_000_000_000_000L, stamp.Start);
        Assert.Equal(0L, stamp.Stop);
        Assert.True(PrivacyUsage.IsLive(stamp));
    }

    [Fact]
    public void MissingValuesReadAsZero()
    {
        var stamp = PrivacyUsage.Stamp(null, null);

        Assert.Equal(default, stamp);
        Assert.False(PrivacyUsage.IsLive(stamp));
    }

    [Fact]
    public void UnexpectedValueTypesReadAsZero()
    {
        // A REG_SZ "1" is not a tick count; treating it as truth would light the lamp forever.
        var stamp = PrivacyUsage.Stamp("1", "0");

        Assert.Equal(default, stamp);
        Assert.False(PrivacyUsage.IsLive(stamp));
    }
}
