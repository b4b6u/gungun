using System;
using System.Collections.Generic;
using System.Globalization;

namespace Gungun.Localization;

/// <summary>The shapes of date and time the app writes on a screen, rather than in a file.</summary>
public enum DateShape
{
    /// <summary>"Monday 23 November": the tooltip over a day in the strip.</summary>
    LongDate,

    /// <summary>"Mon 23 Nov": the day a wrap-up belongs to, a task's added date.</summary>
    WeekdayDate,

    /// <summary>"Mon 23 Nov 2026": the headline date.</summary>
    FullDate,

    /// <summary>"23 Nov": a day on its own, with no weekday.</summary>
    DayMonth,

    /// <summary>"Mon": one column of the week, one bar of the chart.</summary>
    Weekday,

    /// <summary>"Monday": a weekday said in full, as a column heading or a read-back deadline.</summary>
    WeekdayLong,

    /// <summary>"3:05 PM": a clock time.</summary>
    Time,

    /// <summary>"3 PM": an hour with no minutes, as the wrap-up's timeline draws it.</summary>
    HourOnly,

    /// <summary>"Nov": a month on its own, as a week's heading or a narrow column draws it.</summary>
    Month,
}

/// <summary>
/// How one language writes a date: the pattern for each shape, and the culture the pattern's names
/// come from.
/// </summary>
/// <remarks>
/// A pattern on its own is not enough. "ddd" in the Japanese pattern still needs a Japanese weekday
/// name, and "MMMM" in the Russian one needs a genitive, so the culture travels with the pattern
/// rather than being left to whatever the machine happens to be set to. Both come from
/// <c>registry.json</c>, so a language's dates are part of the language rather than a branch in code.
///
/// The pattern is the language's own convention, not a translation of the English one: German writes
/// "23. Nov", Japanese writes "11月23日", and English writes "Nov 23". Reusing "ddd d MMM" with a
/// different culture produces "23 11月", which is why each shape is spelled out.
/// </remarks>
public sealed record DateFormats(
    string Culture,
    string LongDate,
    string WeekdayDate,
    string FullDate,
    string DayMonth,
    string Weekday,
    string WeekdayLong,
    string Time,
    string HourOnly,
    string Month)
{
    /// <summary>What every language falls back to, and what English uses.</summary>
    public static DateFormats English { get; } = new(
        "en-US",
        "dddd, MMMM d",
        "ddd, MMM d",
        "ddd, MMM d, yyyy",
        "MMM d",
        "ddd",
        "dddd",
        "h:mm tt",
        "h tt",
        "MMM");

    private static readonly Dictionary<string, CultureInfo> Cultures = new(StringComparer.OrdinalIgnoreCase);

    private static readonly object Gate = new();

    /// <summary>The culture these patterns read their names from, resolved once and cached.</summary>
    private CultureInfo Formatting
    {
        get
        {
            lock (Gate)
            {
                if (!Cultures.TryGetValue(Culture, out var culture))
                {
                    culture = Resolve(Culture);
                    Cultures[Culture] = culture;
                }

                return culture;
            }
        }
    }

    /// <summary>One date, written the way this language writes it.</summary>
    public string Format(DateShape shape, DateTime when) =>
        when.ToString(PatternFor(shape), Formatting);

    /// <summary>The same for a moment, which arrives from the calendar and the clips.</summary>
    public string Format(DateShape shape, DateTimeOffset when) => Format(shape, when.LocalDateTime);

    private string PatternFor(DateShape shape) => shape switch
    {
        DateShape.LongDate => LongDate,
        DateShape.WeekdayDate => WeekdayDate,
        DateShape.FullDate => FullDate,
        DateShape.DayMonth => DayMonth,
        DateShape.Weekday => Weekday,
        DateShape.WeekdayLong => WeekdayLong,
        DateShape.Time => Time,
        DateShape.Month => Month,
        _ => HourOnly,
    };

    /// <summary>
    /// A culture for a tag, or English when this machine has no data for it. A missing culture is not
    /// worth failing over: the pattern still draws a date, only with English month names.
    /// </summary>
    private static CultureInfo Resolve(string tag)
    {
        try
        {
            return CultureInfo.GetCultureInfo(string.IsNullOrWhiteSpace(tag) ? "en-US" : tag);
        }
        catch (CultureNotFoundException)
        {
            return CultureInfo.GetCultureInfo("en-US");
        }
    }
}

/// <summary>
/// The date on screen, in the language on screen. A one-line door so a view model writes
/// <c>Dates.When(DateShape.Time, when)</c> instead of reaching for a culture it would have to guess.
/// </summary>
public static class Dates
{
    /// <summary>One date, written the way the running language writes it.</summary>
    public static string When(DateShape shape, DateTime when) =>
        LocaleRegistry.Active.Formats.Format(shape, when);

    /// <summary>The same for a moment: clips and calendar events carry an offset.</summary>
    public static string When(DateShape shape, DateTimeOffset when) =>
        LocaleRegistry.Active.Formats.Format(shape, when);
}
