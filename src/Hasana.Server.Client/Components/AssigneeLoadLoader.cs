using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Components;

/// <summary>Reads open task counts for an assignee picker as it opens, without holding the picker back or failing it.</summary>
internal sealed class AssigneeLoadLoader(ITaskService tasks, Action onChanged) : IDisposable
{
    private CancellationTokenSource? _pending;
    private long _taskId;

    /// <summary>The latest counts read for the current task; null until read.</summary>
    public AssigneeLoads? Loads { get; private set; }

    public void Dispose() => CancelPending();

    /// <summary>Clears any counts kept for an earlier task.</summary>
    public void Reset(long taskId)
    {
        if (_taskId == taskId)
            return;

        _taskId = taskId;
        CancelPending();
        Loads = null;
    }

    /// <summary>Reads the counts for <paramref name="taskId" /> without blocking the caller; ignores errors and stale answers.</summary>
    public Task BeginLoadAsync(long taskId)
    {
        _taskId = taskId;
        CancelPending();
        CancellationTokenSource pending = new();
        _pending = pending;
        return ReadAsync(taskId, pending);
    }

    private void CancelPending()
    {
        _pending?.Cancel();
        _pending?.Dispose();
        _pending = null;
    }

    private async Task ReadAsync(long taskId, CancellationTokenSource pending)
    {
        try
        {
            AssigneeLoads read = await tasks.GetAssigneeLoadsAsync(taskId, pending.Token);
            if (!pending.IsCancellationRequested && _taskId == taskId)
            {
                Loads = read;
                onChanged();
            }
        }
        catch (Exception)
        {
            if (!pending.IsCancellationRequested && _taskId == taskId)
            {
                Loads = null;
                onChanged();
            }
        }
    }
}
