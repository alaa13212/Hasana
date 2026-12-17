using Hasana.Domain.Extensions;
using Hasana.RemoteService;

namespace Hasana.Application.Branding;

/// <summary>The addresses logos are read from, which are not remote service calls.</summary>
public static class BrandingRoutes
{
    public const string LOGOS = $"{RemoteRoutes.PREFIX}/branding/logos";

    public static string LogoPathOf(long id, LogoImage image = LogoImage.Original) => $"/{LOGOS}/{id.ToInvariantString()}/{image}";
}
