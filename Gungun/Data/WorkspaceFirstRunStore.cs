using Gungun.Data.Entities;

namespace Gungun.Data;

/// <summary>
/// <see cref="IFirstRunStore"/> over the real workspace database. Thin on purpose: the decision of
/// whether to seed lives in <see cref="FirstRunSeed"/>, which is what the tests cover.
/// </summary>
internal sealed class WorkspaceFirstRunStore : IFirstRunStore
{
    private readonly WorkspaceRepository _repository;

    internal WorkspaceFirstRunStore(WorkspaceRepository repository)
    {
        _repository = repository;
    }

    public Task<bool> InitializeAsync(CancellationToken cancellationToken) =>
        _repository.InitializeAsync(cancellationToken);

    public async Task<int> CountTasksAsync(CancellationToken cancellationToken)
    {
        var tasks = await _repository.LoadTasksAsync(cancellationToken).ConfigureAwait(false);
        return tasks.Count;
    }

    public Task<string> LoadNoteAsync(CancellationToken cancellationToken) =>
        _repository.LoadNoteAsync(cancellationToken);

    /// <summary>
    /// Starter rows carry the neutral priority. <c>TaskPriority</c> has no "Normal": the four levels
    /// are Immediate, High, Medium and Low, and Medium is the unremarkable middle one - the same
    /// default a task typed by hand gets.
    /// </summary>
    public Task AddTaskAsync(string title, CancellationToken cancellationToken) =>
        _repository.AddTaskAsync(
            new WorkspaceTask
            {
                Title = title,
                Priority = TaskPriority.Medium,
                IsCompleted = false,
            },
            cancellationToken);

    public Task SaveNoteAsync(string content, CancellationToken cancellationToken) =>
        _repository.SaveNoteAsync(content, cancellationToken);
}
