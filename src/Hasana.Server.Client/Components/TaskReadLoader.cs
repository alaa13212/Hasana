namespace Hasana.Server.Client.Components;

/// <summary>Holds the latest answer of a read about one task, such as its assignees' open task counts or its Wizard rounds, without holding back or failing the control that shows it.</summary>
internal sealed class TaskReadLoader<TAnswer>(Func<long, CancellationToken, Task<TAnswer>> read, TimeProvider clock, ILogger logger, Action onChanged) : IDisposable where TAnswer : class
{
    private const int READ_LIMIT_SECONDS = 5;

    private CancellationTokenSource? _pending;
    private long? _taskId;

    /// <summary>What is read, as the log names it.</summary>
    public required string What { get; init; }

    /// <summary>Whether a failed read leaves the latest answer in place instead of clearing it.</summary>
    public bool IsLatestKeptOnFailure { get; init; }

    /// <summary>The latest answer read for the current task; null until read.</summary>
    public TAnswer? Latest { get; private set; }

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

    /// <summary>Whether an answer for <paramref name="taskId" /> was asked for since the last clearing.</summary>
    public bool HasBegun(long taskId) => _taskId == taskId && _pending is not null;

    /// <summary>Reads the answer for <paramref name="taskId" /> without blocking the caller; ignores stale answers and logs errors or timeouts.</summary>
    public Task BeginLoadAsync(long taskId)
    {
        Reset(taskId);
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
        using CancellationTokenSource limit = new(TimeSpan.FromSeconds(READ_LIMIT_SECONDS), clock);
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation, limit.Token);
        try
        {
            TAnswer answer = await read(taskId, linked.Token).WaitAsync(linked.Token);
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
            logger.LogWarning(exception, "Task pane: reading {What} failed or timed out for TaskId={TaskId}.", What, taskId);
            if (!IsLatestKeptOnFailure && !cancellation.IsCancellationRequested && _taskId == taskId)
            {
                Latest = null;
                onChanged();
            }
        }
    }
}
