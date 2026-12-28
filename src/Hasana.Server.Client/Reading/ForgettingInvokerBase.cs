using System.Text.Json;
using Hasana.Application.Reading;
using Hasana.RemoteService;

namespace Hasana.Server.Client.Reading;

/// <summary>Sends calls through <paramref name="server" /> and answers some reads itself, with what it forgets as a call that may change something begins and as it ends.</summary>
public abstract class ForgettingInvokerBase(IRemoteServiceInvoker server) : IRemoteServiceInvoker
{
    protected IRemoteServiceInvoker Server => server;

    public async Task<TResult> InvokeAsync<TResult>(string route, JsonElement[] arguments, CancellationToken cancellationToken) =>
        (await AskAsync<TResult>(route, arguments, cancellationToken)).Value;

    public Task<RemoteAnswer<TResult>> AskAsync<TResult>(string route, JsonElement[] arguments, CancellationToken cancellationToken) =>
        ReadRoutes.IsRead(route)
            ? ReadAsync<TResult>(new EarlyRead(route, arguments), cancellationToken)
            : ReadRoutes.IsNote(route)
                ? server.AskAsync<TResult>(route, arguments, cancellationToken)
                : ForgettingAsync(route, () => server.AskAsync<TResult>(route, arguments, cancellationToken));

    public Task InvokeAsync(string route, JsonElement[] arguments, CancellationToken cancellationToken) =>
        ForgettingAsync(route, async () =>
        {
            await server.InvokeAsync(route, arguments, cancellationToken);
            return true;
        });

    /// <summary>What <paramref name="read" /> is answered with, here or by Hasana.</summary>
    protected abstract Task<RemoteAnswer<TResult>> ReadAsync<TResult>(EarlyRead read, CancellationToken cancellationToken);

    /// <summary>Forgets what the call of <paramref name="route" />, which begins, may change.</summary>
    protected abstract void BeginChange(string route);

    /// <summary>Forgets the same again, as that call ends.</summary>
    protected abstract void EndChange(string route);

    private async Task<TResult> ForgettingAsync<TResult>(string route, Func<Task<TResult>> change)
    {
        BeginChange(route);
        try
        {
            return await change();
        }
        finally
        {
            EndChange(route);
        }
    }
}
