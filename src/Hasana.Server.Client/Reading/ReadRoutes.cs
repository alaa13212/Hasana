using Hasana.Application.Search;
using Hasana.RemoteService;

namespace Hasana.Server.Client.Reading;

/// <summary>Tells the calls that only read from those that may change something.</summary>
internal static class ReadRoutes
{
    /// <summary>What the names of calls that change nothing start with.</summary>
    private static readonly string[] PREFIXES = ["Get", "Has", "Find", "List", "Search", "Suggest"];

    private static readonly string NAME = RemoteRoutes.RouteOf(nameof(ISearchService), nameof(ISearchService.NameAsync));

    /// <summary>Whether calling <paramref name="route" /> changes nothing, as its name says.</summary>
    public static bool IsRead(string route) =>
        route == NAME || PREFIXES.Any(prefix => route[(route.IndexOf('/') + 1)..].StartsWith(prefix, StringComparison.Ordinal));
}
