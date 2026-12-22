using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Components;

/// <summary>What an assignee picker shows beside the people it offers: their open task counts and the Recent assignees, only those of the task's team when <paramref name="isTeamOnly" />.</summary>
internal sealed class AssigneePickerReads(ITaskService tasks, bool isTeamOnly, TimeProvider clock, ILogger logger, Action onChanged) : IDisposable
{
    private readonly TaskReadLoader<AssigneeLoads> _loads = new(tasks.GetAssigneeLoadsAsync, clock, logger, onChanged) { What = "open task counts" };

    private readonly TaskReadLoader<IReadOnlyList<RecentAssignee>> _recents =
        new((taskId, cancellationToken) => tasks.GetRecentAssigneesAsync(taskId, isTeamOnly, cancellationToken), clock, logger, onChanged)
        {
            What = "recent assignees",
            IsLatestKeptOnFailure = true,
        };

    private long? _assigneeId;
    private bool _isRecentOutdated;

    /// <summary>The latest open task counts; null until read.</summary>
    public AssigneeLoads? Loads => _loads.Latest;

    /// <summary>The latest Recent assignees; null until read.</summary>
    public IReadOnlyList<RecentAssignee>? Recents => _recents.Latest;

    public void Dispose()
    {
        _loads.Dispose();
        _recents.Dispose();
    }

    /// <summary>Clears everything read and stops any in-flight read.</summary>
    public void Clear()
    {
        _loads.Clear();
        _recents.Clear();
    }

    /// <summary>Takes in a fresh read of the task: clears everything read for an earlier one, and marks the Recent assignees outdated when <paramref name="task" /> has another assignee.</summary>
    public void Follow(TaskDetail task)
    {
        _loads.Reset(task.Id);
        _recents.Reset(task.Id);
        _isRecentOutdated |= task.Assignee?.Id != _assigneeId;
        _assigneeId = task.Assignee?.Id;
    }

    /// <summary>Reads the Recent assignees for <paramref name="taskId" /> unless they were already asked for and are not outdated.</summary>
    public Task BeginLoadIfNeededAsync(long taskId) => _recents.HasBegun(taskId) && !_isRecentOutdated ? Task.CompletedTask : BeginRecentsAsync(taskId);

    /// <summary>Reads everything for <paramref name="taskId" /> again as the picker opens.</summary>
    public Task BeginOpeningAsync(long taskId) => Task.WhenAll(_loads.BeginLoadAsync(taskId), BeginRecentsAsync(taskId));

    private Task BeginRecentsAsync(long taskId)
    {
        _isRecentOutdated = false;
        return _recents.BeginLoadAsync(taskId);
    }
}
