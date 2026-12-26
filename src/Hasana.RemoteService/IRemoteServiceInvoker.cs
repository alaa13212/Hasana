using System.Text.Json;

namespace Hasana.RemoteService;

/// <summary>The transport the generated proxies call.</summary>
public interface IRemoteServiceInvoker
{
    Task<TResult> InvokeAsync<TResult>(string route, JsonElement[] arguments, CancellationToken cancellationToken);

    /// <summary>What the call returned, with the text it came as when that is at hand.</summary>
    async Task<RemoteAnswer<TResult>> AskAsync<TResult>(string route, JsonElement[] arguments, CancellationToken cancellationToken) =>
        new(await InvokeAsync<TResult>(route, arguments, cancellationToken), null);

    Task InvokeAsync(string route, JsonElement[] arguments, CancellationToken cancellationToken);
}
