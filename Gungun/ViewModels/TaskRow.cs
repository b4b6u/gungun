using System.Globalization;
using Gungun.Data.Entities;
using Gungun.Services;
using Gungun.Services.Tasks;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using Windows.UI.Text;

using Gungun.Localization;
namespace Gungun.ViewModels;

/// <summary>
/// Observable projection of a <see cref="WorkspaceTask"/>. Completion state is pushed straight
/// through to the entity so "toggle the ring" and "persist" can never disagree. The brush and
/// opacity members exist so the row can be styled declaratively without value converters.
/// </summary>
public sealed class TaskRow : ObservableObject
{
    private bool _isCompleted;

    public TaskRow(WorkspaceTask model)
    {
        Model = model;
        _isCompleted = model.IsCompleted;
    }

    /// <summary>Raised when the user flips completion, so the owner can persist and re-sort.</summary>
    public event EventHandler? CompletionChanged;

    public WorkspaceTask Model { get; }

    public Guid Id => Model.Id;

    public string Title => Model.Title;

    public bool IsCompleted
    {
        get => _isCompleted;
        set
        {
            if (!SetProperty(ref _isCompleted, value))
            {
                return;
            }

            Model.IsCompleted = value;
            Model.CompletedAt = value ? DateTime.Now : null;
            OnPropertyChanged(nameof(ContentOpacity));
            OnPropertyChanged(nameof(TitleDecorations));
            OnPropertyChanged(nameof(MetaText));
            OnPropertyChanged(nameof(CheckFillOpacity));
            OnPropertyChanged(nameof(CheckGlyphOpacity));
            CompletionChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Dims completed rows without needing a converter.</summary>
    public double ContentOpacity => _isCompleted ? 0.5 : 1.0;

    public TextDecorations TitleDecorations =>
        _isCompleted ? TextDecorations.Strikethrough : TextDecorations.None;

    public string MetaText
    {
        get
        {
            if (_isCompleted)
            {
                return "Done";
            }

            // The deadline has its own chip under the title, so this line does not repeat it.
            var meta = Loc.T("taskrow.added", "Added {date}", new { date = Dates.When(DateShape.WeekdayDate, Model.CreatedAt) });

            // Priority and category have their own marks on the row now, so this line says only
            // when the task was added and leaves the rest to the chips.
            return meta;
        }
    }

    public Visibility MetaVisibility => Visibility.Visible;

    /// <summary>The date chip on the row: the deadline, short enough to sit under the title.</summary>
    public string DueChip => Model.Deadline is { } deadline
        ? Dates.When(DateShape.WeekdayDate, deadline) + " · " + Dates.When(DateShape.Time, deadline)
        : string.Empty;

    public Visibility DueChipVisibility =>
        Model.Deadline is null ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>One capacity block: a full default-length focus session.</summary>
    public const int BlockMinutes = FocusBlocks.MinutesPerBlock;

    /// <summary>"Focused · 45 min · 1/2", or the prompt to choose a length.</summary>
    public string FocusText
    {
        get
        {
            if (Model.FocusMinutes is not { } minutes)
            {
                return Loc.T("taskrow.focus-time", "Focus time");
            }

            var label = Loc.T("taskrow.focused", "Focused {minutes}m", new { minutes });

            // The fraction is only worth showing once there is an estimate to measure against.
            return FocusBlocks.HasProgress(DoneBlocks) ? $"{label} · {DoneBlocks}/{TargetBlocks}" : label;
        }
    }

    public int DoneBlocks => FocusBlocks.Done(Model.FocusMinutesDone, TargetBlocks);

    public int TargetBlocks => FocusBlocks.Target(Model.FocusMinutes);

    /// <summary>Sets the logged focus time outright, for imports and automated clients.</summary>
    public bool SetFocusDone(int minutes)
    {
        var value = Math.Max(0, minutes);

        if (Model.FocusMinutesDone == value)
        {
            return false;
        }

        Model.FocusMinutesDone = value;
        OnPropertyChanged(nameof(FocusText));
        return true;
    }

    /// <summary>Credits a finished session; returns true when the figure changed.</summary>
    public bool AddFocusMinutes(int minutes)
    {
        if (minutes <= 0)
        {
            return false;
        }

        Model.FocusMinutesDone += minutes;
        OnPropertyChanged(nameof(FocusText));
        return true;
    }

    public bool HasFocusMinutes => Model.FocusMinutes is not null;

    public double FocusOpacity => HasFocusMinutes ? 1.0 : 0.5;

    public void ApplyFocusMinutes(int? minutes)
    {
        Model.FocusMinutes = minutes;
        OnPropertyChanged(nameof(FocusText));
        OnPropertyChanged(nameof(HasFocusMinutes));
        OnPropertyChanged(nameof(FocusOpacity));
    }

    /// <summary>"Daily", "Weekly"... shown beside the repeat glyph. Empty when the task is one-off.</summary>
    public string RepeatText
    {
        get
        {
            if (!IsRepeating)
            {
                return string.Empty;
            }

            var key = RecurrenceRules.DescribeKey(Model.RRule);
            var english = RecurrenceRules.Describe(Model.RRule);
            return key.Length > 0 ? Loc.T(key, english) : english;
        }
    }

    public bool IsRepeating => !string.IsNullOrWhiteSpace(Model.RRule);

    /// <summary>A live loop reads in ink; an inactive one is only the offer of a loop.</summary>
    public double RepeatOpacity => IsRepeating ? 1.0 : 0.45;

    public Visibility RepeatTextVisibility =>
        IsRepeating ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>
    /// The offer of a loop, which lives with the row's actions. The meta row shows a loop that is
    /// set, so the offer only stands in while there is nothing to read - two of them side by side
    /// would cost the chips a line and make every row taller than its words.
    /// </summary>
    public Visibility RepeatAffordanceVisibility =>
        IsRepeating ? Visibility.Collapsed : Visibility.Visible;

    public void ApplyRepeat(string? rrule)
    {
        Model.RRule = rrule;
        OnPropertyChanged(nameof(RepeatText));
        OnPropertyChanged(nameof(IsRepeating));
        OnPropertyChanged(nameof(RepeatOpacity));
        OnPropertyChanged(nameof(RepeatTextVisibility));
        OnPropertyChanged(nameof(RepeatAffordanceVisibility));
    }

    /// <summary>The time under the bell, or an empty string when no reminder is set.</summary>
    public string ReminderText => Model.ReminderAt is { } at ? ReminderTiming.Label(at) : string.Empty;

    public bool HasReminder => Model.ReminderAt is not null;

    public Visibility ReminderVisibility => HasReminder ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>The bell that offers a reminder, shown only while there is no time under it.</summary>
    public Visibility ReminderAffordanceVisibility =>
        HasReminder ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>A set reminder reads in ink; an unset one is only the offer of a bell.</summary>
    public double ReminderGlyphOpacity => HasReminder ? 1.0 : 0.45;

    public void ApplyReminder(DateTime? at)
    {
        Model.ReminderAt = at;
        OnPropertyChanged(nameof(ReminderText));
        OnPropertyChanged(nameof(HasReminder));
        OnPropertyChanged(nameof(ReminderVisibility));
        OnPropertyChanged(nameof(ReminderAffordanceVisibility));
        OnPropertyChanged(nameof(ReminderGlyphOpacity));
        OnPropertyChanged(nameof(MetaText));
    }

    /// <summary>The category chip's label, or null when the task is unfiled.</summary>
    public string? CategoryName { get; private set; }

    /// <summary>Index into the chip tones; -1 when unfiled.</summary>
    public int CategoryColour { get; private set; } = -1;

    public string CategoryBadge => CategoryName ?? string.Empty;

    public Visibility CategoryVisibility =>
        CategoryName is null ? Visibility.Collapsed : Visibility.Visible;

    public char CategoryGlyph { get; private set; }

    public string CategoryGlyphText => CategoryGlyph == '\0'
        ? string.Empty
        : CategoryGlyph.ToString();

    public void ApplyCategory(Guid? id, string? name, int colour, char glyph)
    {
        Model.CategoryId = id;
        CategoryName = name;
        CategoryColour = colour;
        CategoryGlyph = glyph;
        OnPropertyChanged(nameof(CategoryName));
        OnPropertyChanged(nameof(CategoryBadge));
        OnPropertyChanged(nameof(CategoryGlyphText));
        OnPropertyChanged(nameof(CategoryVisibility));
        OnPropertyChanged(nameof(MetaText));
    }

    /// <summary>Only Immediate and High carry a flag; the rest stay quiet on the row.</summary>
    public Visibility PriorityFlagVisibility =>
        PriorityRules.ShowsFlag(Model.Priority) ? Visibility.Visible : Visibility.Collapsed;

    public string PriorityLabel => PriorityRules.Label(Model.Priority);

    public Brush PriorityFlagBrush =>
        ThemeBrushes.Of(PriorityRules.BrushKey(Model.Priority), Microsoft.UI.ColorHelper.FromArgb(255, 226, 84, 84));

    public void ApplyPriority(TaskPriority priority)
    {
        Model.Priority = priority;
        OnPropertyChanged(nameof(PriorityFlagVisibility));
        OnPropertyChanged(nameof(PriorityLabel));
        OnPropertyChanged(nameof(PriorityFlagBrush));
        OnPropertyChanged(nameof(MetaText));
    }

    /// <summary>Re-reads the deadline after a drag, without rebuilding the row.</summary>
    public void RefreshDeadline()
    {
        OnPropertyChanged(nameof(MetaText));
        OnPropertyChanged(nameof(IsOverdue));
        OnPropertyChanged(nameof(DueChip));
        OnPropertyChanged(nameof(DueChipVisibility));
    }

    /// <summary>
    /// The disc behind the tick. Its fill and the ring around it are palette brushes rather than a
    /// colour of this class's own, so a deep palette gets a light disc instead of a dark green one
    /// that disappears into the card - and the tick follows the same polarity.
    /// </summary>
    public double CheckFillOpacity => _isCompleted ? 1 : 0;

    public double CheckGlyphOpacity => _isCompleted ? 1 : 0;

    public bool IsOverdue => Model.Deadline is { } deadline && deadline < DateTime.Now && !_isCompleted;
}
