using Bunit;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.TaskCalendars;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Application.Views;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Domain.Views;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class TeamCalendarScreenTests : TaskCalendarContextBase
{
    private const long ART = DefaultServerAnswers.ART;
    private const long CREATED = 50;
    private const string ADD_TENTH = "#calendar-add-2026-12-10";

    public TeamCalendarScreenTests()
    {
        Services.AddSingleton<IBrowserStorage>(new StubBrowserStorage());
        Server.Answer<ITaskCalendarService, IReadOnlyList<CalendarTaskView>>(service => service.GetOfTeamAsync(default, default!, default), TASKS);
    }

    [Theory]
    [InlineData("en", "Calendar", "All tasks")]
    [InlineData("ar", "تقويم", "كل المهام")]
    public void A_teams_Calendar_shows_its_tasks_with_their_projects(string code, string tab, string all)
    {
        UseLanguage(code);

        IRenderedComponent<TeamCalendarPage> page = Show();

        Assert.Equal(tab, page.Find("#team-calendar[aria-selected=true]").TextContent.Trim());
        Assert.Equal(["Sketch the hero", "Cape", "Light the set"], Names(page, "#calendar"));
        Assert.Equal(["Spring release", "الحملة", "Spring release"], ProjectMarks(page));
        Assert.Contains(all, page.Find("#show-tasks-button").TextContent);
        Assert.Empty(page.FindAll(".calendar-add"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Completed tasks shown because of the filter")]
    [InlineData("ar", "تظهر المهام المكتملة بسبب عامل التصفية")]
    public async Task A_filter_by_a_completed_status_says_so_and_keeps_Incomplete(string code, string shown)
    {
        UseLanguage(code);
        IRenderedComponent<TeamCalendarPage> page = Show($"?show=Incomplete&filter={FILTER_DONE}");

        await AssertCompletedAskedAsync(page, shown);
        Assert.True(Asked()[^1].IsOpenOnly);
    }

    [Fact]
    public async Task A_member_adds_a_task_of_their_own_on_the_day_they_press()
    {
        UseLanguage("en");
        DefaultServerAnswers.AnswerRights(Server, _ => new TeamRights(TeamRole.Member, TeamRight.WorkOnProjects));
        AnswerTakingOwn(DefaultServerAnswers.IDEAS);
        Server.Answer<ITaskService, long>(service => service.QuickAddAsync(default!, default), CREATED);
        IRenderedComponent<TeamCalendarPage> page = Show();

        await page.Find(ADD_TENTH).ClickAsync();
        await page.Find("#calendar-own-name").ChangeAsync("Ink the hero");
        await page.Find("#calendar-own-form").SubmitAsync();

        QuickAddForm sent = Assert.Single(Server.Sent<ITaskService, QuickAddForm>(service => service.QuickAddAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.IDEAS, TENTH), (sent.ProjectId, sent.OwnDueDate));
    }

    [Theory]
    [InlineData("en", TeamRight.Lead, "Due date")]
    [InlineData("ar", TeamRight.None, "تاريخ الاستحقاق")]
    public async Task A_lead_or_Dispatcher_of_a_team_above_creates_a_task_due_on_the_day_they_press(string code, TeamRight more, string dueDate)
    {
        UseLanguage(code);
        DefaultServerAnswers.AnswerRights(Server, _ => new TeamRights(null, TeamRight.Dispatch | TeamRight.WorkOnProjects | more));
        Server.Answer<ITaskService, long>(service => service.CreateTaskAsync(default!, default), CREATED);
        IRenderedComponent<TeamCalendarPage> page = Show();

        await page.Find(ADD_TENTH).ClickAsync();
        Assert.Empty(page.FindAll("#calendar-own-form"));
        Assert.Contains(dueDate, page.WaitForElement("#new-task-pane").TextContent, StringComparison.Ordinal);
        Assert.Equal(["Launch", "أفكار"], await ProjectsOfferedAsync(page));
        page.Pick("new-task-project", 0);
        Assert.NotEmpty(page.Find("#new-task-team .property-value").TextContent);
        await page.Find("#new-task-name").ChangeAsync("Ink the hero");
        await page.Find("#new-task-form").SubmitAsync();

        NewTaskForm sent = Assert.Single(Server.Sent<ITaskService, NewTaskForm>(service => service.CreateTaskAsync(default!, default)));
        Assert.Equal(("Ink the hero", TENTH, false, true), (sent.Name, sent.DueDate, sent.IsOwnWhereAllowed, sent.IsForTeam));
        AssertFitsAPhone(page);
    }

    [Fact]
    public async Task Closing_the_pane_of_a_task_begun_on_a_day_returns_to_its_button()
    {
        UseLanguage("en");
        DefaultServerAnswers.AnswerRights(Server, _ => new TeamRights(null, TeamRight.Dispatch | TeamRight.WorkOnProjects));
        IRenderedComponent<TeamCalendarPage> page = Show();

        await page.Find(ADD_TENTH).ClickAsync();
        await page.WaitForElement("#close-new-task").ClickAsync();

        Assert.Empty(page.FindAll("#new-task-pane"));
        Assert.Equal(ADD_TENTH[1..], Elements.Focused[^1]);
    }

    [Fact]
    public async Task On_a_team_with_no_projects_of_its_own_only_those_of_teams_below_it_are_offered()
    {
        UseLanguage("en");
        DefaultServerAnswers.AnswerRights(Server, team => team.Id == DefaultServerAnswers.ENGINEERING ? TeamRights.NONE : new TeamRights(null, TeamRight.Dispatch | TeamRight.WorkOnProjects));
        IRenderedComponent<TeamCalendarPage> page = ShowPage<TeamCalendarPage>(parameters => parameters.Add(shown => shown.TeamId, DefaultServerAnswers.CHARACTERS));

        await page.Find(".calendar-add").ClickAsync();

        page.WaitForAssertion(() => Assert.Contains("Launch", page.Find("#new-task-project").TextContent, StringComparison.Ordinal));
        Assert.Empty(ShowPage<TeamCalendarPage>(parameters => parameters.Add(shown => shown.TeamId, DefaultServerAnswers.RIGGING)).FindAll(".calendar-add, #calendar-add"));
    }

    [Theory]
    [InlineData(TeamRole.Guest, TeamRight.None, false)]
    [InlineData(null, TeamRight.SeeWorkload, false)]
    [InlineData(TeamRole.Member, TeamRight.WorkOnProjects, false)]
    [InlineData(TeamRole.Lead, TeamRight.Lead | TeamRight.Dispatch | TeamRight.WorkOnProjects, true)]
    public void Nobody_is_offered_to_add_a_task_they_could_not_finish(TeamRole? role, TeamRight rights, bool isRetired)
    {
        UseLanguage("en");
        DefaultServerAnswers.AnswerRights(Server, _ => new TeamRights(role, rights));
        if (isRetired)
            Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), DefaultServerAnswers.Retiring(DefaultServerAnswers.TeamListWithRights(_ => new TeamRights(role, rights)), ART));

        IRenderedComponent<TeamCalendarPage> page = Show();

        Assert.NotEmpty(page.FindAll("#calendar"));
        Assert.Empty(page.FindAll(".calendar-add, #calendar-add, #calendar-phone-add"));
    }

    [Fact]
    public async Task On_a_phone_what_picks_the_tasks_leaves_the_line_of_the_tabs_for_that_of_the_common_filters()
    {
        UseLanguage("en");
        IRenderedComponent<TeamCalendarPage> page = Show();
        Assert.Single(page.FindAll(".view-bar #show-tasks-button"));

        await page.InvokeAsync(() => Document.ResizeAsync(true));

        Assert.Single(page.FindAll(".filter-bar + .view-tools #show-tasks-button"));
        Assert.Empty(page.FindAll(".view-bar :is(#show-tasks-button, #filter-button)"));
        Assert.Single(page.FindAll(".view-bar #view-menu"));
    }

    [Fact]
    public void Someone_with_no_part_in_the_team_has_its_Calendar_but_not_its_Workload()
    {
        UseLanguage("en");
        DefaultServerAnswers.AnswerRights(Server, _ => new TeamRights(null, TeamRight.None));

        IRenderedComponent<TeamPage> team = ShowPage<TeamPage>(parameters => parameters.Add(page => page.TeamId, ART));

        Assert.Equal("/teams/1/calendar", team.Find("#team-calendar").GetAttribute("href"));
        Assert.Empty(team.FindAll("#team-workload"));
    }

    [Fact]
    public async Task Dates_drag_there_for_whoever_may_change_them_and_out_of_Unscheduled()
    {
        UseLanguage("en");
        IRenderedComponent<TeamCalendarPage> page = Show();
        Assert.Equal(["20", "21"], Draggable(page).Order());

        await DragAsync(page, Drop(SKETCH, TENTH));
        await page.Find("#calendar-unscheduled-toggle").ClickAsync();
        await DragAsync(page, Drop(SOMEDAY, NINTH));

        Assert.Equal([(SKETCH, TENTH), (SOMEDAY, NINTH)], SentDates().Select(form => (form.TaskId, form.Due!.Date!.Value)));
    }

    [Fact]
    public async Task Show_narrows_it_and_a_shared_view_keeps_that_and_the_week()
    {
        UseLanguage("en");
        IRenderedComponent<TeamCalendarPage> page = Show("?span=week");
        await page.Find("#show-tasks-button").ClickAsync();
        await page.Find("#task-filter-Incomplete").ChangeAsync(true);

        OpenViewMenu(page);
        page.EnterName("new-view-name", "Open work");

        Assert.Equal([false, true], Asked().Select(query => query.IsOpenOnly).Distinct());
        NewViewForm form = Assert.Single(Server.Sent<ISavedViewService, NewViewForm>(service => service.CreateViewAsync(default!, default)));
        Assert.Equal((SavedViewPage.TeamCalendar, ART), (form.Target.Page, form.Target.TeamId));
        Assert.Equal((CalendarSpan.Week, TaskFilter.Incomplete), (form.Settings.CalendarSpan, form.Settings.CompletionFilter));
    }

    [Fact]
    public async Task What_a_default_shows_and_what_the_reader_picks_instead_both_survive_a_reload()
    {
        UseLanguage("en");
        Server.Answer<ISavedViewService, PageDefault>(service => service.GetDefaultAsync(default!, default),
            new PageDefault(new SavedViewSummary(5, "Open work", true, new SavedViewSettings { CompletionFilter = TaskFilter.Incomplete }), true));
        Show();
        Assert.Contains("show=Incomplete", Navigation.Uri);
        Assert.Contains("day=2026-12-08", Navigation.Uri);

        IRenderedComponent<TeamCalendarPage> page = await ShowAgainAsync();
        Assert.True(Asked()[^1].IsOpenOnly);

        await page.Find("#show-tasks-button").ClickAsync();
        await page.Find("#task-filter-All").ChangeAsync(true);
        Assert.False(Asked()[^1].IsOpenOnly);

        page = await ShowAgainAsync();
        Assert.False(Asked()[^1].IsOpenOnly);
        Assert.Contains("All tasks", page.Find("#show-tasks-button").TextContent);
    }

    [Fact]
    public async Task Its_own_tab_keeps_what_it_shows()
    {
        UseLanguage("en");
        IRenderedComponent<TeamCalendarPage> page = Show("?span=week");
        await page.Find("#show-tasks-button").ClickAsync();
        await page.Find("#task-filter-Incomplete").ChangeAsync(true);

        Assert.Contains("show=Incomplete", Navigation.Uri);
        Assert.Equal(Navigation.Uri, page.Find("#team-calendar").GetAttribute("href"));
    }

    [Fact]
    public Task An_organisation_calendar_that_cannot_be_read_is_a_failed_load() => AssertFailsWithoutCalendarAsync(() => Show());

    [Fact]
    public async Task It_reads_again_when_a_task_of_the_team_changes()
    {
        UseLanguage("en");
        IRenderedComponent<TeamCalendarPage> page = Show();

        Server.Answer<ITaskCalendarService, IReadOnlyList<CalendarTaskView>>(service => service.GetOfTeamAsync(default, default!, default), [TASKS[1]]);
        await page.InvokeAsync(() => Feed.RaiseAsync(new LiveItem(LiveItemKind.TeamCalendar, ART)));

        page.WaitForAssertion(() => Assert.Equal(["Cape"], Names(page, "#calendar")));
    }

    /// <summary>Renders the page anew at the address it left, as a browser's reload does.</summary>
    private async Task<IRenderedComponent<TeamCalendarPage>> ShowAgainAsync()
    {
        await DisposeComponentsAsync();
        return ShowPage<TeamCalendarPage>(parameters => parameters.Add(page => page.TeamId, ART));
    }

    private IReadOnlyList<CalendarQuery> Asked() => Server.Sent<ITaskCalendarService, CalendarQuery>(service => service.GetOfTeamAsync(default, default!, default), argumentIndex: 1);

    private void AnswerTakingOwn(long projectId) =>
        Server.Answer<ITaskCalendarService, IReadOnlyList<ProjectChoice>>(service => service.GetProjectsTakingOwnAsync(default), [new ProjectChoice(projectId, "Ideas")]);

    /// <summary>The projects the pane of a new task offers, by name.</summary>
    private static async Task<IEnumerable<string>> ProjectsOfferedAsync(IRenderedComponent<TeamCalendarPage> page)
    {
        await page.Find("#new-task-project").ClickAsync();
        List<string> names = page.FindAll("#new-task-project-menu [role=option] bdi").Select(name => name.TextContent).Order(StringComparer.Ordinal).ToList();
        await page.Find("#new-task-project").ClickAsync();
        return names;
    }

    private IRenderedComponent<TeamCalendarPage> Show(string query = "")
    {
        Navigation.NavigateTo(TeamCalendarPage.PathOf(ART) + query);
        return ShowPage<TeamCalendarPage>(parameters => parameters.Add(page => page.TeamId, ART));
    }
}
