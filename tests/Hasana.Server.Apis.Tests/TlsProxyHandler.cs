namespace Hasana.Server.Apis.Tests;

/// <summary>A reverse proxy that ends TLS: the browser talks https to it, and it passes each request on over plain http.</summary>
internal sealed class TlsProxyHandler : DelegatingHandler
{
    /// <summary>The address browsers reach the proxy at.</summary>
    public static readonly Uri ADDRESS = new("https://localhost/");

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Uri asked = request.RequestUri!;
        request.RequestUri = new UriBuilder(asked) { Scheme = Uri.UriSchemeHttp, Port = -1 }.Uri;
        try
        {
            return await base.SendAsync(request, cancellationToken);
        }
        finally
        {
            request.RequestUri = asked;
        }
    }
}
