using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.Inbox;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Domain.Teams;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Layout;
using Hasana.Server.Client.Navigation;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Palette;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>What the shell offers on every page: creating things, the appearance, folding the side navigation, and the bar of a phone.</summary>
public sealed class ShellToolsTests : LocalisedContextBase
{
    private readonly StubBrowserAppearance _appearance = new();
    private readonly StubBrowserStorage _storage = new();
    private readonly StubBrowserElements _elements = new();

    public ShellToolsTests()
    {
        Services.AddSingleton<IBrowserAppearance>(_appearance);
        Services.AddSingleton<IBrowserStorage>(_storage);
        Services.AddSingleton<IBrowserElements>(_elements);
    }

    [Theory]
    [InlineData("en", "Create task", "Create project")]
    [InlineData("ar", "إنشاء مهمة", "إنشاء مشروع")]
    public void Create_offers_a_task_and_a_project_to_whoever_works_on_a_teams_projects(string code, string task, string project)
    {
        UseLanguage(code);
        AnswerRights(TeamRight.WorkOnProjects);
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        shell.Find("#create-menu").Click();

        Assert.Equal([task, project], shell.FindAll("#create-menu-content .btn").Select(item => item.TextContent.Trim()));
        AssertFitsAPhone(shell);
        shell.Find("#create-CreateTask").Click();
        Assert.Empty(shell.FindAll("#create-menu-content"));
        Assert.EndsWith(MyTasksPage.ROUTE, Services.GetRequiredService<BunitNavigationManager>().Uri, StringComparison.Ordinal);
        Assert.True(Services.GetRequiredService<IPageInView>().TakeBegunTask());
    }

