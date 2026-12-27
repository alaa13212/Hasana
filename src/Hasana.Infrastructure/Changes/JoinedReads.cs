namespace Hasana.Infrastructure.Changes;

/// <summary>
///     Reads the same thing once for the many who ask for it at the same moment. The first reads of a key run at once; whoever asks while they run shares the next one, which has not begun yet.
///     An answer is never older than the question, and none is kept.
/// </summary>
internal sealed class JoinedReads<TKey, TAnswer> where TKey : notnull
{
    /// <summary>How many reads of one key run side by side before those who ask share one.</summary>
    private const int MAX_AT_ONCE = 2;

    private readonly Dictionary<TKey, Line> _lines = [];

    /// <summary>
    ///     What <paramref name="read" /> answers, or the same read of somebody else who asked for <paramref name="key" />, begun after this call. It must answer the same for everyone who may ask:
    ///     it runs outside the caller's request, where nobody is signed in, and goes on for the others when the caller leaves.
    /// </summary>
    public Task<TAnswer> ReadAsync(TKey key, Func<Task<TAnswer>> read, CancellationToken cancellationToken)
    {
        lock (_lines)
        {
            if (!_lines.TryGetValue(key, out Line? line))
                _lines[key] = line = new Line();

            if (line.Running < MAX_AT_ONCE)
            {
                line.Running++;
                return Begin(key, read).WaitAsync(cancellationToken);
            }

            line.Next ??= new NextRead(read);
            return line.Next.Answer.Task.WaitAsync(cancellationToken);
        }
    }

    private Task<TAnswer> Begin(TKey key, Func<Task<TAnswer>> read)
    {
        using (ExecutionContext.IsFlowSuppressed() ? default : ExecutionContext.SuppressFlow())
            return Task.Run(() => RunAsync(key, read));
    }

    private async Task<TAnswer> RunAsync(TKey key, Func<Task<TAnswer>> read)
    {
        try
        {
            return await read();
        }
        finally
        {
            End(key);
        }
    }

    /// <summary>Begins the read that others wait for, if any, in the place of one that ended.</summary>
    private void End(TKey key)
    {
        lock (_lines)
        {
            Line line = _lines[key];
            if (line.Next is { } next)
            {
                line.Next = null;
                _ = Begin(key, next.Read).ContinueWith(next.Answer.SetFromTask, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            }
            else if (--line.Running == 0)
                _lines.Remove(key);
        }
    }

    /// <summary>The reads of one key: how many run, and the one to begin when the first of them ends.</summary>
    private sealed class Line
    {
        public int Running { get; set; }

        public NextRead? Next { get; set; }
    }

    /// <summary>A read that has not begun, and its answer for those who wait for it.</summary>
    private sealed record NextRead(Func<Task<TAnswer>> Read)
    {
        public TaskCompletionSource<TAnswer> Answer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
