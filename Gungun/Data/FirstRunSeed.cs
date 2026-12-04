namespace Gungun.Data;

/// <summary>
/// The workspace a brand-new profile opens with: two starter tasks that explain the two gestures
/// worth knowing, and a note that already reads like a note.
/// </summary>
/// <remarks>
/// A fresh install used to open on four empty cards, which reads as a broken app rather than a
/// quiet one. The seed is small on purpose - two rows and one note - so it is a welcome rather
/// than somebody else's work, and it is written once, before the window exists.
///
/// The rules, in the order they are applied:
/// <list type="number">
/// <item>A profile that has already been seeded never seeds again, whatever its task list says.
/// That is what stops the starters reappearing after the person clears them.</item>
/// <item>A workspace that already holds tasks is never touched; it is only marked as seeded, so an
/// upgrade from an older build is not handed two rows it did not ask for.</item>
/// <item>The note is only written when it is empty, so a seeding run can never overwrite writing
/// that is already there.</item>
/// </list>
///
/// The text is English only. Every other string in the app is a locale key with thirty-two
/// translations held to key parity by <c>scripts/validate-locales.ps1</c>; two onboarding lines do
/// not justify adding keys to thirty-two catalogs on the day 1.0.0 ships, and a missing key would
/// render as English anyway.
/// </remarks>
internal static class FirstRunSeed
{
    /// <summary>The row that teaches the completion circle.</summary>
    internal const string WelcomeTaskTitle = "Welcome to Gungun — click the circle to complete";

    /// <summary>The row that teaches Ctrl + Enter in Notepad.</summary>
    internal const string NotepadTaskTitle =
        "Press Ctrl + Enter on any line in Notepad to turn it into a task";

    /// <summary>The starter note, exactly as it should read on first launch.</summary>
    internal const string StarterNote =
        "Three things today, not thirty.\n"
        + "The deck first — everything else is a flower worth sniffing later.\n"
        + "\n"
        + "Jot thoughts here. Press Ctrl + Enter on any line to turn it into a task.";

    /// <summary>
    /// Seeds the workspace when it is genuinely empty.
    /// </summary>
    /// <param name="store">The workspace, behind the smallest surface the seed needs.</param>
    /// <param name="alreadySeeded">
    /// <see cref="Settings.WorkspaceSettings.FirstRunSeeded"/>: true once this profile has been
    /// seeded, or deliberately skipped.
    /// </param>
    /// <returns>
    /// <c>Seeded</c> when rows were written, and <c>MarkSeeded</c> when the caller should persist
    /// that this profile is done - which is also true for a skip, so a later launch does not
    /// reconsider the decision.
    /// </returns>
    internal static async Task<FirstRunSeedResult> ApplyAsync(
        IFirstRunStore store,
        bool alreadySeeded,
        CancellationToken cancellationToken = default)
    {
        if (alreadySeeded)
        {
            return FirstRunSeedResult.Nothing;
        }

        if (!await store.InitializeAsync(cancellationToken).ConfigureAwait(false))
        {
            // The database could not be opened at all. Leave the flag alone so a repaired install
            // still gets its welcome.
            return FirstRunSeedResult.Nothing;
        }

        if (await store.CountTasksAsync(cancellationToken).ConfigureAwait(false) > 0)
        {
            return new FirstRunSeedResult(Seeded: false, MarkSeeded: true);
        }

        await store.AddTaskAsync(WelcomeTaskTitle, cancellationToken).ConfigureAwait(false);
        await store.AddTaskAsync(NotepadTaskTitle, cancellationToken).ConfigureAwait(false);

        var note = await store.LoadNoteAsync(cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(note))
        {
            await store.SaveNoteAsync(StarterNote, cancellationToken).ConfigureAwait(false);
        }

        return new FirstRunSeedResult(Seeded: true, MarkSeeded: true);
    }
}

/// <summary>What <see cref="FirstRunSeed.ApplyAsync"/> did, so the caller knows what to persist.</summary>
internal readonly record struct FirstRunSeedResult(bool Seeded, bool MarkSeeded)
{
    /// <summary>Nothing was written and nothing needs saving.</summary>
    internal static FirstRunSeedResult Nothing => new(Seeded: false, MarkSeeded: false);
}

/// <summary>
/// The whole of the workspace the seed needs, so the rules above are testable without a database,
/// an EF context or the real profile folder.
/// </summary>
internal interface IFirstRunStore
{
    Task<bool> InitializeAsync(CancellationToken cancellationToken);

    Task<int> CountTasksAsync(CancellationToken cancellationToken);

    Task<string> LoadNoteAsync(CancellationToken cancellationToken);

    Task AddTaskAsync(string title, CancellationToken cancellationToken);

    Task SaveNoteAsync(string content, CancellationToken cancellationToken);
}