    [Fact]
    public void Create_says_so_when_there_is_nothing_the_person_may_create()
    {
        AnswerRights(default);
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        shell.Find("#create-menu").Click();

        Assert.StartsWith("You can create tasks and projects once", shell.Find("#create-none").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Create_says_that_reading_failed_and_reads_again_when_opened_again()
    {
        Server.Refuse<ITeamService, TeamList>(service => service.GetTeamsAsync(default), Refusal.UnknownTeam);
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        shell.Find("#create-menu").Click();
        Assert.StartsWith("What you can create could not be read", shell.Find("#create-none").TextContent, StringComparison.Ordinal);

        AnswerRights(TeamRight.WorkOnProjects);
        shell.Find("#create-menu").Click();
        shell.Find("#create-menu").Click();

        Assert.NotEmpty(shell.FindAll("#create-CreateTask"));
    }

    [Fact]
    public void Create_offers_on_a_phone_what_the_page_creates_and_presses_its_button()
    {
        AnswerRights(TeamRight.WorkOnProjects);
        IRenderedComponent<PageCreateOffer> offer = Render<PageCreateOffer>(parameters => parameters.Add(made => made.Create, new PageCreate("add-my-task", "New task") { SameAs = PaletteEntry.CREATE_TASK_KEY }));
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        shell.Find("#create-menu").Click();
        Assert.Contains("sm:hidden", shell.Find("#create-here-add-my-task").ClassList);
        Assert.Contains("max-sm:hidden", shell.Find("#create-CreateTask").ClassList);
        Assert.DoesNotContain("max-sm:hidden", shell.Find("#create-CreateProject").ClassList);

        shell.Find("#create-here-add-my-task").Click();

        Assert.Equal(["add-my-task"], _elements.Pressed);
        Assert.Empty(shell.FindAll("#create-menu-content"));
        offer.Instance.Dispose();
        shell.Find("#create-menu").Click();
        Assert.Empty(shell.FindAll("#create-here-add-my-task"));
        Assert.DoesNotContain("max-sm:hidden", shell.Find("#create-CreateTask").ClassList);
    }

    [Theory]
    [InlineData("en", "in ")]
    [InlineData("ar", "في ")]
    public void Create_names_the_open_project_to_whoever_may_change_it(string code, string into)
    {
        UseLanguage(code);
        AnswerRights(default);
        Services.GetRequiredService<IPageInView>().Follow(new StubOpenProject(DefaultServerAnswers.LAUNCH_DETAIL));
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        shell.Find("#create-menu").Click();

        Assert.Equal(into + DefaultServerAnswers.LAUNCH_DETAIL.Name, shell.Find("#create-CreateTask .create-in-project").TextContent);
        AssertFitsAPhone(shell);
    }

    [Fact]
    public void Create_offers_no_task_in_an_open_project_its_reader_may_not_change()
    {
        AnswerRights(default);
        Services.GetRequiredService<IPageInView>().Follow(new StubOpenProject(DefaultServerAnswers.LAUNCH_DETAIL with { CanEdit = false }));
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        shell.Find("#create-menu").Click();

        Assert.Empty(shell.FindAll("#create-CreateTask"));
        Assert.NotEmpty(shell.FindAll("#create-none"));
    }

    [Theory]
    [InlineData("en", "Device", "Light", "Dark")]
    [InlineData("ar", "الجهاز", "فاتح", "داكن")]
    public void The_account_menu_picks_the_appearance(string code, string device, string light, string dark)
    {
        UseLanguage(code);
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        shell.Find("#account-menu").Click();
        Assert.Equal([device, light, dark], shell.FindAll("#appearance button").Select(button => button.TextContent));
        Assert.Equal("appearance-device", Assert.Single(shell.FindAll("#appearance [aria-pressed=true]")).Id);

        shell.Find("#appearance-dark").Click();

        Assert.Equal(Appearance.Dark, _appearance.Chosen);
        Assert.Equal("appearance-dark", Assert.Single(shell.FindAll("#appearance [aria-pressed=true]")).Id);
        AssertFitsAPhone(shell);
    }

    [Theory]
    [InlineData("en", "Hide the side menu", "Show the side menu")]
    [InlineData("ar", "إخفاء القائمة الجانبية", "إظهار القائمة الجانبية")]
    public void The_side_navigation_folds_away_and_stays_so_in_this_browser(string code, string hide, string show)
    {
        UseLanguage(code);
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        Assert.Equal(hide, shell.Find("#toggle-side-nav").GetAttribute("aria-label"));

        shell.Find("#toggle-side-nav").Click();

        Assert.Empty(shell.FindAll(".lg\\:drawer-open"));
        IRenderedComponent<MainLayout> later = Render<MainLayout>();
        Assert.Empty(later.FindAll(".lg\\:drawer-open"));
        Assert.Equal((show, "false"), (later.Find("#toggle-side-nav").GetAttribute("aria-label"), later.Find("#toggle-side-nav").GetAttribute("aria-expanded")));

        later.Find("#toggle-side-nav").Click();
        Assert.NotEmpty(later.FindAll(".lg\\:drawer-open"));
        Assert.Empty(_storage.Values);
    }

    [Theory]
    [InlineData("en", "Home", "My tasks", "Inbox", "Projects", "Menu")]
    [InlineData("ar", "الرئيسية", "مهامي", "الوارد", "المشاريع", "القائمة")]
    public void The_bar_of_a_phone_leads_to_the_main_places_and_opens_the_menu(string code, params string[] names)
    {
        UseLanguage(code);
        Server.Answer<IInboxService, IReadOnlyList<InboxQueueSummary>>(service => service.GetQueuesAsync(default), [new InboxQueueSummary(default, 120)]);

        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        Assert.Equal(names, shell.FindAll(".phone-place > .truncate").Select(name => name.TextContent));
        Assert.Equal(["/", "/my-tasks", "/inbox", "/projects"], shell.FindAll("a.phone-place").Select(link => link.GetAttribute("href")));
        Assert.Equal("99+", shell.Find(".phone-place .nav-count").TextContent);
        Assert.Equal(MainLayout.DRAWER_ID, shell.Find("label.phone-place").GetAttribute("for"));
        AssertFitsAPhone(shell);
    }

    private void AnswerRights(TeamRight right) =>
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), DefaultServerAnswers.TeamListWithRights(_ => new TeamRights(null, right)));

    /// <summary>A project whose page is open.</summary>
    private sealed record StubOpenProject(ProjectDetail? Detail) : IOpenProject
    {
        public IReadOnlyList<ProjectTab> Tabs => [];

        public Task PinAsync(bool isPinned) => Task.CompletedTask;
    }
}
