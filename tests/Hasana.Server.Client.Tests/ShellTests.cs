using System.Globalization;
using AngleSharp.Dom;
using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.AuthenticatorCodes;
using Hasana.Application.Branding;
using Hasana.Application.Inbox;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Localisation;
using Hasana.Application.Projects;
using Hasana.Application.SignIn;
using Hasana.Domain.Localisation;
using Hasana.Server.Client.Layout;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Navigation;
using Hasana.Server.Client.Localisation;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class ShellTests : LocalisedContextBase
{
    private const string SET_ROOT_ATTRIBUTE = "document.documentElement.setAttribute";

    [Theory]
    [InlineData("en", "Settings", "Home", "Language", "Sign out")]
    [InlineData("ar", "الإعدادات", "الرئيسية", "اللغة", "تسجيل الخروج")]
    public void Shell_speaks_its_language(string code, string settings, string home, string language, string signOut)
    {
        UseLanguage(code);

        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        shell.Find("#account-menu").Click();

        Assert.Equal(settings, shell.Find("#account-menu").GetAttribute("aria-label"));
        Assert.Equal(settings, shell.Find("#account-menu").GetAttribute("title"));
        Assert.Equal(home, shell.Find(".drawer-side a[href='']").TextContent);
        Assert.Equal(language, shell.Find("dialog h2").TextContent);
        Assert.Equal(signOut, shell.Find("#sign-out").TextContent.Trim());
    }

    [Fact]
    public async Task Pinned_projects_are_listed_under_the_work_menu_and_follow_each_pin()
    {
        UseLanguage("en");
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        Assert.Empty(shell.FindAll("#pinned-projects"));

        Server.Answer<IProjectService, IReadOnlyList<ProjectSummary>>(service => service.GetActiveProjectsAsync(default),
            [DefaultServerAnswers.PROJECTS[0], DefaultServerAnswers.PROJECTS[1] with { IsPinned = true }]);
        await shell.InvokeAsync(() => Services.GetRequiredService<IPinnedProjects>().SetAsync(DefaultServerAnswers.LAUNCH, true));

        Assert.Equal("Pinned projects", shell.Find("#pinned-projects .menu-title").TextContent);
        Assert.Equal("projects/1", Assert.Single(shell.FindAll("#pinned-projects a")).GetAttribute("href"));
        Server.Answer<IProjectService, IReadOnlyList<ProjectSummary>>(service => service.GetActiveProjectsAsync(default), DefaultServerAnswers.PROJECTS);
        await shell.InvokeAsync(() => Services.GetRequiredService<IPinnedProjects>().SetAsync(DefaultServerAnswers.LAUNCH, false));
        Assert.Empty(shell.FindAll("#pinned-projects"));
    }

    [Fact]
    public async Task Only_the_pinned_project_shows_as_current_on_its_page_and_Projects_does_on_any_other()
    {
        UseLanguage("en");
        Server.Answer<IProjectService, IReadOnlyList<ProjectSummary>>(service => service.GetActiveProjectsAsync(default),
            [DefaultServerAnswers.PROJECTS[0], DefaultServerAnswers.PROJECTS[1] with { IsPinned = true }]);
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        await shell.InvokeAsync(() => Services.GetRequiredService<IPinnedProjects>().SetAsync(DefaultServerAnswers.LAUNCH, true));
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();

        navigation.NavigateTo(ProjectPage.RouteOf(DefaultServerAnswers.LAUNCH));
        Assert.Equal(["projects/1"], CurrentPlaces());

        navigation.NavigateTo(ProjectPage.RouteOf(DefaultServerAnswers.LAUNCH + 10));
        Assert.Equal(["projects"], CurrentPlaces());

        IEnumerable<string?> CurrentPlaces() => shell.FindAll(".app-sidebar a.active, .app-sidebar a.menu-active").Select(link => link.GetAttribute("href"));
    }

    [Theory]
    [InlineData("en", "Inbox")]
    [InlineData("ar", "الوارد")]
    public void The_navigation_links_to_the_Inbox_in_the_interface_language(string code, string inbox)
    {
        UseLanguage(code);

        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        Assert.StartsWith(inbox, shell.Find(".drawer-side a[href=inbox]").TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "2 new")]
    [InlineData("ar", "2 جديد")]
    public async Task The_navigation_counts_what_is_new_in_the_Inbox_and_follows_it_live(string code, string words)
    {
        UseLanguage(code);
        StubChangeFeed feed = new();
        Services.AddSingleton<IChangeFeed>(feed);

        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        Assert.Equal("2", shell.Find("a[href=inbox] .nav-count").TextContent);
        Assert.Equal("true", shell.Find("a[href=inbox] .nav-count").GetAttribute("aria-hidden"));
        Assert.Equal(words, shell.Find("a[href=inbox] .sr-only").TextContent);
        Assert.Single(Server.CallsTo<IInboxService>(service => service.GetQueuesAsync(default)));

        DefaultServerAnswers.AnswerInbox(Server, []);
        await shell.InvokeAsync(() => feed.RaiseAsync(new LiveItem(LiveItemKind.Inbox, DefaultServerAnswers.ADMIN.Id)));

        Assert.Empty(shell.FindAll("a[href=inbox] .nav-count, a[href=inbox] .sr-only"));
        Assert.Equal(2, Server.CallsTo<IInboxService>(service => service.GetQueuesAsync(default)).Count);
    }

    [Fact]
    public void Opening_another_page_does_not_count_the_Inbox_again()
    {
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        shell.InvokeAsync(() => Services.GetRequiredService<NavigationManager>().NavigateTo(ProjectsPage.ROUTE));

        Assert.Single(Server.CallsTo<IInboxService>(service => service.GetQueuesAsync(default)));
    }

    [Fact]
    public void A_long_count_of_new_items_is_cut_at_99()
    {
        Server.Answer<IInboxService, IReadOnlyList<InboxQueueSummary>>(service => service.GetQueuesAsync(default), [new InboxQueueSummary(default, 120)]);

        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        Assert.Equal("99+", shell.Find("a[href=inbox] .nav-count").TextContent);
        Assert.Equal("120 new", shell.Find("a[href=inbox] .sr-only").TextContent);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Shell_is_built_from_daisyUI_components(string code)
    {
        UseLanguage(code);

        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        Assert.NotNull(shell.Find("nav.navbar"));
        Assert.NotNull(shell.Find(".drawer > input.drawer-toggle"));
        shell.Find("#account-menu").Click();
        Assert.NotNull(shell.Find(".dropdown > .dropdown-content.action-menu"));
        IElement dialog = shell.Find("dialog.modal");
        Assert.Equal(dialog.Id, shell.Find("[command=show-modal]").GetAttribute("commandfor"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_click_outside_the_open_account_menu_closes_it(string code)
    {
        UseLanguage(code);
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        shell.Find("#account-menu").Click();
        Assert.Equal("true", shell.Find("#account-menu").GetAttribute("aria-expanded"));

        shell.Find(".dropdown > button[aria-hidden=true]").Click();

        Assert.Empty(shell.FindAll("#account-menu-content"));
        Assert.Equal("false", shell.Find("#account-menu").GetAttribute("aria-expanded"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Escape_closes_the_account_menu_and_returns_to_its_button(string code)
    {
        UseLanguage(code);
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        shell.Find("#account-menu").Click();

        shell.Find("#account-authenticator-code").KeyDown("Escape");

        Assert.Empty(shell.FindAll("#account-menu-content"));
        JSInterop.VerifyFocusAsyncInvoke();
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Opening_a_place_in_the_account_menu_closes_it(string code)
    {
        UseLanguage(code);
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        shell.Find("#account-menu").Click();

        shell.InvokeAsync(() => Services.GetRequiredService<NavigationManager>().NavigateTo(AuthenticatorCodePage.ROUTE));

        Assert.Empty(shell.FindAll("#account-menu-content"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Shell_fits_a_phone_in_either_direction(string code)
    {
        UseLanguage(code);

        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        IElement drawer = shell.Find(".drawer");
        Assert.DoesNotContain("drawer-open", drawer.ClassList);
        Assert.Contains("lg:drawer-open", drawer.ClassList);
        Assert.Equal("shell-drawer", shell.Find(".navbar label").GetAttribute("for"));
        AssertFitsAPhone(shell);
    }

    [Theory]
    [InlineData("en", "ltr")]
    [InlineData("ar", "rtl")]
    public async Task Starting_sets_lang_and_dir_on_html(string picked, string direction)
    {
        UseLanguage("en");
        JSInterop.Setup<string?>("localStorage.getItem", _ => true).SetResult(picked);

        await Services.GetRequiredService<LanguageSelection>().StartAsync(null);

        IReadOnlyList<JSRuntimeInvocation> calls = JSInterop.VerifyInvoke(SET_ROOT_ATTRIBUTE, calledTimes: 2);
        Assert.Equal(["lang", picked], calls[0].Arguments);
        Assert.Equal(["dir", direction], calls[1].Arguments);
    }

    [Theory]
    [InlineData("fr-FR", "ar", "ar")]
    [InlineData("en-GB", "ar", "en")]
    [InlineData("fr-FR", null, "en")]
    public async Task A_browser_in_no_listed_language_starts_in_the_organisations(string browser, string? organisation, string expected)
    {
        UseLanguage("en");
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(browser);
        JSInterop.Setup<string?>("localStorage.getItem", _ => true).SetResult(null);

        await Services.GetRequiredService<LanguageSelection>().StartAsync(Language.Find(organisation));

        Assert.Equal(["lang", expected], JSInterop.VerifyInvoke(SET_ROOT_ATTRIBUTE, calledTimes: 2)[0].Arguments);
    }

    [Fact]
    public void The_first_visit_to_a_fresh_install_goes_to_the_Setup_page()
    {
        UseLanguage("en");
        Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default), new SignInState(false, null, false));

        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        Assert.EndsWith("/setup", Services.GetRequiredService<NavigationManager>().Uri);
        Assert.Empty(shell.FindAll("nav"));
    }

    [Fact]
    public void Without_a_session_the_shell_goes_to_sign_in()
    {
        UseLanguage("en");
        Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default), new SignInState(true, null, false));

        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        Assert.EndsWith("/sign-in", Services.GetRequiredService<NavigationManager>().Uri);
        Assert.Empty(shell.FindAll("nav"));
    }

    [Fact]
    public void The_shell_names_who_is_signed_in_as_they_typed_it()
    {
        UseLanguage("en");

        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        shell.Find("#account-menu").Click();

        IElement name = shell.Find(".dropdown-content bdi[dir=auto]");
        Assert.Equal(DefaultServerAnswers.ADMIN.Name, name.TextContent);
    }

    [Theory]
    [InlineData(true, new[] { "Home", "My tasks", "Inbox", "Projects", "Portfolios", "Goals", "Teams", "Reports", "Organisation settings", "People", "Invite people", "Sign-in provider", "Team source", "GitHub", "Slack", "Import from Asana", "Deleted items", "Agent connections" })]
    [InlineData(false, new[] { "Home", "My tasks", "Inbox", "Projects", "Portfolios", "Goals", "Teams", "Reports" })]
    public void Only_a_workspace_admin_finds_the_admin_places_in_the_menu(bool isWorkspaceAdmin, string[] places)
    {
        UseLanguage("en");
        DefaultServerAnswers.AnswerInbox(Server, []);
        Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default),
            new SignInState(true, DefaultServerAnswers.ADMIN with { IsWorkspaceAdmin = isWorkspaceAdmin }, false));

        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        Assert.Equal(places, shell.FindAll(".drawer-side a").Select(link => link.TextContent));
    }

    [Fact]
    public void The_authenticator_code_is_in_the_account_menu_as_a_personal_setting()
    {
        UseLanguage("en");

        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        shell.Find("#account-menu").Click();

        IElement link = shell.Find(".dropdown-content #account-authenticator-code");
        Assert.Equal(AuthenticatorCodePage.ROUTE, link.GetAttribute("href"));
        Assert.Equal("Authenticator code", link.TextContent.Trim());
    }

    [Theory]
    [InlineData("/projects", false)]
    [InlineData("/people", true)]
    [InlineData("/people/7", false)]
    [InlineData("/admin/team-source", true)]
    public void The_admin_places_start_folded_away_unless_one_of_them_is_open(string path, bool isOpen)
    {
        UseLanguage("en");
        Services.GetRequiredService<NavigationManager>().NavigateTo(path);

        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        Assert.Equal(isOpen, shell.Find("#admin-menu").HasAttribute("open"));
        Assert.Equal(isOpen, shell.FindAll("#admin-menu a.menu-active").Count == 1);
    }

    [Theory]
    [InlineData("en", "Language", "Sign out")]
    [InlineData("ar", "اللغة", "تسجيل الخروج")]
    public void A_person_who_must_add_an_authenticator_code_gets_only_the_logo_the_language_and_Sign_out_around_it(string code, string language, string signOut)
    {
        UseLanguage(code);

        IRenderedComponent<MainLayout> shell = RenderHeld();

        Assert.Equal(AuthenticatorCodePage.ROUTE, Assert.Single(Services.GetRequiredService<BunitNavigationManager>().History).Uri);
        Assert.NotNull(shell.Find(".entry-card #start-setup"));
        Assert.NotNull(shell.Find(".entry > .brand-block"));
        Assert.Contains(language, shell.Find("label:has(select)").TextContent, StringComparison.Ordinal);
        Assert.Equal([signOut], shell.FindAll("button:not(#start-setup)").Where(button => button.Closest("dialog") is null).Select(button => button.TextContent.Trim()));
        Assert.Empty(shell.FindAll("nav, a, dialog:not(#sign-out-question), .drawer-side, #search-box"));
        AssertFitsAPhone(shell);
    }

    [Fact]
    public void Nothing_held_back_from_a_person_who_must_add_an_authenticator_code_is_asked_for()
    {
        RenderHeld();

        int allowed = Server.CallsTo<ISignInService>(service => service.GetStateAsync(default)).Count
            + Server.CallsTo<IAuthenticatorCodeService>(service => service.GetStatusAsync(default)).Count
            + Server.CallsTo<IOrganisationBrandingService>(service => service.GetAsync(default)).Count;
        Assert.Equal(allowed, Server.Routes.Count);
    }

    [Fact]
    public void Going_back_from_the_authenticator_code_page_does_not_open_the_page_the_person_was_held_from()
    {
        RenderHeld();

        Assert.True(Assert.Single(Services.GetRequiredService<BunitNavigationManager>().History).Options.ReplaceHistoryEntry);
    }

    [Fact]
    public void An_older_page_opened_again_before_the_authenticator_code_is_added_is_not_drawn()
    {
        IRenderedComponent<MainLayout> shell = RenderHeld();
        BunitNavigationManager navigation = Services.GetRequiredService<BunitNavigationManager>();
        List<string> drawnAt = [];
        shell.Render(parameters => parameters.Add(layout => layout.Body, _ => drawnAt.Add(new Uri(navigation.Uri).AbsolutePath)));

        navigation.NavigateTo("/projects");

        Assert.All(drawnAt, path => Assert.Equal(AuthenticatorCodePage.ROUTE, path));
        NavigationHistory sent = navigation.History.First();
        Assert.Equal((AuthenticatorCodePage.ROUTE, true), (sent.Uri, sent.Options.ReplaceHistoryEntry));
    }

    [Fact]
    public void On_the_authenticator_code_page_a_person_who_must_add_one_stays()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(AuthenticatorCodePage.ROUTE);

        IRenderedComponent<MainLayout> shell = RenderHeld();

        Assert.Single(Services.GetRequiredService<BunitNavigationManager>().History);
        Assert.NotNull(shell.Find("#start-setup"));
    }

    [Fact]
    public void A_person_who_must_add_an_authenticator_code_can_sign_out()
    {
        RenderHeld().Find("#sign-out").Click();

        Assert.Single(Server.CallsTo<ISignInService>(service => service.SignOutAsync(default)));
        Assert.EndsWith("/sign-in", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public void A_person_who_must_add_an_authenticator_code_saves_the_language_they_pick()
    {
        IRenderedComponent<MainLayout> shell = RenderHeld();

        shell.Find("select").Change(Language.LISTED.ToList().IndexOf(Language.ARABIC).ToString(CultureInfo.InvariantCulture));

        Assert.Equal([Language.ARABIC], Server.Sent<IPersonLanguageService, Language?>(service => service.SaveAsync(default, default)));
        Assert.True(Services.GetRequiredService<BunitNavigationManager>().History.First().Options.ForceLoad);
    }

    [Fact]
    public void Signing_out_ends_the_session_and_reloads_at_sign_in()
    {
        UseLanguage("en");
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        shell.Find("#account-menu").Click();

        shell.Find("#sign-out").Click();

        Assert.Single(Server.CallsTo<ISignInService>(service => service.SignOutAsync(default)));
        BunitNavigationManager navigation = Services.GetRequiredService<BunitNavigationManager>();
        Assert.EndsWith("/sign-in", navigation.Uri);
        Assert.True(navigation.History.First().Options.ForceLoad);
    }

    [Theory]
    [InlineData("en", "Invite people")]
    [InlineData("ar", "دعوة الأشخاص")]
    public void A_workspace_admin_finds_invites_in_the_menu(string code, string invite)
    {
        UseLanguage(code);

        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        Assert.Equal(invite, shell.Find(".drawer-side a[href='/invites']").TextContent);
    }

    [Fact]
    public void A_person_who_is_not_a_workspace_admin_has_no_invites_in_the_menu()
    {
        UseLanguage("en");
        Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default),
            new SignInState(true, new SignedInPerson(2, "Omar Haddad", false, HasLetterShortcuts: true), false));

        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        Assert.Empty(shell.FindAll(".drawer-side a[href='/invites']"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Switching_language_on_a_signed_in_page_reloads_that_page_in_the_other_language(string code)
    {
        Language current = UseLanguage(code);
        Language other = Language.LISTED.First(language => language != current);
        BunitNavigationManager navigation = Services.GetRequiredService<BunitNavigationManager>();
        navigation.NavigateTo("projects/1");
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        shell.Find("dialog select").Change(Language.LISTED.ToList().IndexOf(other).ToString(CultureInfo.InvariantCulture));

        Assert.Equal([other], Server.Sent<IPersonLanguageService, Language?>(service => service.SaveAsync(default, default)));
        Assert.Equal(other.Code, JSInterop.VerifyInvoke("localStorage.setItem").Arguments[1]);
        NavigationHistory reload = navigation.History.First();
        Assert.Equal(("http://localhost/projects/1", true), (navigation.ToAbsoluteUri(reload.Uri).AbsoluteUri, reload.Options.ForceLoad));
        Assert.DoesNotContain(navigation.History, entry => entry.Uri.Contains(SignInPage.ROUTE.TrimStart('/'), StringComparison.Ordinal));
    }

    /// <summary>Renders the shell around the authenticator code page for a person who must add a code before they go on.</summary>
    private IRenderedComponent<MainLayout> RenderHeld()
    {
        Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default),
            new SignInState(true, DefaultServerAnswers.ADMIN, false, ShouldAddAuthenticatorCode: true));
        Server.Answer<IAuthenticatorCodeService, AuthenticatorCodeStatus>(service => service.GetStatusAsync(default), new AuthenticatorCodeStatus(true, false, true, true));

        return Render<MainLayout>(parameters => parameters.Add(layout => layout.Body, body =>
        {
            body.OpenComponent<AuthenticatorCodePage>(0);
            body.CloseComponent();
        }));
    }
}
