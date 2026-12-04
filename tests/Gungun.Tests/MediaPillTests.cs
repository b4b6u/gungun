using Gungun.Services.Media;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The transport pill's two pure pieces: the repeat button's cycle and the snapshot the window
/// draws from. Everything else in the feature is a conversation with the system's media sessions.
/// </summary>
public sealed class MediaPillTests
{
    [Fact]
    public void RepeatCyclesOffThenAllThenOne()
    {
        Assert.Equal(MediaRepeat.List, MediaRepeatCycle.Next(MediaRepeat.Off));
        Assert.Equal(MediaRepeat.Track, MediaRepeatCycle.Next(MediaRepeat.List));
        Assert.Equal(MediaRepeat.Off, MediaRepeatCycle.Next(MediaRepeat.Track));
    }

    [Fact]
    public void ThreeClicksComeBackToWhereTheyStarted()
    {
        var repeat = MediaRepeat.Off;

        for (var click = 0; click < 3; click++)
        {
            repeat = MediaRepeatCycle.Next(repeat);
        }

        Assert.Equal(MediaRepeat.Off, repeat);
    }

    [Fact]
    public void OnlyOffIsDormant()
    {
        Assert.False(MediaRepeatCycle.IsOn(MediaRepeat.Off));
        Assert.True(MediaRepeatCycle.IsOn(MediaRepeat.List));
        Assert.True(MediaRepeatCycle.IsOn(MediaRepeat.Track));
    }

    [Fact]
    public void TheRepeatGlyphShowsOneForASingleTrack()
    {
        Assert.Equal("\uE8ED", MediaRepeatCycle.Glyph(MediaRepeat.Track));
        Assert.Equal("\uE8EE", MediaRepeatCycle.Glyph(MediaRepeat.List));
        Assert.Equal("\uE8EE", MediaRepeatCycle.Glyph(MediaRepeat.Off));
    }

    [Fact]
    public void EveryRepeatStateSaysWhatTheNextClickWillDo()
    {
        foreach (var repeat in Enum.GetValues<MediaRepeat>())
        {
            var label = MediaRepeatCycle.Label(repeat);

            Assert.False(string.IsNullOrWhiteSpace(label));
            Assert.Contains("click", label, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void NoSessionMeansNoPill()
    {
        var empty = MediaSnapshot.Empty;

        Assert.False(empty.HasSession);
        Assert.Empty(empty.Title);
        Assert.Empty(empty.Artist);
        Assert.Empty(empty.Description);
        Assert.False(empty.CanPlayPause);
        Assert.Equal(MediaRepeat.Off, empty.Repeat);
    }

    [Fact]
    public void ThePlayGlyphFollowsTheTransportState()
    {
        var playing = MediaSnapshot.Empty with { HasSession = true, IsPlaying = true };
        var paused = playing with { IsPlaying = false };

        Assert.Equal(MediaSnapshot.PauseGlyph, playing.PlayPauseGlyph);
        Assert.Equal("Pause", playing.PlayPauseLabel);
        Assert.Equal(MediaSnapshot.PlayGlyph, paused.PlayPauseGlyph);
        Assert.Equal("Play", paused.PlayPauseLabel);
    }

    [Theory]
    [InlineData("Night Drive", "The Album", "Night Drive — The Album")]
    [InlineData("Night Drive", "", "Night Drive")]
    [InlineData("", "The Album", "The Album")]
    public void TheDescriptionUsesWhicheverHalvesExist(string title, string artist, string expected)
    {
        var snapshot = MediaSnapshot.Empty with { HasSession = true, Title = title, Artist = artist };

        Assert.Equal(expected, snapshot.Description);
    }

    [Fact]
    public void ShuffleSaysWhetherItIsOn()
    {
        Assert.Equal("Shuffle is off", MediaSnapshot.Empty.ShuffleLabel);
        Assert.Equal("Shuffle is on", (MediaSnapshot.Empty with { Shuffle = true }).ShuffleLabel);
    }
}
