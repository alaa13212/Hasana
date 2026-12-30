using System.Text.Json;
using Hasana.RemoteService;

namespace Hasana.Server.Client.Tests;

/// <summary>Answers as <paramref name="server" /> does, with the text Hasana would send.</summary>
internal sealed class TextSending(IRemoteServiceInvoker server) : IRemoteServiceInvoker
{
    public Task<TResult> InvokeAsync<TResult>(string route, JsonElement[] arguments, CancellationToken cancellationToken) => server.InvokeAsync<TResult>(route, arguments, cancellationToken);

    public async Task<RemoteAnswer<TResult>> AskAsync<TResult>(string route, JsonElement[] arguments, CancellationToken cancellationToken)
    {
        object? answer = await server.InvokeAsync<object?>(route, arguments, cancellationToken);
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(answer, RemoteJson.OPTIONS);
        return new RemoteAnswer<TResult>(JsonSerializer.Deserialize<TResult>(json, RemoteJson.OPTIONS)!, json);
    }

    public Task InvokeAsync(string route, JsonElement[] arguments, CancellationToken cancellationToken) => server.InvokeAsync(route, arguments, cancellationToken);
}
