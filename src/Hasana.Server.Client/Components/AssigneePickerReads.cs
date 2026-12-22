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

    /// <summary>Clears everything read for an earlier task.</summary>
    public void Reset(long taskId)
    {
        _loads.Reset(taskId);
        _recents.Reset(taskId);
    }

    /// <summary>Reads the Recent assignees for <paramref name="taskId" /> unless they were already asked for.</summary>
    public Task BeginFirstLoadAsync(long taskId) => _recents.HasBegun(taskId) ? Task.CompletedTask : _recents.BeginLoadAsync(taskId);

    /// <summary>Reads everything for <paramref name="taskId" /> again as the picker opens.</summary>
    public Task BeginOpeningAsync(long taskId) => Task.WhenAll(_loads.BeginLoadAsync(taskId), _recents.BeginLoadAsync(taskId));
}
