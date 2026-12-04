using Gungun.Data.Entities;
using Gungun.Pro.Categories;
using Gungun.Services.Tasks;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// Priority and the orders the tasks card can be read in. The enum's numbering is schema, so the
/// sort is asserted against it rather than against whatever the UI happens to show first.
/// </summary>
public sealed class PriorityAndSortingTests
{
    private static readonly DateTime Day = new(2026, 11, 16, 9, 0, 0);

    private static SortKey Key(
        TaskPriority priority = TaskPriority.Medium,
        int? dueInDays = null,
        string? category = null,
        bool done = false,
        int createdInDays = 0) =>
        new(done, priority, dueInDays is null ? null : Day.AddDays(dueInDays.Value), category, Day.AddDays(createdInDays));

    [Fact]
    public void TheFourLevelsKeepTheirNumbers()
    {
        Assert.Equal(0, (int)TaskPriority.Immediate);
        Assert.Equal(1, (int)TaskPriority.High);
        Assert.Equal(2, (int)TaskPriority.Medium);
        Assert.Equal(3, (int)TaskPriority.Low);
    }

    [Fact]
    public void OnlyTheUrgentLevelsShowAFlag()
    {
        Assert.True(PriorityRules.ShowsFlag(TaskPriority.Immediate));
        Assert.True(PriorityRules.ShowsFlag(TaskPriority.High));
        Assert.False(PriorityRules.ShowsFlag(TaskPriority.Medium));
        Assert.False(PriorityRules.ShowsFlag(TaskPriority.Low));
    }

    [Fact]
    public void HighAndImmediateShareTheRedFlag()
    {
        Assert.Equal("GungunDangerBrush", PriorityRules.BrushKey(TaskPriority.Immediate));
        Assert.Equal("GungunDangerBrush", PriorityRules.BrushKey(TaskPriority.High));
        Assert.NotEqual(PriorityRules.BrushKey(TaskPriority.Medium), PriorityRules.BrushKey(TaskPriority.Low));
    }

    [Fact]
    public void LabelsAndWordsRoundTrip()
    {
        Assert.Equal("Immediate", PriorityRules.Label(PriorityRules.Parse("urgent")!.Value));
        Assert.Equal(TaskPriority.High, PriorityRules.Parse("HIGH"));
        Assert.Equal(TaskPriority.Low, PriorityRules.Parse("someday"));
        Assert.Null(PriorityRules.Parse("banana"));
        Assert.Null(PriorityRules.Parse(null));
    }

    [Fact]
    public void PriorityOrderPutsImmediateFirst()
    {
        var keys = new[]
        {
            Key(TaskPriority.Low),
            Key(TaskPriority.Immediate),
            Key(TaskPriority.Medium),
            Key(TaskPriority.High),
        };

        var ordered = TaskSorting.Apply(keys, TaskSortMode.Priority, key => key);

        Assert.Equal(
            new[] { TaskPriority.Immediate, TaskPriority.High, TaskPriority.Medium, TaskPriority.Low },
            ordered.Select(key => key.Priority));
    }

    [Fact]
    public void FinishedWorkSitsAtTheBottomWhateverTheMode()
    {
        var keys = new[]
        {
            Key(TaskPriority.Immediate, done: true),
            Key(TaskPriority.Low),
            Key(TaskPriority.Medium, done: true),
            Key(TaskPriority.High),
        };

        foreach (var mode in TaskSorting.All)
        {
            var ordered = TaskSorting.Apply(keys, mode, key => key);
            var firstDone = ordered.ToList().FindIndex(key => key.IsCompleted);

            Assert.True(firstDone >= 0);
            Assert.All(ordered.Skip(firstDone), key => Assert.True(key.IsCompleted));
        }
    }

    [Fact]
    public void DueDateOrderIsSoonerFirstAndUndatedLast()
    {
        var keys = new[] { Key(dueInDays: 3), Key(), Key(dueInDays: 1) };

        var ordered = TaskSorting.Apply(keys, TaskSortMode.DueDate, key => key);

        Assert.Equal(
            new[] { 1, 3 },
            ordered.Where(key => key.Deadline is not null).Select(key => key.Deadline!.Value.Day - Day.Day));

        // The undated task comes last, never first.
        Assert.Null(ordered[^1].Deadline);
    }

    [Fact]
    public void CategoryOrderGroupsByNameWithUnfiledLast()
    {
        var keys = new[]
        {
            Key(category: null),
            Key(category: "Work"),
            Key(category: "Home"),
        };

        var ordered = TaskSorting.Apply(keys, TaskSortMode.Category, key => key);

        Assert.Equal(new[] { "Home", "Work", null }, ordered.Select(key => key.CategoryName));
    }

    [Fact]
    public void AddedOrderIsOldestFirst()
    {
        var keys = new[] { Key(createdInDays: 5), Key(createdInDays: 1), Key(createdInDays: 3) };

        var ordered = TaskSorting.Apply(keys, TaskSortMode.Added, key => key);

        Assert.Equal(new[] { 1, 3, 5 }, ordered.Select(key => key.CreatedAt.Day - Day.Day));
    }

    [Fact]
    public void CategoriesHaveNoTierCap()
    {
        Assert.Equal(int.MaxValue, CategoryRules.LimitFor());
        Assert.True(CategoryRules.CanAdd(2));
        Assert.True(CategoryRules.CanAdd(3));
        Assert.Equal("You have 2 categories.", CategoryRules.LimitMessage(2));
        Assert.Equal("You have 3 categories.", CategoryRules.LimitMessage(3));
    }

    [Fact]
    public void KnownNamesGetAKnownIconAndOthersGetTheTag()
    {
        Assert.Equal((char)0xE821, CategoryGlyphs.For("Work"));
        Assert.Equal((char)0xE80F, CategoryGlyphs.For("Home chores"));
        Assert.Equal((char)0xE7B8, CategoryGlyphs.For("Shipping"));
        Assert.Equal(CategoryGlyphs.Fallback, CategoryGlyphs.For("Quantum"));
        Assert.Equal(CategoryGlyphs.Fallback, CategoryGlyphs.For(null));
    }
}
