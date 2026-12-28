using System.Net;
using Hasana.Infrastructure.Agents;
using Hasana.Infrastructure.Network;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>
///     The hosts of clients with metadata documents, played in-process: what their names resolve to and, unless a test
///     keeps the real connection, what they answer.
/// </summary>
internal sealed class AgentClientDocuments : HttpMessageHandler, IHostResolver
{
    public static readonly IPAddress PUBLIC_ADDRESS = IPAddress.Parse("93.184.215.14");

    private readonly Queue<IPAddress> _resolutions = new();

    /// <summary>The addresses every lookup answers, once those of <see cref="ResolveInTurn" /> are used up.</summary>
    public IPAddress Address { get; set; } = PUBLIC_ADDRESS;

    public Func<HttpResponseMessage> Answer { get; set; } = () => new HttpResponseMessage(HttpStatusCode.NotFound);

    public List<Uri> Requests { get; } = new();

    public void ResolveInTurn(params IPAddress[] addresses)
    {
        foreach (IPAddress address in addresses)
            _resolutions.Enqueue(address);
    }

    public Task<IReadOnlyList<IPAddress>> ResolveAsync(string host, CancellationToken cancellationToken)
    {
        IPAddress address = IPAddress.TryParse(host, out IPAddress? literal) ? literal : _resolutions.TryDequeue(out IPAddress? next) ? next : Address;
        return Task.FromResult<IReadOnlyList<IPAddress>>([address]);
    }

    /// <summary>A server whose lookups and fetches come here.</summary>
    public void Serve(IWebHostBuilder builder) => builder.ConfigureTestServices(services =>
    {
        services.AddSingleton<IHostResolver>(this);
        services.AddHttpClient(ClientMetadataReader.HTTP_CLIENT_NAME).ConfigurePrimaryHttpMessageHandler(() => this);
    });

    /// <summary>A server that looks names up here and connects as it really does.</summary>
    public void ResolveOnly(IWebHostBuilder builder) =>
        builder.ConfigureTestServices(services => services.AddSingleton<IHostResolver>(this));

    internal Task<HttpResponseMessage> HandleAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        SendAsync(request, cancellationToken);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request.RequestUri!);
        return Task.FromResult(Answer());
    }

    protected override void Dispose(bool disposing)
    {
    }
}
