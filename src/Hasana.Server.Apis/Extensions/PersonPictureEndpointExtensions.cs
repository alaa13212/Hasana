using Hasana.Application.People;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Extensions;

public static class PersonPictureEndpointExtensions
{
    private const string LASTING_CACHE = "private, max-age=31536000, immutable";

    /// <summary>Maps the addresses of Person pictures, open to signed-in people only.</summary>
    public static IEndpointRouteBuilder MapPersonPictures(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet($"/{PersonPictureRoutes.PREFIX}/{{id:long}}/{{size}}", ShowAsync).RequireAuthorization();
        return endpoints;
    }

    private static async Task<IResult> ShowAsync([AsParameters] PersonPictureCopy copy, HttpContext http)
    {
        IPersonPictureContentService pictures = http.RequestServices.GetRequiredService<IPersonPictureContentService>();
        if (await pictures.OpenAsync(copy, http.RequestAborted) is not { } picture)
            return Results.NotFound();

        IHeaderDictionary headers = http.Response.Headers;
        headers.CacheControl = LASTING_CACHE;
        headers.XContentTypeOptions = SecurityHeaderValues.NO_SNIFF;
        headers.ContentSecurityPolicy = SecurityHeaderValues.SANDBOXED_PICTURE;
        return Results.Stream(picture, IPersonPictureContentService.CONTENT_TYPE);
    }
}
