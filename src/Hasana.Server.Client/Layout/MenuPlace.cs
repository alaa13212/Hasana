using Hasana.Application.GitHub;
using Hasana.Application.Import;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Shortcuts;

namespace Hasana.Server.Client.Layout;

/// <summary>A page the side navigation lists, by the key of its name in <see cref="Localisation.Strings" />.</summary>
public sealed record MenuPlace(string NameKey, string Href, IconName Icon)
{
    /// <summary>The pages for everyone.</summary>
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

    /// <summary>The pages for workspace admins alone.</summary>
    public static readonly IReadOnlyList<MenuPlace> ADMIN =
    [
        new("OrganisationSettings", OrganisationSettingsPage.ROUTE, IconName.Settings),
        new("People", PeoplePage.ROUTE, IconName.Person),
        new("InvitePeople", InvitesPage.ROUTE, IconName.Invite),
        new("SignInProvider", SignInProviderPage.ROUTE, IconName.Key) { Id = "nav-sign-in-provider" },
        new("TeamSource", TeamSourcePage.ROUTE, IconName.Exchange) { Id = "nav-team-source" },
        new("GitHub", GitHubRoutes.SETTINGS_PAGE, IconName.Link) { Id = "nav-github" },
        new("ImportFromAsana", RawCrawlRoutes.PAGE, IconName.Archive) { Id = "nav-import" },
        new("DeletedItems", DeletedPage.ROUTE, IconName.Trash) { Id = "nav-deleted" },
        new("AgentConnections", AgentConnectionsPage.ROUTE, IconName.Key) { Id = "nav-agent-connections" },
    ];

    /// <summary>The element id of the page's link in the side navigation; null for none.</summary>
    public string? Id { get; init; }

    /// <summary>The Shortcut that opens the page; null for none.</summary>
    public Shortcut? Shortcut { get; init; }
}
