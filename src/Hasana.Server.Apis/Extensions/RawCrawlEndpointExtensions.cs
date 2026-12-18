using Hasana.Application.Import;
using Hasana.Application.Refusals;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Extensions;

public static class RawCrawlEndpointExtensions
{
    private const string ZIP_CONTENT_TYPE = "application/zip";

    /// <summary>Maps the addresses under <see cref="RawCrawlRoutes.PREFIX" /> a project's Raw crawl is downloaded from, open to workspace admins only.</summary>
    public static IEndpointRouteBuilder MapRawCrawl(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet($"/{RawCrawlRoutes.PREFIX}/{{projectId:long}}", DownloadAsync).RequireAuthorization();
        return endpoints;
    }

    private static async Task<IResult> DownloadAsync(long projectId, HttpContext http)
    {
        IRawCrawlDownloadService downloads = http.RequestServices.GetRequiredService<IRawCrawlDownloadService>();
        try
        {
            if (await downloads.OpenAsync(projectId, http.RequestAborted) is not { } zip)
                return Results.NotFound();

            http.Response.Headers.ContentDisposition = zip.Disposition;
            return Results.Stream(output => zip.WriteAsync(output, http.RequestAborted), ZIP_CONTENT_TYPE);
        }
        catch (RefusedException)
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }
    }
}
