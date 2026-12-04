using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;

namespace Gungun.Settings;

/// <summary>One row of "Support Gungun": a title, the line under it, and where it goes.</summary>
/// <param name="Title">The platform's name, as the page prints it.</param>
/// <param name="Detail">The handle, printed under the title.</param>
/// <param name="Url">Where the row opens.</param>
public sealed record SupportOption(string Title, string Detail, string Url);

/// <summary>
/// What the website's static feed carries: the month the figures belong to, how full the Ko-fi
/// goal is, and the people who left a public name.
/// </summary>
/// <remarks>
/// Ko-fi has no public read API, so the figures are published as one small JSON file that is
/// rebuilt when the month's numbers change. Nothing is scraped from ko-fi.com: that page sits
/// behind a challenge a desktop app cannot answer, and a scraper would break without warning.
/// </remarks>
/// <param name="Month">The month the figures belong to, e.g. "December 2026".</param>
/// <param name="GoalPercent">How full the goal is, 0-100.</param>
/// <param name="Supporters">Public names from Ko-fi, in the order the feed lists them.</param>
public sealed record SupportSnapshot(string Month, double GoalPercent, IReadOnlyList<string> Supporters)
{
 /// <summary>What the page shows before the feed has ever been read, and when it cannot be.</summary>
 public static SupportSnapshot Empty { get; } =
 new(string.Empty, 0, Array.Empty<string>());
}

/// <summary>
/// The month's funding ask: what it costs to keep the releases coming, and how much of that came in.
/// </summary>
/// <param name="MonthLabel">The month the figures belong to, e.g. "November 2026".</param>
/// <param name="Title">The card's heading.</param>
/// <param name="Description">What the money is spent on, in one sentence.</param>
/// <param name="Percent">How full the goal is, as the feed publishes it.</param>
public sealed record SupportGoal(string MonthLabel, string Title, string Description, double Percent)
{
 /// <summary>How far along the month is, clamped to a bar that can only be drawn 0-100.</summary>
 public double Bar => double.IsNaN(Percent) ? 0 : Math.Clamp(Percent, 0, 100);

 /// <summary>
 /// The figure printed beside the bar: whole numbers stay whole, and one decimal is enough for
 /// "66.5%" without becoming a data readout.
 /// </summary>
 public string PercentText => Bar.ToString("0.#", CultureInfo.InvariantCulture) + "%";
}

/// <summary>
/// The support page's content: the month's goal, the way to give, the thank-you list and the
/// plain answers. Text and numbers only, so the page can be built in code and the figures tested.
/// </summary>
/// <remarks>
/// The figures are a claim about money, so they come from exactly one place: the feed the website
/// publishes at <see cref="FeedUrl"/>. The page never invents a percentage, and a feed that cannot
/// be read leaves the bar at zero rather than at the last number anybody liked.
/// </remarks>
public static class SupportCopy
{
 /// <summary>Where the published figures live. Static file on the project's own site.</summary>
 public const string FeedUrl = "https://getgungun.pages.dev/support.json";

 /// <summary>The one place to give, as the page prints it.</summary>
 public const string KofiUrl = "https://ko-fi.com/b4b6u";

 /// <summary>The month's ask, as the page prints it.</summary>
 public static SupportGoal Goal(DateTime today, SupportSnapshot? snapshot = null)
 {
 var feed = snapshot ?? SupportSnapshot.Empty;
 var month = string.IsNullOrWhiteSpace(feed.Month)
 ? today.ToString("MMMM yyyy", CultureInfo.InvariantCulture)
 : feed.Month.Trim();

 // The heading repeats the month's own word, taken from the label, so a feed built for
 // December does not print "November development goal" over December's numbers.
 var word = month.Split(' ')[0];

 return new SupportGoal(
 month,
 $"{word} development goal",
 "Monthly support pays for the code-signing certificate, the test machines and the hours each "
 + "release takes. The figure is a target, not a bill - anything over it goes to the next month.",
 feed.GoalPercent);
 }

 /// <summary>The ways to give, in the order the page lists them.</summary>
 public static IReadOnlyList<SupportOption> Options => new[]
 {
 new SupportOption("Ko-fi", "ko-fi.com/b4b6u", KofiUrl),
 };

 /// <summary>
 /// The thank-you list. A real run shows who has actually given; a demo run shows the sample
 /// set, because demo mode's whole point is that a screenshot has something in it.
 /// </summary>
 public static IReadOnlyList<string> Supporters(bool demo, SupportSnapshot? snapshot = null) => demo
 ? new[]
 {
 "Ada Lindqvist", "mika", "Jules P.", "pixelwren", "theo", "Sam Okafor", "rin",
 "Vera K.", "notacat", "Devon", "Mira", "hollowpine", "Tess", "Aksel B.", "quill",
 }
 : (snapshot ?? SupportSnapshot.Empty).Supporters;

 /// <summary>The plain answers under the list. No promises the app cannot keep.</summary>
 public static IReadOnlyList<string> GoodToKnow => new[]
 {
 "Gungun is a local app: tasks, notes, sessions and clips stay on this PC.",
 "Donations fund the work - the certificate, the machines, the hours. They buy nothing extra inside the app.",
 "Gungun is free and open source under the MIT licence. Every feature is included for everyone.",
 "Ko-fi is the only place to give. Nothing here is a paywall, and the monthly figure is only a target.",
 };

 /// <summary>
 /// Reads the published feed. Anything malformed, missing or out of range degrades to
 /// <see cref="SupportSnapshot.Empty"/> rather than to a made-up figure: a support page that
 /// cannot read its own numbers must say zero, not yesterday's.
 /// </summary>
 public static SupportSnapshot ParseFeed(string? json)
 {
 if (string.IsNullOrWhiteSpace(json))
 {
 return SupportSnapshot.Empty;
 }

 try
 {
 using var document = JsonDocument.Parse(json);
 if (document.RootElement.ValueKind != JsonValueKind.Object)
 {
 return SupportSnapshot.Empty;
 }

 var root = document.RootElement;
 var month = root.TryGetProperty("month", out var monthValue) &&
 monthValue.ValueKind == JsonValueKind.String
 ? monthValue.GetString() ?? string.Empty
 : string.Empty;

 var percent = 0d;
 if (root.TryGetProperty("goalPercent", out var percentValue))
 {
 if (percentValue.ValueKind == JsonValueKind.Number)
 {
 percent = percentValue.GetDouble();
 }
 else if (percentValue.ValueKind == JsonValueKind.String &&
 double.TryParse(
 percentValue.GetString(),
 NumberStyles.Float,
 CultureInfo.InvariantCulture,
 out var parsed))
 {
 percent = parsed;
 }
 }

 if (double.IsNaN(percent) || double.IsInfinity(percent))
 {
 percent = 0;
 }

 var supporters = new List<string>();
 if (root.TryGetProperty("supporters", out var list) && list.ValueKind == JsonValueKind.Array)
 {
 foreach (var entry in list.EnumerateArray())
 {
 if (entry.ValueKind != JsonValueKind.String)
 {
 continue;
 }

 var name = entry.GetString()?.Trim();
 if (!string.IsNullOrEmpty(name))
 {
 supporters.Add(name);
 }
 }
 }

 return new SupportSnapshot(month.Trim(), Math.Clamp(percent, 0, 100), supporters);
 }
 catch (JsonException)
 {
 return SupportSnapshot.Empty;
 }
 }
}