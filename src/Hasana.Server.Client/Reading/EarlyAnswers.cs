using System.Text.Json;
using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.RemoteService;

namespace Hasana.Server.Client.Reading;

/// <summary>Sends calls through <paramref name="server" />, but answers a read with the early answer to it while there is one. A call that may change something forgets them all.</summary>
public sealed class EarlyAnswers(IRemoteServiceInvoker server, TimeProvider clock) : IRemoteServiceInvoker, IEarlyAnswers
{
    /// <summary>What the names of calls that change nothing start with.</summary>
    private static readonly string[] READ_PREFIXES = ["Get", "Has"];

    private static readonly string NAME = RemoteRoutes.RouteOf(nameof(ISearchService), nameof(ISearchService.NameAsync));

    /// <summary>How long a call waits for its early answer before it asks for itself.</summary>
    public static readonly TimeSpan PATIENCE = TimeSpan.FromSeconds(5);

    /// <summary>How long after it was asked for an early answer is still given.</summary>
    public static readonly TimeSpan LIFETIME = TimeSpan.FromSeconds(10);

    private EarlyBatch? _batch;
    private int _changeCount;
    private TaskCompletionSource _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public EarlyBatch Start() => _batch = new EarlyBatch(clock.GetUtcNow());

    public void Forget() => _batch = null;

    public Task WhenChangedAsync() => _changeCount == 0 ? Task.CompletedTask : _changed.Task;

    public async Task<TResult> InvokeAsync<TResult>(string route, JsonElement[] arguments, CancellationToken cancellationToken) =>
        (await AskAsync<TResult>(route, arguments, cancellationToken)).Value;

    public async Task<RemoteAnswer<TResult>> AskAsync<TResult>(string route, JsonElement[] arguments, CancellationToken cancellationToken)
    {
        if (!IsRead(route))
            return await ForgettingAsync(() => server.AskAsync<TResult>(route, arguments, cancellationToken));

        return await FindAsync(new EarlyRead(route, arguments), cancellationToken) is TResult early
            ? new RemoteAnswer<TResult>(early, null)
            : await server.AskAsync<TResult>(route, arguments, cancellationToken);
    }

    public Task InvokeAsync(string route, JsonElement[] arguments, CancellationToken cancellationToken) =>
        ForgettingAsync(async () =>
        {
            await server.InvokeAsync(route, arguments, cancellationToken);
            return true;
        });

    /// <summary>Whether calling <paramref name="route" /> changes nothing, as its name says.</summary>
    private static bool IsRead(string route) =>
        route == NAME || READ_PREFIXES.Any(prefix => route[(route.IndexOf('/') + 1)..].StartsWith(prefix, StringComparison.Ordinal));

    private async Task<TResult> ForgettingAsync<TResult>(Func<Task<TResult>> change)
    {
        Forget();
        _changeCount++;
        try
        {
            return await change();
        }
        finally
        {
            Forget();
            EndChange();
        }
    }

    private void EndChange()
    {
        if (--_changeCount > 0)
            return;

        _changed.SetResult();
        _changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    /// <summary>The early answer to <paramref name="read" />, or its refusal; null when there is none, it takes too long or asking for it failed.</summary>
    private async Task<object?> FindAsync(EarlyRead read, CancellationToken cancellationToken)
    {
        if (_batch is not { } batch || clock.GetUtcNow() - batch.AskedAt > LIFETIME || batch.Take(read) is not { } answer)
            return null;

        try
        {
            return await answer().WaitAsync(PATIENCE, clock, cancellationToken);
        }
        catch (RefusedException refused) when (refused.Reason != Refusal.NoConnection)
        {
            throw;
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }
}
