namespace Hasana.Server.Client.Components;

/// <summary>Reads something extra an assignee picker shows, such as open task counts, without holding the picker back or failing it.</summary>
internal sealed class PickerExtraLoader<TExtra>(Func<long, CancellationToken, Task<TExtra>> read, TimeProvider clock, ILogger logger, Action onChanged) : IDisposable where TExtra : class
{
    private static readonly TimeSpan READ_LIMIT = TimeSpan.FromSeconds(5);

    private CancellationTokenSource? _pending;
    private long? _taskId;

    /// <summary>The latest answer read for the current task; null until read.</summary>
    public TExtra? Latest { get; private set; }

    public void Dispose() => CancelPending();

    /// <summary>Clears any answer and stops any in-flight read.</summary>
    public void Clear()
    {
        _taskId = null;
        CancelPending();
        Latest = null;
    }

    /// <summary>Clears any answer kept for an earlier task.</summary>
    public void Reset(long taskId)
    {
        if (_taskId == taskId)
            return;

        _taskId = taskId;
        CancelPending();
        Latest = null;
    }

    /// <summary>Reads the answer for <paramref name="taskId" /> without blocking the caller; ignores stale answers and logs errors or timeouts.</summary>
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
            TExtra answer = await read(taskId, linked.Token).WaitAsync(linked.Token);
            if (!cancellation.IsCancellationRequested && _taskId == taskId)
            {
                Latest = answer;
                onChanged();
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Assignee picker: reading {Extra} failed or timed out for TaskId={TaskId}.", typeof(TExtra), taskId);
            if (!cancellation.IsCancellationRequested && _taskId == taskId)
            {
                Latest = null;
                onChanged();
            }
        }
    }
}
