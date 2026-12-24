using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Highlighting;

internal sealed class TextWorkshop(ILogger<TextWorkshop> logger) : ITextWorkshop
{
    /// <summary>How many texts are worked on at once in each kind of place.</summary>
    private const int PLACES = 3;

    private const int STACK_BYTES = 16 * 1024 * 1024;
    private const string THREAD_NAME = "Hasana text";

    private readonly Dictionary<TextPlace, SemaphoreSlim> _places = Enum.GetValues<TextPlace>().ToDictionary(place => place, _ => new SemaphoreSlim(PLACES));

    public async Task<T?> TryRunAsync<T>(TextWork<T> work, CancellationToken cancellationToken) where T : class
    {
        using CancellationTokenSource time = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        time.CancelAfter(work.Limit);
        CancellationToken stop = time.Token;
        try
        {
            SemaphoreSlim places = _places[work.Place];
            await places.WaitAsync(stop);
            return await Start(() => work.Do(stop), places).WaitAsync(stop);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Text workshop: a text was not worked through in time. Place={Place} Limit={Limit}.", work.Place, work.Limit);
            return null;
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            logger.LogWarning(failure, "Text workshop: working through a text failed. Place={Place}.", work.Place);
            return null;
        }
    }

    /// <summary>Starts <paramref name="work" /> on a thread that holds its place among <paramref name="places" /> until it ends.</summary>
    private static Task<T?> Start<T>(Func<T?> work, SemaphoreSlim places) where T : class
    {
        TaskCompletionSource<T?> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Thread thread = new(() => Work(() => RunIn(places, work), answer), STACK_BYTES)
        {
            IsBackground = true,
            Name = THREAD_NAME,
            Priority = ThreadPriority.BelowNormal,
        };
        try
        {
            thread.Start();
        }
        catch
        {
            places.Release();
            throw;
        }

        return answer.Task;
    }

    private static T? RunIn<T>(SemaphoreSlim places, Func<T?> work) where T : class
    {
        try
        {
            return work();
        }
        finally
        {
            places.Release();
        }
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
