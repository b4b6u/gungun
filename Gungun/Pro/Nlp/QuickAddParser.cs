using System.Globalization;
using Gungun.Localization;
using System.Text.RegularExpressions;

namespace Gungun.Pro.Nlp;

/// <summary>
/// What a typed line turned into. <see cref="Title"/> is never empty: if the line was only a date
/// ("tomorrow"), the original text is kept so the task still says what it said.
/// </summary>
internal sealed record QuickAddResult(string Title, DateTime? Deadline, bool Matched);

/// <summary>A recognised phrase in the typed line, by character offset.</summary>
internal sealed record QuickSpan(int Start, int Length);

/// <summary>
/// Turns one line of plain English into a task with a deadline:
/// "Call the dentist tomorrow at 3pm", "Ship the release friday", "Read the paper in 2 days",
/// "Standup 9:15". Everything it does not recognise stays in the title, so a sentence that mentions
/// no time passes through untouched — a parser that eats half a task is worse than one that misses it.
///
/// Deliberately deterministic: every decision is taken against the <c>now</c> passed in, so the tests
/// do not care what day it is when they run.
/// </summary>
internal static class QuickAddParser
{
    private static readonly string[] Weekdays =
    {
        "sunday", "monday", "tuesday", "wednesday", "thursday", "friday", "saturday"
    };

