using Hasana.Application.GitHub;
using Hasana.Application.Import;
using Hasana.Application.SignIn;
using Hasana.Application.Slack;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components.Routing;

namespace Hasana.Server.Client.Layout;

/// <summary>Pages of the settings that belong together, by the key of their name in <see cref="Localisation.Strings" />.</summary>
public sealed record SettingsGroup(string NameKey, IReadOnlyList<MenuPlace> Places)
{
    private static readonly SettingsGroup YOURS = new("SettingsYours",
    [
        new("Preferences", PreferencesPage.ROUTE, IconName.Language) { Id = "settings-preferences" },
        new("NoticeChannels", NoticeChannelsPage.ROUTE, IconName.Bell) { Id = "settings-notice-channels" },
        new("ChangePassword", ChangePasswordPage.ROUTE, IconName.Lock) { Id = "settings-change-password" },
        new("AuthenticatorCode", AuthenticatorCodePage.ROUTE, IconName.Key) { Id = "settings-authenticator-code" },
        new("ConnectedAgents", ConnectedAgentsPage.ROUTE, IconName.PlugConnected) { Id = "settings-connected-agents" },
    ]);

    private static readonly IReadOnlyList<SettingsGroup> FOR_ADMINS =
    [
        new("SettingsWorkspace",
        [
            new("OrganisationSettings", OrganisationSettingsPage.ROUTE, IconName.Settings) { Id = "settings-organisation" },
            new("ImportFromAsana", RawCrawlRoutes.PAGE, IconName.Archive) { Id = "settings-import" },
            new("DeletedItems", DeletedPage.ROUTE, IconName.Trash) { Id = "settings-deleted" },
        ]),
        new("SettingsAccess",
        [
            new("People", PeoplePage.ROUTE, IconName.Person) { Id = "settings-people", Match = NavLinkMatch.All },
            new("InvitePeople", InvitesPage.ROUTE, IconName.Invite) { Id = "settings-invites" },
            new("SignInProvider", SignInProviderPage.ROUTE, IconName.Key) { Id = "settings-sign-in-provider" },
            new("TeamSource", TeamSourcePage.ROUTE, IconName.Exchange) { Id = "settings-team-source" },
        ]),
        new("SettingsConnections",
        [
            new("GitHub", GitHubRoutes.SETTINGS_PAGE, IconName.Link) { Id = "settings-github" },
            new("Slack", SlackRoutes.SETTINGS_PAGE, IconName.At) { Id = "settings-slack" },
            new("AgentConnections", AgentConnectionsPage.ROUTE, IconName.PlugConnected) { Id = "settings-agent-connections" },
        ]),
    ];

    /// <summary>The groups <paramref name="person" /> may open, their own first, without a password to change where <paramref name="state" />, null while unknown, says they sign in without one.</summary>
    public static IReadOnlyList<SettingsGroup> For(SignedInPerson person, SignInState? state)
    {
        if (person.IsWorkspaceAdmin)
            return [YOURS, .. FOR_ADMINS];

        return state is { IsPasswordForOthersOnly: true } ? [YOURS with { Places = [.. YOURS.Places.Where(place => place.Href != ChangePasswordPage.ROUTE)] }] : [YOURS];
    }
}
