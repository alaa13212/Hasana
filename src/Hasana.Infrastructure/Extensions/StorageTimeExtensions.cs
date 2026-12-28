namespace Hasana.Infrastructure.Extensions;

/// <summary>The time limit on requests to file storage.</summary>
internal static class StorageTimeExtensions
{
    /// <summary>How long the storage may take over one request.</summary>
    private static readonly TimeSpan STORAGE_LIMIT = TimeSpan.FromSeconds(60);

    /// <summary>The answer to a request to the storage, even one that ignores its token.</summary>
    /// <exception cref="TimeoutException">The storage took longer than <see cref="STORAGE_LIMIT" />.</exception>
    public static async Task<T> AskStorageAsync<T>(this TimeProvider clock, Func<CancellationToken, Task<T>> request, CancellationToken cancellationToken)
    {
        using CancellationTokenSource limit = new(STORAGE_LIMIT, clock);
        using CancellationTokenSource time = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token);
        CancellationToken token = time.Token;
        try
        {
            return await Task.Run(() => request(token), token).WaitAsync(token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"The storage did not answer within {STORAGE_LIMIT}.");
        }
    }

    /// <summary>As <see cref="AskStorageAsync{T}" />, for a request without an answer.</summary>
    public static Task AskStorageAsync(this TimeProvider clock, Func<CancellationToken, Task> request, CancellationToken cancellationToken) =>
        clock.AskStorageAsync(async token =>
        {
            await request(token);
            return true;
        }, cancellationToken);
}