    // Placed before the bare-time pattern so "at 3pm" is consumed with its preposition.
    private static readonly Regex AtTime = new(
        @"\b(?:at|@)\s*(\d{1,2})(?::(\d{2}))?\s*(am|pm)?\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex BareTime = new(
        @"\b(\d{1,2}):(\d{2})\s*(am|pm)?\b|\b(\d{1,2})\s*(am|pm)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex InDays = new(
        @"\bin\s+(\d{1,3})\s*(day|days|week|weeks)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex IsoDate = new(
        @"\bon\s+(\d{4})-(\d{2})-(\d{2})\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex SlashDate = new(
        @"\bon\s+(\d{1,2})/(\d{1,2})(?:/(\d{2,4}))?\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex NextWeekday = new(
        @"\b(?:next|on)\s+(sunday|monday|tuesday|wednesday|thursday|friday|saturday)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex BareWeekday = new(
        @"\b(sunday|monday|tuesday|wednesday|thursday|friday|saturday)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex RelativeDay = new(
        @"\b(today|tonight|tomorrow|tmrw|tmw)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>The hour a day-only phrase lands on: the end of a working day.</summary>
    private const int DayOnlyHour = 17;

    /// <summary>
    /// The patterns that describe *when* something happens, in the order the parser considers them.
    /// Used for the live highlight, so the words shown in green are the words the parser will take.
    /// </summary>
    private static readonly Regex[] SpanPatterns =
    {
        RelativeDay, InDays, IsoDate, SlashDate, NextWeekday, BareWeekday, AtTime, BareTime,
    };

    /// <summary>
    /// The spans of a typed line that read as a date or a time, merged where patterns overlap
    /// ("at 5pm" also contains "5pm"). Empty for an ordinary sentence, which is what keeps a task
    /// called "Read the paper" from being decorated.
    /// </summary>
    internal static IReadOnlyList<QuickSpan> PreviewSpans(string? input)
    {
        var text = input ?? string.Empty;
        if (text.Length == 0)
        {
            return Array.Empty<QuickSpan>();
        }

        var found = new List<QuickSpan>();
        foreach (var pattern in SpanPatterns)
        {
            foreach (Match match in pattern.Matches(text))
            {
                if (match.Length > 0)
                {
                    found.Add(new QuickSpan(match.Index, match.Length));
                }
            }
        }

        return Merge(found);
    }

    private static IReadOnlyList<QuickSpan> Merge(List<QuickSpan> spans)
    {
        if (spans.Count == 0)
        {
            return Array.Empty<QuickSpan>();
        }

        spans.Sort((left, right) => left.Start.CompareTo(right.Start));

        var merged = new List<QuickSpan> { spans[0] };
        foreach (var span in spans.Skip(1))
        {
            var last = merged[^1];
            if (span.Start <= last.Start + last.Length)
            {
                var end = Math.Max(last.Start + last.Length, span.Start + span.Length);
                merged[^1] = new QuickSpan(last.Start, end - last.Start);
                continue;
            }

            merged.Add(span);
        }

        return merged;
    }

    /// <summary>
    /// How a parsed deadline reads back to the person who typed it: "Tomorrow · 17:00",
    /// "Friday · 09:15", "12 Dec · 17:00".
    /// </summary>
    internal static string Describe(DateTime deadline, DateTime now)
    {
        var days = (deadline.Date - now.Date).Days;
        var day = days switch
        {
            0 => Strings.Get("common.today", "Today"),
            1 => Strings.Get("common.tomorrow", "Tomorrow"),
            -1 => Strings.Get("common.yesterday", "Yesterday"),
            _ when days > 1 && days < 7 => Dates.When(DateShape.WeekdayLong, deadline),
            _ => Dates.When(DateShape.DayMonth, deadline),
        };

        return day + " \u00b7 " + Dates.When(DateShape.Time, deadline);
    }

    internal static QuickAddResult Parse(string? input, DateTime now)
    {
        var original = (input ?? string.Empty).Trim();
        if (original.Length == 0)
        {
            return new QuickAddResult(string.Empty, null, false);
        }

        var working = original;
        DateTime? date = null;
        TimeSpan? time = null;
        var matched = false;

        // Date first: the day decides which year a bare "12/12" belongs to.
        if (TryTake(RelativeDay, ref working, out var relative))
        {
            matched = true;
            var word = relative.Groups[1].Value.ToLowerInvariant();
            date = word switch
            {
                "today" => now.Date,
                "tonight" => now.Date,
                "tomorrow" or "tmrw" or "tmw" => now.Date.AddDays(1),
                _ => (DateTime?)null,
            };

            if (word == "tonight")
            {
                time = new TimeSpan(19, 0, 0);
            }
        }
        else if (TryTake(InDays, ref working, out var inMatch))
        {
            matched = true;
            var amount = int.Parse(inMatch.Groups[1].Value, CultureInfo.InvariantCulture);
            var unit = inMatch.Groups[2].Value.ToLowerInvariant();
            date = now.Date.AddDays(unit.StartsWith("week", StringComparison.Ordinal) ? amount * 7 : amount);
        }
        else if (TryTake(IsoDate, ref working, out var iso))
        {
            matched = true;
            date = TryBuildDate(iso.Groups[1].Value, iso.Groups[2].Value, iso.Groups[3].Value) ?? now.Date;
        }
        else if (TryTake(SlashDate, ref working, out var slash))
        {
            matched = true;
            var month = int.Parse(slash.Groups[1].Value, CultureInfo.InvariantCulture);
            var dayOfMonth = int.Parse(slash.Groups[2].Value, CultureInfo.InvariantCulture);
            var year = slash.Groups[3].Success
                ? ExpandYear(int.Parse(slash.Groups[3].Value, CultureInfo.InvariantCulture))
                : now.Year;
            var candidate = TryBuildDate(year.ToString(CultureInfo.InvariantCulture),
                month.ToString("00", CultureInfo.InvariantCulture),
                dayOfMonth.ToString("00", CultureInfo.InvariantCulture));

            // A bare 12/12 that already passed this year means next year.
            if (candidate is { } found && found.Date < now.Date && !slash.Groups[3].Success)
            {
                candidate = TryBuildDate((now.Year + 1).ToString(CultureInfo.InvariantCulture),
                    month.ToString("00", CultureInfo.InvariantCulture),
                    dayOfMonth.ToString("00", CultureInfo.InvariantCulture));
            }

            date = candidate ?? now.Date;
        }
        else if (TryTake(NextWeekday, ref working, out var nextDay))
        {
            matched = true;
            date = UpcomingWeekday(nextDay.Groups[1].Value, now, includeToday: false);
        }
        else if (TryTake(BareWeekday, ref working, out var bareDay))
        {
            matched = true;
            date = UpcomingWeekday(bareDay.Groups[1].Value, now, includeToday: false);
        }

        // Then the clock.
        if (TryTake(AtTime, ref working, out var at))
        {
            matched = true;
            time = BuildTime(at.Groups[1].Value, at.Groups[2].Success ? at.Groups[2].Value : null,
                at.Groups[3].Success ? at.Groups[3].Value : null);
        }
        else if (TryTake(BareTime, ref working, out var bare))
        {
            matched = true;
            time = bare.Groups[1].Success
                ? BuildTime(bare.Groups[1].Value, bare.Groups[2].Value,
                    bare.Groups[3].Success ? bare.Groups[3].Value : null)
                : BuildTime(bare.Groups[4].Value, null, bare.Groups[5].Value);
        }

        DateTime? deadline = null;
        if (date is { } day)
        {
            deadline = day.Date + (time ?? new TimeSpan(DayOnlyHour, 0, 0));
        }
        else if (time is { } clock)
        {
            // A bare time already gone today means the same time tomorrow.
            var today = now.Date + clock;
            deadline = today <= now ? today.AddDays(1) : today;
        }

        var title = CleanUp(working);
        if (title.Length == 0)
        {
            title = original;
        }

        return new QuickAddResult(title, deadline, matched);
    }

    private static bool TryTake(Regex pattern, ref string text, out Match match)
    {
        match = pattern.Match(text);
        if (!match.Success)
        {
            return false;
        }

        text = (text[..match.Index] + " " + text[(match.Index + match.Length)..]).Trim();
        return true;
    }

    private static TimeSpan? BuildTime(string hourText, string? minuteText, string? meridiem)
    {
        if (!int.TryParse(hourText, CultureInfo.InvariantCulture, out var hour))
        {
            return null;
        }

        var minute = 0;
        if (minuteText is not null && !int.TryParse(minuteText, CultureInfo.InvariantCulture, out minute))
        {
            return null;
        }

        var pm = meridiem is not null && meridiem.Equals("pm", StringComparison.OrdinalIgnoreCase);
        var am = meridiem is not null && meridiem.Equals("am", StringComparison.OrdinalIgnoreCase);

        if (pm && hour < 12)
        {
            hour += 12;
        }
        else if (am && hour == 12)
        {
            hour = 0;
        }
        else if (!pm && !am && hour <= 7)
        {
            // "3" in a work context means after lunch; "15" already speaks for itself.
            hour += 12;
        }

        if (hour is < 0 or > 23 || minute is < 0 or > 59)
        {
            return null;
        }

        return new TimeSpan(hour, minute, 0);
    }

    private static int ExpandYear(int year) => year < 100 ? 2000 + year : year;

    private static DateTime? TryBuildDate(string year, string month, string day)
    {
        if (!int.TryParse(year, CultureInfo.InvariantCulture, out var y) ||
            !int.TryParse(month, CultureInfo.InvariantCulture, out var m) ||
            !int.TryParse(day, CultureInfo.InvariantCulture, out var d))
        {
            return null;
        }

        if (m is < 1 or > 12 || d < 1 || d > DateTime.DaysInMonth(y, m))
        {
            return null;
        }

        return new DateTime(y, m, d);
    }

    private static DateTime UpcomingWeekday(string name, DateTime now, bool includeToday)
    {
        var target = Array.IndexOf(Weekdays, name.ToLowerInvariant());
        if (target < 0)
        {
            return now.Date;
        }

        // Days until the target weekday, counting forward from today.
        var delta = (target - (int)now.DayOfWeek + 7) % 7;
        if (delta == 0 && !includeToday)
        {
            delta = 7;
        }

        return now.Date.AddDays(delta);
    }

    private static string CleanUp(string text) =>
        Regex.Replace(text, @"\s{2,}", " ").Trim(' ', ',', '.', '-', ':', ';');
}
