using Bunit;
using Hasana.Application.LiveUpdates;
using Hasana.Application.TaskCalendars;
using Hasana.Application.Teams;
using Hasana.Application.Views;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Domain.Views;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Tests.Extensions;

namespace Hasana.Server.Client.Tests;

public sealed class TeamCalendarScreenTests : TaskCalendarContextBase
{
    private const long ART = DefaultServerAnswers.ART;

    public TeamCalendarScreenTests()
    {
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
    [InlineData(TeamRole.Guest, TeamRight.None, false)]
    [InlineData(TeamRole.Member, TeamRight.WorkOnProjects, true)]
    [InlineData(null, TeamRight.Lead | TeamRight.WorkOnProjects, true)]
    [InlineData(null, TeamRight.Dispatch | TeamRight.WorkOnProjects, true)]
    public void Only_someone_who_works_on_the_teams_projects_is_offered_to_add_a_task(TeamRole? role, TeamRight rights, bool isOffered)
    {
        UseLanguage("en");
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), DefaultServerAnswers.TeamListWithRights(_ => new TeamRights(role, rights)));

        Assert.Equal(isOffered, Show().FindAll(".calendar-add").Count > 0);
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
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), DefaultServerAnswers.TeamListWithRights(_ => new TeamRights(null, TeamRight.None)));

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

    private IRenderedComponent<TeamCalendarPage> Show(string query = "")
    {
        Navigation.NavigateTo(TeamCalendarPage.PathOf(ART) + query);
        return ShowPage<TeamCalendarPage>(parameters => parameters.Add(page => page.TeamId, ART));
    }
}
