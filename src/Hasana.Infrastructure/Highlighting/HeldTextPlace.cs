using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Highlighting;

/// <param name="release">Frees the place.</param>
internal sealed class HeldTextPlace(TextPlace place, Action release, ILogger logger) : IHeldTextPlace
{
    private const int STACK_BYTES = 16 * 1024 * 1024;
    private const string THREAD_NAME = "Hasana text";

    /// <summary>Ends when the thread of the last step does, whatever it ends with.</summary>
    private Task _lastStep = Task.CompletedTask;

    private bool _isDisposed;

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _isDisposed, true))
            return;

        _lastStep.ContinueWith(_ => release(), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    public async Task<T?> TryRunAsync<T>(TimeSpan limit, Func<CancellationToken, T?> work, CancellationToken cancellationToken) where T : class
    {
        using CancellationTokenSource time = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        time.CancelAfter(limit);
        CancellationToken stop = time.Token;
        try
        {
            await _lastStep.WaitAsync(stop);
            Task<T?> step = Start(() => work(stop));
            _lastStep = step.ContinueWith(_ => { }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            return await step.WaitAsync(stop);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Text workshop: a text was not worked through in time. Place={Place} Limit={Limit}.", place, limit);
            return null;
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            logger.LogWarning(failure, "Text workshop: working through a text failed. Place={Place}.", place);
            return null;
        }
    }

    /// <summary>Starts <paramref name="work" /> on a thread of its own.</summary>
    private static Task<T?> Start<T>(Func<T?> work) where T : class
    {
        TaskCompletionSource<T?> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Thread thread = new(() => Work(work, answer), STACK_BYTES)
        {
            IsBackground = true,
            Name = THREAD_NAME,
            Priority = ThreadPriority.BelowNormal,
        };
        thread.Start();
        return answer.Task;
    }

    /// <summary>Gives <paramref name="answer" /> what <paramref name="work" /> ends with.</summary>
    private static void Work<T>(Func<T?> work, TaskCompletionSource<T?> answer) where T : class
    {
        try
        {
            answer.SetResult(work());
        }
        catch (OperationCanceledException)
        {
            answer.SetCanceled();
        }
        catch (Exception failure)
        {
            answer.SetException(failure);
            _ = answer.Task.Exception;
        }
    }
}
