using Microsoft.AspNetCore.Builder;

namespace Hasana.Server.Apis.Extensions;

public static class FramingProtectionExtensions
{
    private const string NEVER_FRAMED = "frame-ancestors 'none'";

    /// <summary>Keeps every page Hasana serves out of the frames of any page, so no click on one is borrowed.</summary>
    public static IApplicationBuilder UseFramingProtection(this IApplicationBuilder app) => app.Use((http, next) =>
    {
        http.Response.OnStarting(() =>
        {
            if (http.Response.ContentType?.StartsWith("text/html", StringComparison.OrdinalIgnoreCase) == true)
            {
                http.Response.Headers.ContentSecurityPolicy = NEVER_FRAMED;
                http.Response.Headers.XFrameOptions = "DENY";
            }

            return Task.CompletedTask;
        });
        return next(http);
    });
}
