using Gungun.Data;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The first-run workspace, proved through an in-memory store. The real repository is only an
/// adapter (<see cref="WorkspaceFirstRunStore"/>); every rule about when to seed lives in
/// <see cref="FirstRunSeed"/>, which is what these tests exercise.
/// </summary>
public sealed class FirstRunSeedingTests
{
    [Fact]
    public async Task AnEmptyWorkspaceGetsTwoStarterTasksAndTheStarterNote()
    {
        var store = new FakeStore();

        var result = await FirstRunSeed.ApplyAsync(store, alreadySeeded: false);

        Assert.True(result.Seeded);
        Assert.True(result.MarkSeeded);
        Assert.Equal(2, store.Tasks.Count);

        Assert.Equal(FirstRunSeed.WelcomeTaskTitle, store.Tasks[0].Title);
        Assert.Equal(FirstRunSeed.NotepadTaskTitle, store.Tasks[1].Title);
        Assert.All(store.Tasks, task => Assert.False(task.IsCompleted));
        Assert.All(store.Tasks, task => Assert.Null(task.CompletedAt));

        Assert.Equal(FirstRunSeed.StarterNote, store.NoteText);
    }

    [Fact]
    public void TheStarterCopyIsTheAgreedCopy()
    {
        // Pinned deliberately: this text is user-facing and easy to "improve" by accident.
        Assert.Equal("Welcome to Gungun — click the circle to complete", FirstRunSeed.WelcomeTaskTitle);
        Assert.Equal(
            "Press Ctrl + Enter on any line in Notepad to turn it into a task",
            FirstRunSeed.NotepadTaskTitle);
        Assert.Equal(
            "Three things today, not thirty.\n"
            + "The deck first — everything else is a flower worth sniffing later.\n"
            + "\n"
            + "Jot thoughts here. Press Ctrl + Enter on any line to turn it into a task.",
            FirstRunSeed.StarterNote);
    }

    [Fact]
    public async Task SeedingTwiceOnTheSameWorkspaceAddsNothing()
    {
        var store = new FakeStore();

        var first = await FirstRunSeed.ApplyAsync(store, alreadySeeded: false);
        // The caller persists MarkSeeded; this is the second launch reading it back.
        var second = await FirstRunSeed.ApplyAsync(store, alreadySeeded: first.MarkSeeded);

        Assert.True(first.Seeded);
        Assert.False(second.Seeded);
        Assert.False(second.MarkSeeded);
        Assert.Equal(2, store.Tasks.Count);
    }

    [Fact]
    public async Task ClearedStarterTasksAreNotPutBack()
    {
        var store = new FakeStore();

        await FirstRunSeed.ApplyAsync(store, alreadySeeded: false);
        store.Tasks.Clear();

        // Same profile, flag already set: an empty list is not a new profile.
        var again = await FirstRunSeed.ApplyAsync(store, alreadySeeded: true);

        Assert.False(again.Seeded);
        Assert.Empty(store.Tasks);
    }

    [Fact]
    public async Task AWorkspaceThatAlreadyHasTasksIsLeftAloneButMarkedSeeded()
    {
        var store = new FakeStore();
        store.Tasks.Add(new FakeTask("Something the person typed", IsCompleted: false));

        var result = await FirstRunSeed.ApplyAsync(store, alreadySeeded: false);

        Assert.False(result.Seeded);
        Assert.True(result.MarkSeeded);
        Assert.Single(store.Tasks);
        Assert.Equal("Something the person typed", store.Tasks[0].Title);
        Assert.Equal(string.Empty, store.NoteText);
    }

    [Fact]
    public async Task ExistingNoteTextIsNeverOverwritten()
    {
        var store = new FakeStore { NoteText = "Notes I already wrote." };

        var result = await FirstRunSeed.ApplyAsync(store, alreadySeeded: false);

        Assert.True(result.Seeded);
        Assert.Equal("Notes I already wrote.", store.NoteText);
        Assert.Equal(2, store.Tasks.Count);
    }

    [Fact]
    public async Task AFailedDatabaseLeavesTheFlagForTheNextLaunch()
    {
        var store = new FakeStore { Initializes = false };

        var result = await FirstRunSeed.ApplyAsync(store, alreadySeeded: false);

        Assert.False(result.Seeded);
        Assert.False(result.MarkSeeded);
        Assert.Empty(store.Tasks);
    }

    [Fact]
    public async Task StarterPriorityIsTheNeutralMiddle()
    {
        // TaskPriority has no "Normal"; Medium is what a hand-typed task gets, so the starters do
        // not sort above or below real work.
        Assert.Equal(2, (int)Gungun.Data.Entities.TaskPriority.Medium);
        var store = new FakeStore();
        await FirstRunSeed.ApplyAsync(store, alreadySeeded: false);
        Assert.All(store.Tasks, task => Assert.Equal(2, task.Priority));
    }

    private sealed record FakeTask(string Title, bool IsCompleted, DateTime? CompletedAt = null, int Priority = 2);

    /// <summary>The smallest thing that behaves like the workspace: a list and a note.</summary>
    private sealed class FakeStore : IFirstRunStore
    {
        public List<FakeTask> Tasks { get; } = new();

        public string NoteText { get; set; } = string.Empty;

        public bool Initializes { get; init; } = true;

        public Task<bool> InitializeAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Initializes);

        public Task<int> CountTasksAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Tasks.Count);

        public Task<string> LoadNoteAsync(CancellationToken cancellationToken) =>
            Task.FromResult(NoteText);

        public Task AddTaskAsync(string title, CancellationToken cancellationToken)
        {
            Tasks.Add(new FakeTask(title, IsCompleted: false));
            return Task.CompletedTask;
        }

        public Task SaveNoteAsync(string content, CancellationToken cancellationToken)
        {
            NoteText = content;
            return Task.CompletedTask;
        }
    }
}
