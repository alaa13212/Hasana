using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Shortcuts;
using Microsoft.AspNetCore.Components.Routing;

namespace Hasana.Server.Client.Layout;

/// <summary>A page the menus list, by the key of its name in <see cref="Localisation.Strings" />.</summary>
public sealed record MenuPlace(string NameKey, string Href, IconName Icon)
{
    private const int PHONE_COUNT = 4;

    /// <summary>The pages for everyone, those opened most first.</summary>
    public static readonly IReadOnlyList<MenuPlace> EVERYONE =
    [
        new("Home", Home.ROUTE, IconName.Home) { Shortcut = Shortcuts.Shortcut.GoHome },
        new("MyTasks", MyTasksPage.ROUTE, IconName.Check) { Shortcut = Shortcuts.Shortcut.GoToMyTasks },
        new("Inbox", InboxPage.ROUTE, IconName.Inbox) { Shortcut = Shortcuts.Shortcut.GoToInbox },
        new("Projects", ProjectsPage.ROUTE, IconName.Projects) { Shortcut = Shortcuts.Shortcut.GoToProjects },
        new("Portfolios", PortfoliosPage.ROUTE, IconName.Portfolio),
        new("Goals", GoalsPage.ROUTE, IconName.Goal),
        new("Teams", TeamsPage.ROUTE, IconName.Teams) { Shortcut = Shortcuts.Shortcut.GoToTeams },
        new("Reports", ReportsPage.ROUTE, IconName.Report),
    ];

    /// <summary>The pages the bar at the foot of a phone leads to.</summary>
    public static readonly IReadOnlyList<MenuPlace> ON_PHONE = EVERYONE.Take(PHONE_COUNT).ToList();

    /// <summary>The element id of the page's link in the menus; null for none.</summary>
    public string? Id { get; init; }

    /// <summary>How the address must match for the page to show as current.</summary>
    public NavLinkMatch Match { get; init; } = NavLinkMatch.Prefix;

    /// <summary>The Shortcut that opens the page; null for none.</summary>
    public Shortcut? Shortcut { get; init; }

    /// <summary>Whether <paramref name="path" /> is the page's, or one under it where those count as the page too.</summary>
    public bool IsAt(string path) =>
        Match == NavLinkMatch.All ? path.Equals(Href, StringComparison.OrdinalIgnoreCase) : path.StartsWith(Href, StringComparison.OrdinalIgnoreCase);
}
