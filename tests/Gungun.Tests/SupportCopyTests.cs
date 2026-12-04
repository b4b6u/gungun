using System;
using Gungun.Settings;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The support page's content. The numbers here are a claim about money, so the page is built from
/// one published feed and the bar, the percentage and the sentence are all readings of it.
/// </summary>
public sealed class SupportCopyTests
{
 /// <summary>The shape the website publishes at support.json.</summary>
 private const string Feed =
  "{\"month\":\"December 2026\",\"goalPercent\":0,\"source\":\"ko-fi\",\"supporters\":[]}";

 private static readonly DateTime December = new(2026, 12, 2);

 [Fact]
 public void TheBarIsThePublishedPercentage()
 {
  var snapshot = SupportCopy.ParseFeed(Feed);
  var goal = SupportCopy.Goal(December, snapshot);

  Assert.Equal(0, goal.Percent);
  Assert.Equal("0%", goal.PercentText);
  Assert.Equal(0, goal.Bar);
 }

 [Fact]
 public void TheMonthIsTheMonthTheFiguresAreFor()
 {
  var goal = SupportCopy.Goal(December, SupportCopy.ParseFeed(Feed));

  Assert.Equal("December 2026", goal.MonthLabel);
  Assert.Equal("December development goal", goal.Title);
  Assert.False(string.IsNullOrWhiteSpace(goal.Description));
 }

 [Fact]
 public void WithNoFeedTheMonthIsTheOneTodayIsIn()
 {
  var goal = SupportCopy.Goal(December);

  Assert.Equal("December 2026", goal.MonthLabel);
  Assert.Equal("0%", goal.PercentText);
 }

 [Fact]
 public void AFeedThatCannotBeReadPutsTheBarAtZeroAndNotAtAGuess()
 {
  // The page never invents a figure: a feed that failed to publish reads as nothing rather
  // than as somebody's favourite number.
  Assert.Equal(0, SupportCopy.ParseFeed("{}").GoalPercent);
  Assert.Equal(0, SupportCopy.ParseFeed("not json").GoalPercent);
  Assert.Equal(0, SupportCopy.ParseFeed(null).GoalPercent);
  Assert.Equal(0, SupportCopy.ParseFeed("[1,2,3]").GoalPercent);
 }

 [Theory]
 [InlineData("-20", 0)]
 [InlineData("250", 100)]
 [InlineData("66.5", 66.5)]
 [InlineData("12.5", 12.5)]
 public void APercentageIsClampedToTheBarItIsDrawnOn(string raw, double expected)
 {
  var json = "{\"month\":\"December 2026\",\"goalPercent\":" + raw + "}";

  Assert.Equal(expected, SupportCopy.ParseFeed(json).GoalPercent, 3);
  Assert.InRange(SupportCopy.ParseFeed(json).GoalPercent, 0, 100);
 }

 [Fact]
 public void AWholePercentagePrintsWithoutADecimalPoint()
 {
  var json = "{\"month\":\"December 2026\",\"goalPercent\":50}";

  Assert.Equal("50%", SupportCopy.Goal(December, SupportCopy.ParseFeed(json)).PercentText);
 }

 [Fact]
 public void KoFiIsTheOnlyWayToGive()
 {
  var option = Assert.Single(SupportCopy.Options);

  Assert.Equal("Ko-fi", option.Title);
  Assert.Equal("ko-fi.com/b4b6u", option.Detail);
  Assert.Equal("https://ko-fi.com/b4b6u", option.Url);
 }

 [Fact]
 public void TheFeedIsTheProjectsOwnSiteAndSaysHttps()
 {
  var feed = new Uri(SupportCopy.FeedUrl);

  Assert.Equal(Uri.UriSchemeHttps, feed.Scheme);
  Assert.Equal("getgungun.pages.dev", feed.Host);
  Assert.EndsWith("support.json", feed.AbsolutePath, StringComparison.Ordinal);
 }

 [Fact]
 public void ARealRunInventsNoSupporters()
 {
  Assert.Empty(SupportCopy.Supporters(demo: false));
  Assert.Empty(SupportCopy.Supporters(demo: false, SupportCopy.ParseFeed(Feed)));

  // A demo run is the one place sample names belong: it is already an invented workspace.
  Assert.NotEmpty(SupportCopy.Supporters(demo: true));
 }

 [Fact]
 public void SupportersAreTheNamesTheFeedPublishes()
 {
  var json = "{\"month\":\"December 2026\",\"goalPercent\":12,\"supporters\":[\" Ada \",\"\",\"mika\"]}";
  var names = SupportCopy.Supporters(demo: false, SupportCopy.ParseFeed(json));

  // Blank entries are a feed that left a row empty, not a supporter with no name.
  Assert.Equal(new[] { "Ada", "mika" }, names);
 }

 [Fact]
 public void TheNotesSayWhatTheMoneyDoesAndDoesNotBuy()
 {
  Assert.NotEmpty(SupportCopy.GoodToKnow);
  Assert.All(SupportCopy.GoodToKnow, note => Assert.False(string.IsNullOrWhiteSpace(note)));

  // The page must not imply that a donation unlocks anything: every feature is open source.
  Assert.Contains(SupportCopy.GoodToKnow, note => note.Contains("open source", StringComparison.OrdinalIgnoreCase));
  Assert.Contains(SupportCopy.GoodToKnow, note => note.Contains("paywall", StringComparison.Ordinal));
 }

 [Fact]
 public void TheMonthLabelFollowsTheCultureItIsPrintedIn()
 {
  var goal = SupportCopy.Goal(new DateTime(2027, 2, 1));

  // Spelled out in English whatever the machine's locale: the page's copy is English.
  Assert.Equal("February 2027", goal.MonthLabel);
 }
}