using AngleSharp.Dom;
using Bunit;
using Hasana.Application.SignIn;
using Hasana.Server.Client.Layout;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>The one place of every setting: its first page, and what stands beside each of its pages.</summary>
public sealed class SettingsAreaTests : LocalisedContextBase
{
    private static readonly SignedInPerson OMAR = new(2, "Omar Haddad", false, HasLetterShortcuts: true);

    private static readonly string[] YOURS = ["settings-preferences", "settings-notice-channels", "settings-change-password", "settings-authenticator-code", "settings-connected-agents"];

    private static readonly string[] FOR_ADMINS =
    [
        "settings-organisation", "settings-import", "settings-deleted", "settings-people", "settings-invites", "settings-sign-in-provider", "settings-team-source", "settings-github", "settings-slack",
        "settings-agent-connections",
    ];

    [Theory]
    [InlineData("en", "Yours", "Workspace", "People and access", "Connections")]
    [InlineData("ar", "إعداداتك", "مساحة العمل", "الأشخاص والوصول", "الارتباطات")]
    public void The_first_page_gathers_every_setting_of_an_admin_in_groups(string code, params string[] groups)
    {
        UseLanguage(code);

        IRenderedComponent<SettingsPage> page = RenderSignedIn<SettingsPage>(DefaultServerAnswers.ADMIN);

        Assert.Equal(groups, page.FindAll("#settings-groups h2").Select(heading => heading.TextContent.Trim()));
        Assert.Equal([.. YOURS, .. FOR_ADMINS], page.FindAll(".settings-card").Select(card => card.Id));
        Assert.All(page.FindAll(".settings-card-hint"), hint => Assert.DoesNotContain("SettingsAbout", hint.TextContent, StringComparison.Ordinal));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void Somebody_else_finds_only_their_own_settings()
    {
        UseLanguage("en");

        IRenderedComponent<SettingsPage> page = RenderSignedIn<SettingsPage>(OMAR);

        Assert.Equal(YOURS, page.FindAll(".settings-card").Select(card => card.Id));
    }

    [Fact]
    public void Changing_a_password_is_offered_to_admins_alone_where_only_they_sign_in_with_one()
    {
        UseLanguage("en");

        Assert.Equal(YOURS.Except(["settings-change-password"]), OfferedTo(OMAR));
        Assert.Contains("settings-change-password", OfferedTo(DefaultServerAnswers.ADMIN));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Every_settings_page_stands_beside_the_others_with_a_way_back(string code)
    {
        UseLanguage(code);
        Services.GetRequiredService<NavigationManager>().NavigateTo(PeoplePage.ROUTE);

        IRenderedComponent<SettingsArea> area = RenderSignedIn<SettingsArea>(DefaultServerAnswers.ADMIN, parameters => parameters.Add(layout => layout.Body, "<p id=\"open-page\"></p>"));

        Assert.Single(area.FindAll("#open-page"));
        Assert.Equal(SettingsPage.ROUTE, area.Find("#settings-back").GetAttribute("href"));
        IElement open = Assert.Single(area.FindAll(".settings-nav .menu-active"));
        Assert.Equal("settings-people", open.Id);
    }

    [Theory]
    [InlineData("en", "Your picture", "Language", "Appearance", "Keyboard shortcuts")]
    [InlineData("ar", "صورتك", "اللغة", "المظهر", "اختصارات لوحة المفاتيح")]
    public void Preferences_hold_what_a_person_picks_about_the_look_and_the_language(string code, params string[] sections)
    {
        UseLanguage(code);

        IRenderedComponent<PreferencesPage> page = RenderSignedIn<PreferencesPage>(OMAR);

        Assert.Equal(sections, page.FindAll("h2").Where(heading => heading.Closest("dialog") is null).Select(heading => heading.TextContent.Trim()));
        AssertFitsAPhone(page);
    }

    /// <summary>The ids of the settings the shell offers <paramref name="person" /> beside a settings page where only workspace admins sign in with a password.</summary>
    private IEnumerable<string?> OfferedTo(SignedInPerson person)
    {
        Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default), new SignInState(true, person, false, IsProviderConnected: true, IsPasswordForAdminsOnly: true));
        IRenderedComponent<MainLayout> shell = Render<MainLayout>(parameters => parameters.Add(layout => layout.Body, (RenderFragment)(builder =>
        {
            builder.OpenComponent<SettingsPage>(0);
            builder.CloseComponent();
        })));
        return shell.FindAll(".settings-card").Select(card => card.Id);
    }
}
