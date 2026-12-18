using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using Gungun.Services.Insights;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The Insights export: CSV is one header plus one row per day with ISO dates and invariant
/// numbers; JSON carries the same days and the summary the card shows.
/// </summary>
public sealed class InsightsExportTests
{
    private static InsightsReport SampleReport()
    {
        var start = new DateOnly(2026, 12, 12);
        var days = new List<InsightsDay>();
        for (var i = 0; i < 7; i++)
        {
            days.Add(new InsightsDay(start.AddDays(i), PlannedTasks: i, CompletedTasks: i % 3, FocusMinutes: i * 10));
        }

        return new InsightsReport(
            start,
            new DateOnly(2026, 12, 18),
            TotalCompleted: 9,
            PreviousCompleted: 4,
            PlannedTotal: 21,
            FocusMinutes: 210,
            ActiveDays: 5,
            days);
    }

    [Fact]
    public void CsvHasTheHeaderThenOneRowPerDay()
    {
        var csv = InsightsExport.ToCsv(SampleReport());
        var lines = csv.Split('\n');

        Assert.Equal("date,planned_tasks,completed_tasks,focus_minutes", lines[0]);
        Assert.Equal(9, lines.Length);
        Assert.Equal(string.Empty, lines[^1]);
        Assert.Equal("2026-12-12,0,0,0", lines[1]);
        Assert.Equal("2026-12-17,5,2,50", lines[6]);
        Assert.Equal("2026-12-18,6,0,60", lines[7]);
        Assert.DoesNotContain("\r", csv);
    }

    [Fact]
    public void CsvUsesInvariantNumbersEvenUnderAnotherCulture()
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            var csv = InsightsExport.ToCsv(SampleReport());
            Assert.Contains("2026-12-17,5,2,50\n", csv);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void JsonCarriesTheSummaryAndEveryDay()
    {
        var json = InsightsExport.ToJson(SampleReport());
        Assert.EndsWith("\n", json);

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        Assert.Equal(1, root.GetProperty("version").GetInt32());
        Assert.Equal("2026-12-12", root.GetProperty("window_start").GetString());
        Assert.Equal("2026-12-18", root.GetProperty("window_end").GetString());
        Assert.Equal(9, root.GetProperty("total_completed").GetInt32());
        Assert.Equal(4, root.GetProperty("previous_completed").GetInt32());
        Assert.Equal(21, root.GetProperty("planned_total").GetInt32());
        Assert.Equal(210, root.GetProperty("focus_minutes").GetInt32());
        Assert.Equal(5, root.GetProperty("active_days").GetInt32());

        var days = root.GetProperty("days");
        Assert.Equal(7, days.GetArrayLength());
        Assert.Equal("2026-12-12", days[0].GetProperty("date").GetString());
        Assert.Equal(0, days[0].GetProperty("planned_tasks").GetInt32());
        Assert.Equal("2026-12-18", days[6].GetProperty("date").GetString());
        Assert.Equal(6, days[6].GetProperty("planned_tasks").GetInt32());
        Assert.Equal(0, days[6].GetProperty("completed_tasks").GetInt32());
        Assert.Equal(60, days[6].GetProperty("focus_minutes").GetInt32());
    }

    [Fact]
    public void AnEmptyReportStillExportsSevenZeroDays()
    {
        var report = InsightsReport.Empty(new DateOnly(2026, 12, 18));

        Assert.Equal(new DateOnly(2026, 12, 12), report.WindowStart);
        Assert.Equal(new DateOnly(2026, 12, 18), report.WindowEnd);
        Assert.Equal(7, report.Days.Count);
        Assert.All(report.Days, day =>
        {
            Assert.Equal(0, day.PlannedTasks);
            Assert.Equal(0, day.CompletedTasks);
            Assert.Equal(0, day.FocusMinutes);
        });
        Assert.Equal(9, InsightsExport.ToCsv(report).Split('\n').Length);

        using var document = JsonDocument.Parse(InsightsExport.ToJson(report));
        Assert.Equal(0, document.RootElement.GetProperty("total_completed").GetInt32());
        Assert.Equal(7, document.RootElement.GetProperty("days").GetArrayLength());
    }

    [Fact]
    public void SuggestedFileNameIsTheEndDateWithNoExtension()
    {
        Assert.Equal("gungun-insights-2026-12-18", InsightsExport.SuggestedFileName(new DateOnly(2026, 12, 18)));
    }
}
