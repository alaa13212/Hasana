using Hasana.Application.Branding;
using Hasana.Domain.Organisations;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;

namespace Hasana.Server.Apis.Extensions;

public static class BrandingEndpointExtensions
{
    private const string NO_SNIFF = "nosniff";

    /// <summary>What a logo may do when a browser opens its address: load nothing outside itself and run nothing.</summary>
    private const string LOGO_POLICY = "default-src 'none'; style-src 'unsafe-inline'; img-src data:; sandbox";

    private const string LASTING_CACHE = "public, max-age=31536000, immutable";
    private const string PRIVATE_CACHE = "private, no-store";
    private const string PAGE_CACHE = "no-cache";
    private const string PAGE = "index.html";
    private const string PAGE_TYPE = "text/html; charset=utf-8";
    private const string STYLE_SLOT = "<style id=\"brand-style\"></style>";
    private const string FAVICON_SLOT = $"rel=\"icon\" type=\"image/png\" href=\"{BrandingRoutes.DEFAULT_ICON}\"";
    private const string HOME_ICON_SLOT = $"rel=\"apple-touch-icon\" href=\"{BrandingRoutes.DEFAULT_ICON}\"";

    /// <summary>Maps the logos' addresses, open to everyone who reaches the sign-in page.</summary>
    public static IEndpointRouteBuilder MapBrandLogos(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet($"/{BrandingRoutes.LOGOS}/{{id:long}}/{{image}}", DownloadAsync).AllowAnonymous();
        return endpoints;
    }

    /// <summary>Serves the interface's page for every other address, already carrying the brand colours and icons.</summary>
    public static IEndpointRouteBuilder MapBrandedPage(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapFallback((Delegate)PageAsync).WithMetadata(new HttpMethodMetadata([HttpMethods.Get, HttpMethods.Head]));
        return endpoints;
    }

    private static async Task<IResult> DownloadAsync(long id, HttpContext http)
    {
        if (!Enum.TryParse(http.Request.RouteValues["image"]?.ToString(), true, out LogoImage image))
            return Results.NotFound();

        IBrandLogoContentService logos = http.RequestServices.GetRequiredService<IBrandLogoContentService>();
        if (await logos.OpenAsync(id, image, http.RequestAborted) is not { } logo)
            return Results.NotFound();

        IHeaderDictionary headers = http.Response.Headers;
        headers.CacheControl = logo.IsPublic ? LASTING_CACHE : PRIVATE_CACHE;
        headers.XContentTypeOptions = NO_SNIFF;
        headers.ContentSecurityPolicy = LOGO_POLICY;
        return Results.Stream(logo.Content, logo.ContentType);
    }

    private static async Task<IResult> PageAsync(HttpContext http)
    {
        IFileInfo file = http.RequestServices.GetRequiredService<IWebHostEnvironment>().WebRootFileProvider.GetFileInfo(PAGE);
        if (!file.Exists)
            return Results.NotFound();

        using StreamReader reader = new(file.CreateReadStream());
        string page = await reader.ReadToEndAsync(http.RequestAborted);
        OrganisationBranding branding = await http.RequestServices.GetRequiredService<IOrganisationBrandingService>().GetAsync(http.RequestAborted);
        page = page.Replace(STYLE_SLOT, $"<style id=\"brand-style\">{BrandStyle.Css(branding.Colour, branding.DarkColour)}</style>");
        if (branding.LogoId is { } logoId)
        {
            page = page.Replace(FAVICON_SLOT, FAVICON_SLOT.Replace(BrandingRoutes.DEFAULT_ICON, BrandingRoutes.LogoPathOf(logoId, LogoImage.Favicon)))
                .Replace(HOME_ICON_SLOT, HOME_ICON_SLOT.Replace(BrandingRoutes.DEFAULT_ICON, BrandingRoutes.LogoPathOf(logoId, LogoImage.HomeIcon)));
        }

        http.Response.Headers.CacheControl = PAGE_CACHE;
        return Results.Content(page, PAGE_TYPE);
    }
}
