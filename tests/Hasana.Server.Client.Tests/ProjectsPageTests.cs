using Hasana.Application.Pins;
using Hasana.Domain.Pins;
using Bunit;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Hasana.Domain.Visibility;
using Hasana.Server.Client.Tests.Extensions;

namespace Hasana.Server.Client.Tests;

public sealed class ProjectsPageTests : LocalisedContextBase
{
    private static readonly DateTimeOffset NOW = new(2026, 12, 9, 9, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan A_FEW_SECONDS = TimeSpan.FromSeconds(6);

    private readonly StubChangeFeed _feed = new();

    public ProjectsPageTests()
    {
        Services.AddSingleton<IChangeFeed>(_feed);
        TemplateAnswers.LetWorkOnProjects(Server);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Someone_who_works_on_no_teams_projects_is_not_offered_to_create_one(string code)
    {
        UseLanguage(code);
        AnswerProjects([]);
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), DefaultServerAnswers.TeamListWithRights(_ => new TeamRights(TeamRole.Guest, TeamRight.None)));

        IRenderedComponent<ProjectsPage> page = Render<ProjectsPage>();

        Assert.NotEmpty(page.FindAll("p.text-muted"));
        Assert.Empty(page.FindAll("#create-project-open, #create-project, [commandfor=create-project]"));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void An_empty_project_is_offered_only_the_teams_whose_projects_the_person_works_on()
    {
        UseLanguage("en");
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default),
            DefaultServerAnswers.TeamListWithRights(team => team.Id == DefaultServerAnswers.ENGINEERING ? TemplateAnswers.WORKS_ON_PROJECTS : TeamRights.NONE));

