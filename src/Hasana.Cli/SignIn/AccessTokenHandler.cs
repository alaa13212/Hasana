using System.Net;
using System.Net.Http.Headers;

namespace Hasana.Cli.SignIn;

/// <summary>Sends each request with an access token, and once more with a new one when Hasana turns the first away.</summary>
internal sealed class AccessTokenHandler(SignInKeeper keeper) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.Content is not null)
            await request.Content.LoadIntoBufferAsync(cancellationToken);

        string token = await keeper.GetAccessTokenAsync(null, cancellationToken);
        HttpResponseMessage response = await SendWithAsync(request, token, cancellationToken);
        if (response.StatusCode != HttpStatusCode.Unauthorized)
            return response;

        response.Dispose();
        return await SendWithAsync(request, await keeper.GetAccessTokenAsync(token, cancellationToken), cancellationToken);
    }

    private Task<HttpResponseMessage> SendWithAsync(HttpRequestMessage request, string token, CancellationToken cancellationToken)
    {
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return base.SendAsync(request, cancellationToken);
    }
}
