using System.Net;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Browser;

/// <summary>Sends the browser to the sign-in page, with a full reload, when the server answers that the session has ended.</summary>
public sealed class SessionEndedHandler(NavigationManager navigation) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        HttpResponseMessage response = await base.SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
            navigation.NavigateTo(SignInPage.ROUTE, forceLoad: true);

        return response;
    }
}
