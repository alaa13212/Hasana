using System.Text.Json;

namespace Hasana.RemoteService;

/// <summary>The transport the generated proxies call.</summary>
public interface IRemoteServiceInvoker
{
    Task<TResult> InvokeAsync<TResult>(string route, JsonElement[] arguments, CancellationToken cancellationToken);

    Task InvokeAsync(string route, JsonElement[] arguments, CancellationToken cancellationToken);
}
