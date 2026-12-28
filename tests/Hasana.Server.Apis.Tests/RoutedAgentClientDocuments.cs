using System.Collections.Concurrent;
using System.Net;
using Hasana.Infrastructure.Network;

namespace Hasana.Server.Apis.Tests;

/// <summary>Routes metadata document lookups and fetches on a shared server to each test's registered host handler.</summary>
internal sealed class RoutedAgentClientDocuments : HttpMessageHandler, IHostResolver
{
    private readonly ConcurrentDictionary<string, AgentClientDocuments> _routes = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Registers <paramref name="documents" /> for <paramref name="host" /> until the returned handle is disposed.</summary>
    public IDisposable Register(string host, AgentClientDocuments documents)
    {
        _routes[host] = documents;
        return new Registration(_routes, host);
    }

    public Task<IReadOnlyList<IPAddress>> ResolveAsync(string host, CancellationToken cancellationToken)
    {
        if (_routes.TryGetValue(host, out AgentClientDocuments? documents))
            return documents.ResolveAsync(host, cancellationToken);

        IPAddress address = IPAddress.TryParse(host, out IPAddress? literal) ? literal : AgentClientDocuments.PUBLIC_ADDRESS;
        return Task.FromResult<IReadOnlyList<IPAddress>>([address]);
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        _routes.TryGetValue(request.RequestUri!.Host, out AgentClientDocuments? documents)
            ? documents.HandleAsync(request, cancellationToken)
            : Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));

    protected override void Dispose(bool disposing)
    {
    }

    private sealed class Registration(ConcurrentDictionary<string, AgentClientDocuments> routes, string host) : IDisposable
    {
        public void Dispose() => routes.TryRemove(host, out _);
    }
}
