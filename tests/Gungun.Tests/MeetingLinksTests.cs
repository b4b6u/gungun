using System;
using Gungun.Services.Calendar;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// Meeting detection, which decides whether the join card appears and where its button goes.
/// </summary>
public sealed class MeetingLinksTests
{
    [Fact]
    public void ZoomInTheLocationIsFound()
    {
        var link = MeetingLinks.Detect("Design review", "https://zoom.us/j/1234567890", null);

        Assert.NotNull(link);
        Assert.Equal("Zoom", link!.Provider);
        Assert.Equal("Join Zoom", link.JoinLabel);
    }

    [Fact]
    public void ZoomOpensTheDesktopClientForANumericId()
    {
        var link = MeetingLinks.Detect(null, null, "Join: https://us02web.zoom.us/j/98765432101?pwd=abc");

        Assert.Equal(
            new Uri("zoommtg://zoom.us/join?action=join&confno=98765432101"),
            link!.LaunchUri);
    }

    [Fact]
    public void PersonalZoomRoomFallsBackToHttps()
    {
        var link = MeetingLinks.Detect(null, null, "https://zoom.us/my/team.standup");

        Assert.Equal("Zoom", link!.Provider);
        Assert.StartsWith("https://", link.LaunchUri.ToString());
    }

    [Theory]
    [InlineData("https://teams.microsoft.com/l/meetup-join/19%3ameeting_abc", "Teams", "Join Teams")]
    [InlineData("https://meet.google.com/abc-defg-hij", "Google Meet", "Join Meet")]
    [InlineData("https://calendly.com/gungun/30min", "Calendly", "Join meeting")]
    [InlineData("https://cal.com/gungun/intro", "Cal.com", "Join meeting")]
    public void TheOtherProvidersAreRecognised(string url, string provider, string label)
    {
        var link = MeetingLinks.Detect(null, url, null);

        Assert.Equal(provider, link!.Provider);
        Assert.Equal(label, link.JoinLabel);
    }

    [Fact]
    public void TeamsUsesItsOwnScheme()
    {
        var link = MeetingLinks.Detect(null, "https://teams.microsoft.com/l/meetup-join/19%3ameeting_abc", null);

        Assert.StartsWith("msteams://", link!.LaunchUri.ToString());
    }

    [Fact]
    public void TrailingPunctuationIsNotPartOfTheLink()
    {
        var link = MeetingLinks.Detect(null, null, "Dial in or join https://meet.google.com/abc-defg-hij.");

        Assert.Equal("https://meet.google.com/abc-defg-hij", link!.Url);
    }

    [Fact]
    public void AnEventWithoutAnyLinkHasNoMeeting()
    {
        Assert.Null(MeetingLinks.Detect("Product sync", "Room 2", "Bring the deck"));
    }

    [Fact]
    public void TheButtonAppearsFiveMinutesBeforeAndNotEarlier()
    {
        var start = new DateTimeOffset(2026, 11, 17, 20, 0, 0, TimeSpan.Zero);
        var end = start.AddMinutes(30);

        Assert.False(MeetingLinks.ShouldOfferJoin(start, end, start.AddMinutes(-6)));
        Assert.True(MeetingLinks.ShouldOfferJoin(start, end, start.AddMinutes(-5)));
        Assert.True(MeetingLinks.ShouldOfferJoin(start, end, start));
        Assert.False(MeetingLinks.ShouldOfferJoin(start, end, end));
    }
}
