using Hasana.Domain.Extensions;
using Hasana.RemoteService;

namespace Hasana.Application.Branding;

/// <summary>The addresses logos are read from, which are not remote service calls.</summary>
public static class BrandingRoutes
{
    /// <summary>The icon browsers show while there is no logo, as <c>index.html</c> names it.</summary>
    public const string DEFAULT_ICON = "icon-192.png";

    public const string LOGOS = $"{RemoteRoutes.PREFIX}/branding/logos";

    public static string LogoPathOf(long id, LogoImage image = LogoImage.Original) => $"/{LOGOS}/{id.ToInvariantString()}/{image}";
}
