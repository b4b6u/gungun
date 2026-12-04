using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Gungun.Services.Calendar;

using Gungun.Localization;
namespace Gungun.ViewModels;

/// <summary>Display projection of one linked-calendar event, plus its reminder state.</summary>
public sealed class CalendarEventRow : ObservableObject
{
    private static readonly SolidColorBrush BellMuted =
        new(global::Windows.UI.Color.FromArgb(0x8A, 0x1B, 0x24, 0x1C));

    private static readonly SolidColorBrush BellArmed =
        new(global::Windows.UI.Color.FromArgb(0xFF, 0xB4, 0x53, 0x09));

    private int? _leadMinutes;

    public CalendarEventRow(CalendarEvent source, int? leadMinutes)
    {
        Id = source.Id;
        Start = source.Start;
        End = source.End;
        RangeText = $"{source.Start:h:mm} – {source.End:h:mm}";
        Subject = source.Subject;
        Location = source.Location;
        Meeting = MeetingLinks.Detect(source.Subject, source.Location, source.Notes);
        IsNow = source.Start <= DateTimeOffset.Now && source.End > DateTimeOffset.Now;
        _leadMinutes = leadMinutes;
    }

    public string Id { get; }

    public DateTimeOffset Start { get; }

    public DateTimeOffset End { get; }

    public string RangeText { get; }

    public string Subject { get; }

    public string Location { get; }

    public Visibility LocationVisibility =>
        string.IsNullOrWhiteSpace(Location) ? Visibility.Collapsed : Visibility.Visible;

    public bool IsNow { get; }

    /// <summary>The meeting behind this event, when its text names one.</summary>
    public MeetingLink? Meeting { get; }

    public string JoinLabel => Meeting?.JoinLabel ?? Loc.T("calendar.join-meeting", "Join meeting");

    /// <summary>True only in the five minutes before the start, and until it ends.</summary>
    public bool ShouldOfferJoin =>
        Meeting is not null && MeetingLinks.ShouldOfferJoin(Start, End, DateTimeOffset.Now);

    /// <summary>"Starts in 5 min · 7:50 PM", or "Started at 7:50 PM" once it is under way.</summary>
    public string StartsInText
    {
        get
        {
            var now = DateTimeOffset.Now;
            var label = Dates.When(DateShape.Time, Start.ToLocalTime());
            var minutes = (int)Math.Ceiling((Start - now).TotalMinutes);

            return minutes > 0
                ? Loc.T("calendar.starts-in", "Starts in {minutes} min · {time}", new { minutes, time = label })
                : Loc.T("calendar.started-at", "Started at {time}", new { time = label });
        }
    }

    /// <summary>Minutes before the start the reminder fires; null when none is armed.</summary>
    public int? LeadMinutes
    {
        get => _leadMinutes;
        set
        {
            if (_leadMinutes == value)
            {
                return;
            }

            _leadMinutes = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasReminder));
            OnPropertyChanged(nameof(ReminderForeground));
            OnPropertyChanged(nameof(ReminderHint));
        }
    }

    public bool HasReminder => _leadMinutes.HasValue;

    public Brush ReminderForeground => HasReminder ? BellArmed : BellMuted;

    public string ReminderHint => _leadMinutes switch
    {
        null => Loc.T("calendar.reminder-add", "Add a reminder"),
        0 => Loc.T("calendar.reminder-at-start", "Reminder at the start"),
        _ => Loc.T("calendar.reminder-before", "Reminder {minutes} min before", new { minutes = _leadMinutes }),
    };
}
