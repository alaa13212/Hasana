using Hasana.Application.Reading;
using Hasana.RemoteService;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Extensions;

public static class ReadSharingExtensions
{
    private const string PREFIX = "/" + RemoteRoutes.PREFIX;

    /// <summary>Has the steps of each remote call that only reads share what they read, from its start to its end.</summary>
    public static IApplicationBuilder UseReadSharing(this IApplicationBuilder app) => app.Use((http, next) =>
        http.Request.Path.StartsWithSegments(PREFIX, out PathString route) && ReadRoutes.IsRead(route.Value!.TrimStart('/'))
            ? http.RequestServices.GetRequiredService<IReadSharing>().ShareAsync(() => next(http))
            : next(http));
}