        Assert.Equal(["Engineering"], Render<ProjectsPage>().OptionsOf("project-team"));
    }

    [Fact]
    public async Task A_project_created_by_someone_else_appears_in_the_list_without_reloading()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectsPage> page = Render<ProjectsPage>();
        Server.Answer<IProjectService, IReadOnlyList<ProjectSummary>>(service => service.GetProjectsAsync(default),
            [.. DefaultServerAnswers.PROJECTS, new ProjectSummary(3, "Summer", ProjectKind.Delivery, ItemVisibility.Public, DefaultServerAnswers.ART, "Art")]);

        await page.InvokeAsync(() => _feed.RaiseAsync(LiveItem.ProjectList));

        Assert.Equal(3, page.FindAll("#projects li").Count);
    }

    [Fact]
    public void Task_changes_in_the_listed_projects_are_gathered_into_one_read()
    {
        UseLanguage("en");
        FakeTimeProvider clock = new(NOW);
        Services.AddSingleton<TimeProvider>(clock);
        IRenderedComponent<ProjectsPage> page = Render<ProjectsPage>();
        LiveItem[] listed = DefaultServerAnswers.PROJECTS.Select(project => new LiveItem(LiveItemKind.Project, project.Id)).OrderBy(item => item.Id).ToArray();
        Assert.Equal([LiveItem.ProjectList, .. listed], _feed.Watching.OrderBy(item => item.Kind).ThenBy(item => item.Id));
        Server.ClearCalls();

        foreach (LiveItem project in listed.Concat(listed))
            _ = page.InvokeAsync(() => _feed.RaiseAsync(project));

        Assert.Equal(0, Reads());
        AnswerProjects([DefaultServerAnswers.PROJECTS[0] with { Name = "Counted anew" }]);
        clock.Advance(A_FEW_SECONDS);
        page.WaitForAssertion(() => Assert.Contains("Counted anew", page.Find("#projects").TextContent));
        Assert.Equal(1, Reads());

        clock.Advance(A_FEW_SECONDS);
        Assert.Equal(1, Reads());
    }

    [Fact]
    public void Task_changes_are_gathered_for_a_time_of_its_own_each_time()
    {
        const int rounds = 8;
        UseLanguage("en");
        WaitsClock clock = new(NOW);
        Services.AddSingleton<TimeProvider>(clock);
        IRenderedComponent<ProjectsPage> page = Render<ProjectsPage>();
        LiveItem listed = new(LiveItemKind.Project, DefaultServerAnswers.PROJECTS[0].Id);
        Server.ClearCalls();
        int before = Waits().Count;

        for (int round = 1; round <= rounds; round++)
        {
            _ = page.InvokeAsync(() => _feed.RaiseAsync(listed));
            page.WaitForAssertion(() => Assert.Equal(before + round, Waits().Count));
            clock.Advance(A_FEW_SECONDS);
            page.WaitForAssertion(() => Assert.Equal(round, Reads()));
        }

        Assert.True(Waits().Skip(before).Distinct().Count() > 1);
        return;

        IReadOnlyList<TimeSpan> Waits() => clock.WaitsWithin(TimeSpan.FromSeconds(3), A_FEW_SECONDS);
    }

    [Fact]
    public async Task A_gathered_change_that_another_read_showed_already_is_not_read_again()
    {
        UseLanguage("en");
        FakeTimeProvider clock = new(NOW);
        Services.AddSingleton<TimeProvider>(clock);
        IRenderedComponent<ProjectsPage> page = Render<ProjectsPage>();
        Server.ClearCalls();

        _ = page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Project, DefaultServerAnswers.PROJECTS[0].Id)));
        await page.InvokeAsync(() => _feed.RaiseAsync(LiveItem.ProjectList));
        clock.Advance(A_FEW_SECONDS);

        Assert.Equal(1, Reads());
    }

    [Fact]
    public async Task A_project_the_person_loses_sight_of_leaves_the_list()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectsPage> page = Render<ProjectsPage>();
        Server.Answer<IProjectService, IReadOnlyList<ProjectSummary>>(service => service.GetProjectsAsync(default),
            [DefaultServerAnswers.PROJECTS[0]]);

        await page.InvokeAsync(() => _feed.RaiseAsync(LiveItem.ProjectList));

        Assert.Single(page.FindAll("#projects li"));
    }

    [Theory]
    [InlineData("en", "Projects", "Project name", "Create project")]
    [InlineData("ar", "المشاريع", "اسم المشروع", "إنشاء مشروع")]
    public void Projects_speaks_its_language(string code, string title, string projectName, string create)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectsPage> page = Render<ProjectsPage>();

        Assert.Equal(title, page.Find("h1").TextContent.Trim());
        Assert.Equal(projectName, page.Find("label[for=project-name]").TextContent);
        Assert.Equal(create, page.Find("button[type=submit]").TextContent);
    }

    [Fact]
    public void Each_project_links_to_its_list_with_its_name_as_typed_its_kind_and_its_team()
    {
        UseLanguage("en");

        IRenderedComponent<ProjectsPage> page = Render<ProjectsPage>();

        Assert.Equal("أفكار", page.Find("#projects li:nth-child(1) a bdi[dir=auto]").TextContent);
        Assert.Equal("/projects/2", page.Find("#projects li:nth-child(1) a").GetAttribute("href"));
        Assert.Equal("Backlog", page.Find("#projects li:nth-child(1) .project-kind").TextContent);
        Assert.Equal("Art", page.Find("#projects li:nth-child(1) .project-owner bdi[dir=auto]").TextContent);
        Assert.Empty(page.FindAll("#projects li:nth-child(2) .project-kind"));
    }

    [Theory]
    [InlineData("en", "Your projects", "Other projects")]
    [InlineData("ar", "مشاريعك", "مشاريع أخرى")]
    public void The_projects_a_person_has_to_do_with_come_first(string code, string yours, string others)
    {
        UseLanguage(code);
        AnswerProjects([DefaultServerAnswers.PROJECTS[0], DefaultServerAnswers.PROJECTS[1] with { IsYours = true }]);

        IRenderedComponent<ProjectsPage> page = Render<ProjectsPage>();

        Assert.Equal([yours, others], page.FindAll("main h2, section h2").Select(heading => heading.TextContent.Trim()));
        Assert.Equal("/projects/1", Assert.Single(page.FindAll("#projects .row-link")).GetAttribute("href"));
        Assert.Equal("/projects/2", Assert.Single(page.FindAll("#projects-other .row-link")).GetAttribute("href"));
    }

    [Fact]
    public void A_project_shows_its_owner_and_how_far_it_is_and_a_Backlog_its_open_tasks()
    {
        UseLanguage("en");
        AnswerProjects(
        [
            DefaultServerAnswers.PROJECTS[0] with { Tally = new ProjectTally(9, 4) },
            DefaultServerAnswers.PROJECTS[1] with { Tally = new ProjectTally(10, 4), Owner = DefaultServerAnswers.OMAR },
        ]);

        IRenderedComponent<ProjectsPage> page = Render<ProjectsPage>();

        Assert.Equal(["5 open", "4/104 of 10 tasks completed"], page.FindAll("#projects .project-progress").Select(cell => string.Concat(cell.TextContent.Split('\n').Select(line => line.Trim()))));
        Assert.Contains("Omar Salem", page.Find("#projects li:nth-child(2) .project-person").TextContent);
    }

    [Fact]
    public void Typing_narrows_a_long_list_to_the_projects_whose_name_team_or_owner_holds_it()
    {
        UseLanguage("en");
        AnswerProjects(
        [
            .. Enumerable.Range(1, 5).Select(id => new ProjectSummary(id, $"Shop {id}", ProjectKind.Delivery, ItemVisibility.Public, DefaultServerAnswers.ART, "Art")),
            new ProjectSummary(6, "Release", ProjectKind.Delivery, ItemVisibility.Public, 3, "Web") { Owner = DefaultServerAnswers.OMAR },
        ]);
        IRenderedComponent<ProjectsPage> page = Render<ProjectsPage>();

        Assert.Equal([5, 1, 1], new[] { "ART", " omar ", "Shop 2" }.Select(FoundFor));
        Assert.Equal(0, FoundFor("nothing"));
        Assert.Contains("No project matches", page.Markup);

        int FoundFor(string typed)
        {
            page.Find("#find-project").Input(typed);
            return page.FindAll("#projects li").Count;
        }
    }

    [Fact]
    public void A_short_list_has_no_search()
    {
        UseLanguage("en");

        Assert.Empty(Render<ProjectsPage>().FindAll("#find-project"));
    }

    [Theory]
    [InlineData("en", "Private")]
    [InlineData("ar", "خاص")]
    public void A_private_project_is_marked_and_a_public_one_is_not(string code, string marker)
    {
        UseLanguage(code);
        Server.Answer<IProjectService, IReadOnlyList<ProjectSummary>>(service => service.GetProjectsAsync(default),
        [
            new ProjectSummary(1, "Reorganisation", ProjectKind.Delivery, ItemVisibility.Private, DefaultServerAnswers.ART, "Art"),
            new ProjectSummary(2, "Launch", ProjectKind.Delivery, ItemVisibility.Public, DefaultServerAnswers.ART, "Art"),
        ]);

        IRenderedComponent<ProjectsPage> page = Render<ProjectsPage>();

        Assert.Equal(marker, page.Find("#projects li:nth-child(1) .badge-ghost").TextContent);
        Assert.Empty(page.FindAll("#projects li:nth-child(2) .badge-ghost"));
    }

    [Theory]
    [InlineData("en", "There are no projects yet.")]
    [InlineData("ar", "لا توجد مشاريع بعد.")]
    public void No_projects_says_so(string code, string message)
    {
        UseLanguage(code);
        Server.Answer<IProjectService, IReadOnlyList<ProjectSummary>>(service => service.GetProjectsAsync(default),
            Array.Empty<ProjectSummary>());

        IRenderedComponent<ProjectsPage> page = Render<ProjectsPage>();

        Assert.StartsWith(message, page.Find("p.text-muted").TextContent, StringComparison.Ordinal);
        Assert.Equal("create-project", page.Find("p.text-muted button").GetAttribute("commandfor"));
    }

    [Fact]
    public void Creating_a_project_sends_its_name_kind_and_team()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectsPage> page = Render<ProjectsPage>();

        page.Find("#project-name").Change("Release 2");
        page.Find("#project-kind").Change("1");
        page.Pick("project-team", 0);
        page.Find("#create-project-form").Submit();

        NewProjectForm sent = Assert.Single(Server.Sent<IProjectService, NewProjectForm>(service => service.CreateProjectAsync(default!, default)));
        Assert.Equal(("Release 2", ProjectKind.Backlog, (long?)DefaultServerAnswers.ART), (sent.Name, sent.Kind, sent.TeamId));
        Assert.Empty(sent.MemberIds);
        Assert.EndsWith("/projects/101", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Theory]
    [InlineData("en", "Shared with")]
    [InlineData("ar", "المشاركة مع")]
    public void A_private_project_is_created_with_the_people_it_is_shared_with_and_a_public_one_says_everyone_reads_it(string code, string label)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectsPage> page = Render<ProjectsPage>();
        Assert.StartsWith(label, page.Find("#project-shared-with-everyone").TextContent);
        Assert.Empty(page.FindAll("#project-members"));

        page.Find("#project-visibility").Change("1");
        Assert.Equal(label, page.LabelOf("project-members"));
        page.Pick("project-members", 0);
        page.Find("#project-members-option-1").Click();
        page.FindAll("#project-members-picked button")[0].Click();
        page.Find("#project-name").Change("Reorganisation");
        page.Pick("project-team", 0);
        page.Find("#create-project-form").Submit();

        Assert.Single(Assert.Single(Server.Sent<IProjectService, NewProjectForm>(service => service.CreateProjectAsync(default!, default))).MemberIds);
    }

    [Theory]
    [InlineData("en", "Pin \u2068أفكار\u2069 to the menu", "Pin to the menu", "Unpin from the menu")]
    [InlineData("ar", "تثبيت \u2068أفكار\u2069 في القائمة", "تثبيت في القائمة", "إلغاء التثبيت")]
    public void A_project_is_pinned_and_unpinned_from_its_row(string code, string name, string pin, string unpin)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectsPage> page = Render<ProjectsPage>();
        Assert.Equal((name, pin, "false"), (page.Find("#pin-project-2").GetAttribute("aria-label"), page.Find("#pin-project-2").GetAttribute("title"), page.Find("#pin-project-2").GetAttribute("aria-pressed")));

        PinSubject ideas = new(PinKind.Project, DefaultServerAnswers.IDEAS);
        Server.Answer<IPinService, IReadOnlyList<PinListing>>(service => service.GetPinsAsync(default), [PinListing.BeingPinned(ideas, "Ideas")]);
        page.Find("#pin-project-2").Click();

        Assert.Equal((unpin, "true"), (page.Find("#pin-project-2").GetAttribute("title"), page.Find("#pin-project-2").GetAttribute("aria-pressed")));
        Assert.Equal(ideas, Assert.Single(Server.Sent<IPinService, NewPinForm>(service => service.PinAsync(default!, default))).Subject);
        page.Find("#pin-project-2").Click();
        Assert.Equal([ideas], Server.Sent<IPinService, PinSubject>(service => service.UnpinAsync(default, default)));
    }

    [Theory]
    [InlineData("en", "Enter the project's name.")]
    [InlineData("ar", "أدخل اسم المشروع.")]
    public void A_blank_name_is_refused_before_anything_is_sent(string code, string refusal)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectsPage> page = Render<ProjectsPage>();

        page.Find("#create-project-form").Submit();

        Assert.Empty(Server.CallsTo<IProjectService>(service => service.CreateProjectAsync(default!, default)));
        Assert.Equal(refusal, page.Find("#project-name-refusal").TextContent);
    }

    [Fact]
    public void A_refusal_from_the_server_shows_on_the_form()
    {
        UseLanguage("en");
        Server.Refuse<IProjectService>(service => service.CreateProjectAsync(default!, default), Refusal.ProjectChangeNotAllowed);
        IRenderedComponent<ProjectsPage> page = Render<ProjectsPage>();

        page.Find("#project-name").Change("Release 2");
        page.Pick("project-team", 0);
        page.Find("#create-project-form").Submit();

        Assert.Contains("Only the lead", page.Find("form [role=alert]").TextContent);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Projects_fits_a_phone(string code)
    {
        UseLanguage(code);

        AssertFitsAPhone(Render<ProjectsPage>());
    }

    private int Reads() => Server.CallsTo<IProjectService>(service => service.GetProjectsAsync(default)).Count;

    private void AnswerProjects(IReadOnlyList<ProjectSummary> projects) => Server.Answer<IProjectService, IReadOnlyList<ProjectSummary>>(service => service.GetProjectsAsync(default), projects);
}
