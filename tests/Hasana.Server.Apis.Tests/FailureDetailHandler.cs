using System.Net;
using System.Net.Http.Headers;
using System.Net.Mime;
using Hasana.RemoteService;

namespace Hasana.Server.Apis.Tests;

/// <summary>Gives a remote call that failed on the server without an envelope one whose detail is the body it answered.</summary>
internal sealed class FailureDetailHandler : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        HttpResponseMessage response = await base.SendAsync(request, cancellationToken);
        if (response.StatusCode < HttpStatusCode.InternalServerError || response.Content.Headers.ContentType is { MediaType: MediaTypeNames.Application.Json })
            return response;

        string body = await response.Content.ReadAsStringAsync(cancellationToken);
        response.Content.Dispose();
        response.Content = JsonContent.Create(new RemoteEnvelope
        {
            Status = RemoteStatus.Fault,
            Message = $"{request.RequestUri?.AbsolutePath} answered HTTP {(int)response.StatusCode} without an envelope.",
            Detail = body,
        }, new MediaTypeHeaderValue(MediaTypeNames.Application.Json), RemoteJson.OPTIONS);
        return response;
    }
}
