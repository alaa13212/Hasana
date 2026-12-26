using System.Net;
using Hasana.Application.SignIn;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Offline;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Browser;

/// <summary>Removes what <paramref name="copies" /> hold and sends the browser to the sign-in page, with a full reload, when the server answers that the session has ended, after running <paramref name="clearDevice" /> when it says that the person's account is deactivated.</summary>
public sealed class SessionEndedHandler(NavigationManager navigation, IDeviceCopies copies, Func<Task> clearDevice) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        HttpResponseMessage response = await base.SendAsync(request, cancellationToken);
        if (response.Headers.Contains(SessionRecheck.DEACTIVATED_HEADER))
            await clearDevice();

        if (response.StatusCode == HttpStatusCode.Unauthorized)
            await navigation.LeaveEndedSessionAsync(copies);

        return response;
    }
}
