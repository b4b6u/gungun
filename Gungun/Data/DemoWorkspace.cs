using Gungun.Data.Entities;
using Gungun.Localization;

namespace Gungun.Data;

/// <summary>
/// Fills an empty demo database with an invented workspace.
/// </summary>
/// <remarks>
/// Only ever runs in demo mode, and only when there is nothing to lose: the caller checks the demo
/// flag and the empty task list first. The content is deliberately generic - a Tuesday nobody can
/// be identified from. Anything that would show a person's real work belongs in neither a
/// screenshot nor a repository.
///
/// The dates are relative to the day it runs, not fixed, so a screenshot taken next month still shows
/// a plausible "today" instead of a workspace that is months stale.
/// </remarks>
internal static class DemoWorkspace
{
    /// <summary>Returns true when the workspace was empty and has now been seeded.</summary>
    internal static async Task<bool> SeedAsync(
        WorkspaceRepository repository,
        CancellationToken cancellationToken = default)
    {
        // This runs before the window exists, so nothing has created the schema yet.
        if (!await repository.InitializeAsync(cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        var existing = await repository.LoadTasksAsync(cancellationToken).ConfigureAwait(false);
        if (existing.Count > 0)
        {
            return false;
        }

        var today = DateTime.Today;
        // The seeded rows are what a screenshot shows, so they are written in the language the
        // person chose rather than left as the English they were invented in.
        var deepWork = new Category
        {
            Name = Strings.Get("demo.category-deep-work", "Deep work"),
            Colour = 0,
            Glyph = "\uE7C3",
        };
        var admin = new Category
        {
            Name = Strings.Get("demo.category-admin", "Admin"),
            Colour = 2,
            Glyph = "\uE8A5",
        };

        foreach (var category in new[] { deepWork, admin })
        {
            await repository.AddCategoryAsync(category, cancellationToken).ConfigureAwait(false);
        }

        await repository.AddTaskAsync(
            new WorkspaceTask
            {
                Title = Strings.Get("demo.task-draft-release-notes", "Draft the release notes"),
                CategoryId = deepWork.Id,
                FocusMinutes = 25,
                FocusMinutesDone = 25,
                Deadline = today.AddDays(1),
                Priority = TaskPriority.High,
            },
            cancellationToken).ConfigureAwait(false);

        // Deliberately long: it is the one row that shows whether a title wraps to two lines and
        // truncates cleanly after that, which is exactly what a screenshot needs to prove.
        await repository.AddTaskAsync(
            new WorkspaceTask
            {
                Title = Strings.Get(
                    "demo.task-draft-release-notes-long",
                    "Draft the release notes for the shelf, the notch pill and the new demo mode"),
                CategoryId = deepWork.Id,
                FocusMinutes = 25,
                Deadline = today.AddDays(1),
            },
            cancellationToken).ConfigureAwait(false);

        await repository.AddTaskAsync(
            new WorkspaceTask
            {
                Title = Strings.Get("demo.task-reply-design-review", "Reply to the design review"),
                CategoryId = admin.Id,
                FocusMinutes = 15,
            },
            cancellationToken).ConfigureAwait(false);

        await repository.AddTaskAsync(
            new WorkspaceTask
            {
                Title = Strings.Get("demo.task-reconcile-invoices", "Reconcile the invoices"),
                CategoryId = admin.Id,
                CompletedAt = DateTime.Now.AddHours(-2),
                IsCompleted = true,
            },
            cancellationToken).ConfigureAwait(false);

        // Four finished sessions across the last three days, so the Insights card has a shape
        // rather than a single lonely bar.
        var sessions = new (int Minutes, DateTime At)[]
        {
            (25, today.AddDays(-2).AddHours(10)),
            (25, today.AddDays(-2).AddHours(14)),
            (25, today.AddDays(-1).AddHours(9)),
            (25, today.AddHours(-3)),
        };

        foreach (var (minutes, at) in sessions)
        {
            await repository.LogFocusSessionAsync(minutes, at, cancellationToken).ConfigureAwait(false);
        }

        await repository.SaveNoteAsync(
            "Release notes: lead with the shelf, then the pill's three-way visibility. "
            + "Keep the changelog in the same order as the page.",
            cancellationToken).ConfigureAwait(false);

        return true;
    }
}
