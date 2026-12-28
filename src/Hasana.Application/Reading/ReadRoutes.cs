using Hasana.Application.Activity;
using Hasana.Application.Search;
using Hasana.RemoteService;

namespace Hasana.Application.Reading;

/// <summary>Tells the calls that only read from those that may change something.</summary>
public static class ReadRoutes
{
    /// <summary>What the names of calls that change nothing start with.</summary>
    private static readonly string[] PREFIXES = ["Get", "Has", "Find", "List", "Search", "Suggest", "Check", "Count"];

    private static readonly string VISIT = RemoteRoutes.RouteOf(nameof(ITaskVisitService), nameof(ITaskVisitService.VisitAsync));

    private static readonly string NAME = RemoteRoutes.RouteOf(nameof(ISearchService), nameof(ISearchService.NameAsync));

    /// <summary>Whether calling <paramref name="route" /> changes nothing, as its name says.</summary>
    public static bool IsRead(string route) =>
        route == NAME || PREFIXES.Any(prefix => route[(route.IndexOf('/') + 1)..].StartsWith(prefix, StringComparison.Ordinal));

    /// <summary>Whether calling <paramref name="route" /> changes something that no read answers.</summary>
    public static bool IsNote(string route) => route == VISIT;
}
