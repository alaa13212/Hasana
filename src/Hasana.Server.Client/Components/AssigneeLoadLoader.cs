using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Components;

/// <summary>Reads open task counts for an assignee picker as it opens, without holding the picker back or failing it.</summary>
internal sealed class AssigneeLoadLoader(ITaskService tasks, TimeProvider clock, ILogger logger, Action onChanged) : IDisposable
{
    private static readonly TimeSpan READ_LIMIT = TimeSpan.FromSeconds(5);

    private CancellationTokenSource? _pending;
    private long? _taskId;

    /// <summary>The latest counts read for the current task; null until read.</summary>
    public AssigneeLoads? Loads { get; private set; }

    public void Dispose() => CancelPending();

    /// <summary>Clears any counts and stops any in-flight read.</summary>
    public void Clear()
    {
        _taskId = null;
        CancelPending();
        Loads = null;
    }

    /// <summary>Clears any counts kept for an earlier task.</summary>
    public void Reset(long taskId)
    {
        if (_taskId == taskId)
            return;

        _taskId = taskId;
        CancelPending();
        Loads = null;
    }

    /// <summary>Reads the counts for <paramref name="taskId" /> without blocking the caller; ignores stale answers and logs errors or timeouts.</summary>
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
        CancellationToken cancellation = pending.Token;
        using CancellationTokenSource limit = new(READ_LIMIT, clock);
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation, limit.Token);
        try
        {
            AssigneeLoads read = await tasks.GetAssigneeLoadsAsync(taskId, linked.Token).WaitAsync(linked.Token);
            if (!cancellation.IsCancellationRequested && _taskId == taskId)
            {
                Loads = read;
                onChanged();
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Assignee picker load: reading open task counts failed or timed out for TaskId={TaskId}.", taskId);
            if (!cancellation.IsCancellationRequested && _taskId == taskId)
            {
                Loads = null;
                onChanged();
            }
        }
    }
}
