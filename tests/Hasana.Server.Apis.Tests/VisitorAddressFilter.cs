using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;

namespace Hasana.Server.Apis.Tests;

/// <summary>Has every request come from the address <paramref name="read" /> gives, which a server in memory otherwise lacks.</summary>
internal sealed class VisitorAddressFilter(Func<IPAddress> read) : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use((http, following) =>
        {
            http.Connection.RemoteIpAddress = read();
            return following(http);
        });
        next(app);
    };
}
