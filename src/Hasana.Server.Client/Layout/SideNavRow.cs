using Hasana.Application.Pins;
using Hasana.Application.SavedSearches;
using Hasana.Application.Search;
using Hasana.Domain.Pins;
using Hasana.Server.Client.Navigation;

namespace Hasana.Server.Client.Layout;

/// <summary>A place in the side navigation that the person put there and can move.</summary>
/// <param name="Key">The element id of the row's link.</param>
/// <param name="Href">Where the row leads, relative to the app's base.</param>
public sealed record SideNavRow(long Id, string Key, string Name, string Href)
{
    private static readonly int KIND_COUNT = Enum.GetValues<PinKind>().Length;

    /// <summary>Whether the page open is the row's.</summary>
    public bool IsCurrent { get; init; }

    /// <summary>The name of what the place belongs to, after its own; null for none.</summary>
    public string? Within { get; init; }

    /// <summary>The element id of the handle that moves the row.</summary>
    public string HandleId => $"{Key}-handle";

    /// <summary>The row of <paramref name="pin" />.</summary>
    public static SideNavRow From(PinListing pin, bool isCurrent) => new(IdOf(pin.Subject), $"pinned-{PinAddress.KeyOf(pin.Subject)}", pin.Name, RelativeOf(PinAddress.PathOf(pin)))
    {
        IsCurrent = isCurrent,
        Within = pin.PlaceName,
    };

    /// <summary>The row of <paramref name="search" />.</summary>
    public static SideNavRow From(SavedSearchListing search, bool isCurrent) => new(search.Id, $"saved-search-{search.Id}", search.Name, RelativeOf(SearchAddress.WriteSaved(search.LinkKey))) { IsCurrent = isCurrent };

    /// <summary>The id of the row of a Pin on <paramref name="subject" />, which no other Pin of any kind has.</summary>
    public static long IdOf(PinSubject subject) => (subject.Id * KIND_COUNT) + (long)subject.Kind;

    private static string RelativeOf(string path) => path.TrimStart('/');
}
