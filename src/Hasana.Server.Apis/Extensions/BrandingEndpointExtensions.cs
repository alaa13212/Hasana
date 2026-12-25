using Hasana.Application.Branding;
using Hasana.Application.Forms;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;

namespace Hasana.Server.Apis.Extensions;

public static class BrandingEndpointExtensions
{
    private const string LASTING_CACHE = "public, max-age=31536000, immutable";
    private const string PRIVATE_CACHE = "private, no-store";
    private const string PAGE_CACHE = "no-cache";

    /// <summary>Tells the service worker that an address answered with the app's page, not with one of its own.</summary>
    private const string APP_PAGE_HEADER = "X-Hasana-Page";
    private const string APP_PAGE = "app";
    private const string ROBOTS_HEADER = "X-Robots-Tag";
    private const string NOT_LISTED = "noindex, nofollow";
    private const string PAGE = "index.html";
    private const string PAGE_TYPE = "text/html; charset=utf-8";
    private const string FAVICON_SLOT = $"rel=\"icon\" type=\"image/png\" href=\"{BrandingRoutes.DEFAULT_ICON}\"";
    private const string HOME_ICON_SLOT = $"rel=\"apple-touch-icon\" href=\"{BrandingRoutes.DEFAULT_ICON}\"";

    /// <summary>Puts the branded page before the static file of the same address.</summary>
    private const int PAGE_ORDER = int.MinValue;

    /// <summary>The longest the page waits for the organisation's branding.</summary>
    private static readonly TimeSpan BRANDING_WAIT = TimeSpan.FromSeconds(3);

    /// <summary>Maps the logos' addresses, open to everyone who reaches the sign-in page.</summary>
    public static IEndpointRouteBuilder MapBrandLogos(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet($"/{BrandingRoutes.LOGOS}/{{id:long}}/{{image}}", DownloadAsync).AllowAnonymous();
        return endpoints;
    }

    /// <summary>
    ///     Serves the interface's page for every other address, already carrying the brand colours and icons, or with
    ///     Hasana's own look when they cannot be read, and keeps the pages where Forms are filled in out of search engines.
    /// </summary>
    public static IEndpointRouteBuilder MapBrandedPage(this IEndpointRouteBuilder endpoints)
    {
        string[] methods = [HttpMethods.Get, HttpMethods.Head];
        endpoints.MapFallback((Delegate)PageAsync).WithMetadata(new HttpMethodMetadata(methods));
        endpoints.MapMethods($"/{PAGE}", methods, (Delegate)PageAsync).WithOrder(PAGE_ORDER);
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
        headers.XContentTypeOptions = SecurityHeaderValues.NO_SNIFF;
        headers.ContentSecurityPolicy = SecurityHeaderValues.SANDBOXED_PICTURE;
        return Results.Stream(logo.Content, logo.ContentType);
    }

    private static async Task<IResult> PageAsync(HttpContext http)
    {
        IFileInfo file = http.RequestServices.GetRequiredService<IWebHostEnvironment>().WebRootFileProvider.GetFileInfo(PAGE);
        if (!file.Exists)
            return Results.NotFound();

        using StreamReader reader = new(file.CreateReadStream());
        string page = await reader.ReadToEndAsync(http.RequestAborted);
        try
        {
            page = Branded(page, await ReadBrandingAsync(http));
        }
        catch (Exception exception) when (!http.RequestAborted.IsCancellationRequested)
        {
            http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(BrandingEndpointExtensions))
                .LogError(exception, "Branding: reading it for Path={Path} failed; the page is served with Hasana's own look.", http.Request.Path);
        }

        http.Response.Headers.CacheControl = PAGE_CACHE;
        http.Response.Headers[APP_PAGE_HEADER] = APP_PAGE;
        if (FormLink.TryRead(http.Request.Path, out _))
            http.Response.Headers[ROBOTS_HEADER] = NOT_LISTED;

        return Results.Content(page, PAGE_TYPE);
    }

    private static async Task<OrganisationBranding> ReadBrandingAsync(HttpContext http)
    {
        using CancellationTokenSource wait = CancellationTokenSource.CreateLinkedTokenSource(http.RequestAborted);
        wait.CancelAfter(BRANDING_WAIT);
        return await http.RequestServices.GetRequiredService<IOrganisationBrandingService>().GetAsync(wait.Token);
    }

    /// <summary><paramref name="page" /> with the brand style sheet and icons of <paramref name="branding" />.</summary>
    private static string Branded(string page, OrganisationBranding branding)
    {
        page = page.Replace(StyleElement(string.Empty), StyleElement(BrandStyle.Css(branding.Colour, branding.DarkColour)));
        if (branding.LogoId is not { } logoId)
            return page;

        return page.Replace(FAVICON_SLOT, FAVICON_SLOT.Replace(BrandingRoutes.DEFAULT_ICON, BrandingRoutes.LogoPathOf(logoId, LogoImage.Favicon)))
            .Replace(HOME_ICON_SLOT, HOME_ICON_SLOT.Replace(BrandingRoutes.DEFAULT_ICON, BrandingRoutes.LogoPathOf(logoId, LogoImage.HomeIcon)));
    }

    private static string StyleElement(string css) => $"<style id=\"brand-style\">{css}</style>";
}
