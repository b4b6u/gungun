using Gungun.Localization;

namespace Gungun.Wrap;

/// <summary>
/// One block on the wrap-up's tomorrow timeline: when it starts and how long it runs. Kept free of
/// WinUI so the snapping and clamping can be tested without a window; the view draws it, and the
/// times are written back to the task as its deadline and focus minutes.
/// </summary>
public sealed class TomorrowBlock
{
    /// <summary>Every adjustment lands on a quarter hour.</summary>
    public const int StepMinutes = 15;

    public const int MinMinutes = 15;

    public const int MaxMinutes = 120;

    /// <summary>The ruler runs from 06:00 to 22:00; a block may not leave it.</summary>
    public const int DayStartMinutes = 6 * 60;

    public const int DayEndMinutes = 22 * 60;

    public static readonly int[] Lengths = { 15, 30, 45, 60, 75, 90, 105, 120 };

    public TomorrowBlock(DateTime start, int minutes)
    {
        Start = Snap(start);
        Minutes = Clamp(minutes);
    }

    public DateTime Start { get; private set; }

    public int Minutes { get; private set; }

    public DateTime End => Start.AddMinutes(Minutes);

    /// <summary>Minutes past midnight of the start, which is what the ruler measures.</summary>
    public int StartMinutes => (Start.Hour * 60) + Start.Minute;

    /// <summary>"9:15 AM".</summary>
    public string StartLabel => Dates.When(DateShape.Time, Start);

    /// <summary>"9:15 AM – 10:00 AM".</summary>
    public string RangeLabel => $"{StartLabel} – {End:h:mm tt}";

    /// <summary>"45 min".</summary>
    public string LengthLabel => $"{Minutes} min";

    /// <summary>Moves the block to a clock time, snapped and kept inside the ruler.</summary>
    public void MoveTo(DateTime start) => Start = ClampStart(Snap(start));

    /// <summary>Moves the block to a minute of the day, which is what a drag measures.</summary>
    public void MoveToMinutes(int minutesOfDay) => Start = ClampStart(Snap(TimeOf(minutesOfDay)));

    public void SetMinutes(int minutes) => Minutes = Clamp(minutes);

    /// <summary>What a length typed or picked anywhere in the app becomes.</summary>
    public static int Clamp(int minutes) => Math.Clamp(RoundToStep(minutes), MinMinutes, MaxMinutes);

    /// <summary>What a start dragged anywhere in the app becomes.</summary>
    public static DateTime Snap(DateTime at) =>
        at.Date.AddMinutes(RoundToStep((at.Hour * 60) + at.Minute));

    /// <summary>The default plan: the first block at 09:00, the rest stacked behind it.</summary>
    public static TomorrowBlock Default(DateTime tomorrow, int index, int minutes) =>
        new(tomorrow.Date.AddHours(9).AddMinutes(index * 60), minutes);

    /// <summary>The 06:00–22:00 slots a picker offers, in order.</summary>
    public static IReadOnlyList<string> Slots()
    {
        var slots = new List<string>();
        for (var minutes = DayStartMinutes; minutes <= DayEndMinutes; minutes += StepMinutes)
        {
            slots.Add(Dates.When(DateShape.Time, DateTime.Today.AddMinutes(minutes)));
        }

        return slots;
    }

    /// <summary>Where a start time sits in <see cref="Slots"/>.</summary>
    public static int SlotIndex(DateTime start)
    {
        var minutes = Math.Clamp((start.Hour * 60) + start.Minute, DayStartMinutes, DayEndMinutes);
        return (minutes - DayStartMinutes) / StepMinutes;
    }

    private static DateTime TimeOf(int minutesOfDay)
    {
        var clamped = Math.Clamp(minutesOfDay, DayStartMinutes, DayEndMinutes);
        return DateTime.Today.AddMinutes(clamped);
    }

    /// <summary>
    /// Keeps the whole block on the ruler: the start cannot come so late that the block would run
    /// past 22:00, because a block that cannot be seen is not a plan.
    /// </summary>
    private DateTime ClampStart(DateTime start)
    {
        var latest = DayEndMinutes - Minutes;
        var minutes = Math.Clamp((start.Hour * 60) + start.Minute, DayStartMinutes, Math.Max(DayStartMinutes, latest));

        // The block keeps its own day: a drag measures a time of day, not a date.
        return Start.Date.AddMinutes(minutes);
    }

    private static int RoundToStep(int minutes) =>
        (int)Math.Round(minutes / (double)StepMinutes, MidpointRounding.AwayFromZero) * StepMinutes;
}
