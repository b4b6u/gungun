using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Gungun.Services.Insights;

/// <summary>One day of the Insights window, as exported: planned, completed and focused minutes.</summary>
internal sealed record InsightsDay(DateOnly Date, int PlannedTasks, int CompletedTasks, int FocusMinutes);

/// <summary>
/// The last seven days of Insights, ready to serialize. Kept free of any XAML or database types so
/// the CSV and JSON writers are pure functions the tests can pin.
/// </summary>
internal sealed record InsightsReport(
    DateOnly WindowStart,
    DateOnly WindowEnd,
    int TotalCompleted,
    int PreviousCompleted,
    int PlannedTotal,
    int FocusMinutes,
    int ActiveDays,
    IReadOnlyList<InsightsDay> Days)
{
    /// <summary>The all-zero window for a profile that has no data yet.</summary>
    internal static InsightsReport Empty(DateOnly today)
    {
        var start = today.AddDays(-6);
        var days = Enumerable.Range(0, 7)
            .Select(offset => new InsightsDay(start.AddDays(offset), 0, 0, 0))
            .ToList();
        return new InsightsReport(start, today, 0, 0, 0, 0, 0, days);
    }
}

/// <summary>
/// Writes the Insights window as CSV (one row per day) or JSON (summary plus the same daily rows).
/// Dates are ISO <c>yyyy-MM-dd</c> and numbers are invariant, so a report opens the same way in any
/// spreadsheet or script; the text carries no UI labels, so one format serves every language.
/// </summary>
internal static class InsightsExport
{
    internal const string CsvHeader = "date,planned_tasks,completed_tasks,focus_minutes";

    private const string DateFormat = "yyyy-MM-dd";
    private const int FormatVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
    };

    internal static string ToCsv(InsightsReport report)
    {
        var builder = new StringBuilder();
        builder.Append(CsvHeader).Append('\n');

        foreach (var day in report.Days)
        {
            builder
                .Append(day.Date.ToString(DateFormat, CultureInfo.InvariantCulture))
                .Append(',')
                .Append(day.PlannedTasks.ToString(CultureInfo.InvariantCulture))
                .Append(',')
                .Append(day.CompletedTasks.ToString(CultureInfo.InvariantCulture))
                .Append(',')
                .Append(day.FocusMinutes.ToString(CultureInfo.InvariantCulture))
                .Append('\n');
        }

        return builder.ToString();
    }

    internal static string ToJson(InsightsReport report)
    {
        var payload = new
        {
            version = FormatVersion,
            window_start = report.WindowStart.ToString(DateFormat, CultureInfo.InvariantCulture),
            window_end = report.WindowEnd.ToString(DateFormat, CultureInfo.InvariantCulture),
            total_completed = report.TotalCompleted,
            previous_completed = report.PreviousCompleted,
            planned_total = report.PlannedTotal,
            focus_minutes = report.FocusMinutes,
            active_days = report.ActiveDays,
            days = report.Days.Select(day => new
            {
                date = day.Date.ToString(DateFormat, CultureInfo.InvariantCulture),
                planned_tasks = day.PlannedTasks,
                completed_tasks = day.CompletedTasks,
                focus_minutes = day.FocusMinutes,
            }).ToArray(),
        };

        return JsonSerializer.Serialize(payload, JsonOptions) + "\n";
    }

    /// <summary>Suggested file name without extension; the save picker appends the chosen one.</summary>
    internal static string SuggestedFileName(DateOnly ending) =>
        "gungun-insights-" + ending.ToString(DateFormat, CultureInfo.InvariantCulture);
}
