using Hasana.Application.GitHub;
using Hasana.Application.Import;
using Hasana.Application.Slack;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Shortcuts;
using Microsoft.AspNetCore.Components.Routing;

namespace Hasana.Server.Client.Layout;

/// <summary>A page the side navigation lists, by the key of its name in <see cref="Localisation.Strings" />.</summary>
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

    /// <summary>The pages for workspace admins alone.</summary>
    public static readonly IReadOnlyList<MenuPlace> ADMIN =
    [
        new("OrganisationSettings", OrganisationSettingsPage.ROUTE, IconName.Settings),
        new("People", PeoplePage.ROUTE, IconName.Person) { Match = NavLinkMatch.All },
        new("InvitePeople", InvitesPage.ROUTE, IconName.Invite),
        new("SignInProvider", SignInProviderPage.ROUTE, IconName.Key) { Id = "nav-sign-in-provider" },
        new("TeamSource", TeamSourcePage.ROUTE, IconName.Exchange) { Id = "nav-team-source" },
        new("GitHub", GitHubRoutes.SETTINGS_PAGE, IconName.Link) { Id = "nav-github" },
        new("Slack", SlackRoutes.SETTINGS_PAGE, IconName.Bell) { Id = "nav-slack" },
        new("ImportFromAsana", RawCrawlRoutes.PAGE, IconName.Archive) { Id = "nav-import" },
        new("DeletedItems", DeletedPage.ROUTE, IconName.Trash) { Id = "nav-deleted" },
        new("AgentConnections", AgentConnectionsPage.ROUTE, IconName.Key) { Id = "nav-agent-connections" },
    ];

    /// <summary>The element id of the page's link in the side navigation; null for none.</summary>
    public string? Id { get; init; }

    /// <summary>How the address must match for the page to show as current.</summary>
    public NavLinkMatch Match { get; init; } = NavLinkMatch.Prefix;

    /// <summary>The Shortcut that opens the page; null for none.</summary>
    public Shortcut? Shortcut { get; init; }

    /// <summary>Whether <paramref name="path" /> is the page's, or one under it where those count as the page too.</summary>
    public bool IsAt(string path) =>
        Match == NavLinkMatch.All ? path.Equals(Href, StringComparison.OrdinalIgnoreCase) : path.StartsWith(Href, StringComparison.OrdinalIgnoreCase);
}
