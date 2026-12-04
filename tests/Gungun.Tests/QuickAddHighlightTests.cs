using Gungun.Pro.Nlp;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// What the quick-add line highlights, and how a parsed deadline reads back. The spans are what the
/// user sees turn green, so they have to cover the words the parser will actually take - and nothing
/// else, or an ordinary task title starts looking like a date.
/// </summary>
public sealed class QuickAddHighlightTests
{
    private static readonly DateTime Now = new(2026, 11, 16, 9, 0, 0);

    private static IEnumerable<string> Phrases(string text) =>
        QuickAddParser.PreviewSpans(text).Select(span => text.Substring(span.Start, span.Length));

    [Fact]
    public void TheDateAndTheClockAreBothHighlighted()
    {
        const string Text = "Call the dentist tomorrow at 5pm";

        Assert.Equal(new[] { "tomorrow", "at 5pm" }, Phrases(Text));
    }

    [Fact]
    public void OverlappingPatternsBecomeOneSpan()
    {
        const string Text = "Standup at 9:15";

        var spans = QuickAddParser.PreviewSpans(Text);

        Assert.Single(spans);
        Assert.Equal("at 9:15", Text.Substring(spans[0].Start, spans[0].Length));
    }

    [Fact]
    public void AnOrdinaryTitleHighlightsNothing()
    {
        Assert.Empty(QuickAddParser.PreviewSpans("Read the paper"));
        Assert.Empty(QuickAddParser.PreviewSpans(string.Empty));
        Assert.Empty(QuickAddParser.PreviewSpans(null));
    }

    [Fact]
    public void RelativeDaysAndWeekdaysAreRecognised()
    {
        Assert.Equal(new[] { "tomorrow" }, Phrases("Ship it tomorrow"));
        Assert.Equal(new[] { "friday" }, Phrases("Ship it friday"));
        Assert.Equal(new[] { "in 3 days" }, Phrases("Ship it in 3 days"));
        Assert.Equal(new[] { "on 2026-12-01" }, Phrases("Ship it on 2026-12-01"));
    }

    [Fact]
    public void SpansComeBackInReadingOrderAndNeverOverlap()
    {
        var spans = QuickAddParser.PreviewSpans("tomorrow at 5pm friday");

        Assert.True(spans.Count >= 2);
        for (var index = 1; index < spans.Count; index++)
        {
            Assert.True(spans[index].Start > spans[index - 1].Start + spans[index - 1].Length - 1);
        }
    }

    [Fact]
    public void TheDeadlineReadsBackInWords()
    {
        Assert.Equal("Today · 5:00 PM", QuickAddParser.Describe(Now.Date.AddHours(17), Now));
        Assert.Equal("Tomorrow · 9:00 AM", QuickAddParser.Describe(Now.Date.AddDays(1).AddHours(9), Now));
        Assert.Equal("Yesterday · 5:00 PM", QuickAddParser.Describe(Now.Date.AddDays(-1).AddHours(17), Now));
        Assert.Equal("Thursday · 5:00 PM", QuickAddParser.Describe(Now.Date.AddDays(3).AddHours(17), Now));
        Assert.Equal("Dec 6 · 5:00 PM", QuickAddParser.Describe(new DateTime(2026, 12, 6, 17, 0, 0), Now));
    }

    [Fact]
    public void ThePreviewAgreesWithTheParse()
    {
        const string Text = "Call the dentist tomorrow at 5pm";

        var parsed = QuickAddParser.Parse(Text, Now);

        Assert.True(parsed.Matched);
        Assert.Equal("Call the dentist", parsed.Title);
        Assert.Equal(Now.Date.AddDays(1).AddHours(17), parsed.Deadline);
        Assert.NotEmpty(QuickAddParser.PreviewSpans(Text));
    }
}
