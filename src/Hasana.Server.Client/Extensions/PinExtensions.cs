using System.Globalization;
using System.Web;
using Hasana.Application.Filtering;
using Hasana.Application.Pins;
using Hasana.Server.Client.Navigation;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Extensions;

public static class PinExtensions
{
    private const char PATH_SEPARATOR = '/';

    /// <summary>The Pin of the page open in <paramref name="navigation" />: the named view it shows, else the project, portfolio or team it belongs to; null when none is pinned.</summary>
    public static PinListing? CurrentOf(this IPins pins, NavigationManager navigation)
    {
        string path = PATH_SEPARATOR + navigation.PagePath() + PATH_SEPARATOR;
        string? named = HttpUtility.ParseQueryString(new Uri(navigation.Uri).Query)[NamedViewAddress.QUERY];
        List<PinListing> around = pins.Items.Where(pin => path.StartsWith(PinAddress.PagePathOf(pin) + PATH_SEPARATOR, StringComparison.OrdinalIgnoreCase)).ToList();
        return around.Find(pin => pin.ViewOf is not null && pin.Subject.Id.ToString(CultureInfo.InvariantCulture) == named) ?? around.Find(pin => pin.ViewOf is null);
    }
}
