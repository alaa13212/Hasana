using Hasana.Application.Drafts;
using Hasana.RemoteService;
using Microsoft.AspNetCore.Components.WebAssembly.Http;

namespace Hasana.Server.Client.Browser;

/// <summary>Lets a draft save finish although the page it was sent from is closed or left.</summary>
public sealed class KeptAliveSaveHandler : DelegatingHandler
{
    // The largest save sent kept-alive, in bytes.
    private const long MAX_BYTES = 32 * 1024;
    private const string KEEP_ALIVE = "keepalive";

    private static readonly string ROUTE =
        $"/{RemoteRoutes.PREFIX}/{nameof(IDraftService)[1..]}/{nameof(IDraftService.SaveDraftAsync)[..^"Async".Length]}";

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request is { Content: { } content, RequestUri.AbsolutePath: var path } && path == ROUTE)
        {
            await content.LoadIntoBufferAsync(cancellationToken);
            if (content.Headers.ContentLength <= MAX_BYTES)
                request.SetBrowserRequestOption(KEEP_ALIVE, true);
        }

        return await base.SendAsync(request, cancellationToken);
    }
}
