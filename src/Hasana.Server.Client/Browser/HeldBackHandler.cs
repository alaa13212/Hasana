using Hasana.Application.AuthenticatorCodes;
using Hasana.Server.Client.Extensions;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Browser;

/// <summary>Sends the browser to the Authenticator code page, with a full reload, when the server answers that a call was held back until the person adds an authenticator code.</summary>
public sealed class HeldBackHandler(NavigationManager navigation) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        HttpResponseMessage response = await base.SendAsync(request, cancellationToken);
        if (response.Headers.Contains(IAuthenticatorCodeGate.HELD_BACK_HEADER))
            navigation.GoToAuthenticatorCode();

        return response;
    }
}
