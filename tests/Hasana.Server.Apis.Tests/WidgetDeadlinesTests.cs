using Hasana.Application.Goals;
using Hasana.Application.HomePages;
using Hasana.Application.Projects;
using Hasana.Application.Tasks;
using Hasana.Domain.Goals;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;

namespace Hasana.Server.Apis.Tests;

/// <summary>What the Upcoming deadlines Widget lists on Monday 14 December, in a week from Sunday to Thursday. Mona works in Art, whose Spring release is hers.</summary>
public sealed class WidgetDeadlinesTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateOnly MONDAY = new(2026, 12, 14);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtTeamCast _cast = null!;

    public async ValueTask InitializeAsync()
    {
        _cast = await ArtTeamCast.StartAsync(postgres);
        await SetCadenceAsync(_cast.ProjectId, StatusCadence.Off);
    }

    public ValueTask DisposeAsync() => _cast.DisposeAsync();

    [Fact]
    public async Task The_next_14_days_come_soonest_first_with_whose_each_is()
    {
        await DueAsync(await _cast.Mona.QuickAddOwnAsync(_cast.ProjectId, "Sketch the hero"), MONDAY);
        await DueAsync(await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Nobody's"), MONDAY.AddDays(14));
        await DueAsync(await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Too far"), MONDAY.AddDays(15));
        long milestone = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Launch");
        await _cast.Mona.Tasks.SetMilestoneAsync(new MilestoneForm { TaskId = milestone, IsMilestone = true }, Ct);
        await DueAsync(milestone, MONDAY.AddDays(2));
        long paused = await _cast.Mona.QuickAddOwnAsync(_cast.ProjectId, "Paused");
        await DueAsync(paused, MONDAY.AddDays(1));
        await _cast.Workspace.PauseAsync(paused);
        await SetCadenceAsync(_cast.ProjectId, StatusCadence.Weekly);
        await FinishOnAsync(_cast.ProjectId, MONDAY.AddDays(6));
        await GoalAsync(("Grow signups", MONDAY.AddDays(10)), _cast.ArtId);
        await GoalAsync(("Enter Egypt", MONDAY.AddDays(10)));
        _cast.MoveTo(MONDAY);

        WidgetDeadlines shown = await ReadAsync(_cast.Mona);

        Assert.Equal(
        [
            (DeadlineKind.Task, "Sketch the hero", MONDAY, "Mona Al-Saud"),
            (DeadlineKind.Milestone, "Launch", MONDAY.AddDays(2), null),
            (DeadlineKind.ProjectStatusUpdate, "Spring release", MONDAY.AddDays(3), "Mona Al-Saud"),
            (DeadlineKind.GoalStatusUpdate, "Grow signups", MONDAY.AddDays(3), "Sami Nasser"),
            (DeadlineKind.TargetFinish, "Spring release", MONDAY.AddDays(6), "Mona Al-Saud"),
            (DeadlineKind.GoalPeriodEnd, "Grow signups", MONDAY.AddDays(10), "Sami Nasser"),
            (DeadlineKind.Task, "Nobody's", MONDAY.AddDays(14), null),
        ], shown.Items.Select(item => (item.Kind, item.Name, item.Day, item.Person?.Name)));
        Assert.Equal((true, 7, 0, 0), (shown.HasTeams, shown.TotalCount, shown.PrivateCount, shown.LateCount));
        WidgetDeadline task = shown.Items[0];
        Assert.Equal(("Art", "Spring release", true, WorkStatus.ToDo), (task.TeamName, task.ProjectName, task.CanChange, task.Task!.Status));
        Assert.Equal(_cast.ProjectId, task.ProjectId);
    }

    [Fact]
    public async Task What_is_past_is_a_count_that_lists_the_missed_ones_when_asked()
    {
        await DueAsync(await _cast.Mona.QuickAddOwnAsync(_cast.ProjectId, "Sketch the hero"), MONDAY.AddDays(-4));
        await FinishOnAsync(_cast.ProjectId, MONDAY.AddDays(-2));
        long secret = await _cast.Mona.CreateProjectAsync("Secret deal", (_cast.ArtId, ItemVisibility.Private));
        await SetCadenceAsync(secret, StatusCadence.Weekly);
        _cast.MoveTo(MONDAY.AddDays(7));

        WidgetDeadlines upcoming = await ReadAsync(_cast.Omar, _cast.ArtId);
        WidgetDeadlines past = await ReadPastAsync(_cast.Omar);

        Assert.Equal((0, 0, 3), (upcoming.TotalCount, upcoming.PrivateCount, upcoming.LateCount));
        Assert.Equal([(DeadlineKind.Task, MONDAY.AddDays(-4)), (DeadlineKind.TargetFinish, MONDAY.AddDays(-2))], past.Items.Select(item => (item.Kind, item.Day)));
        Assert.Equal((2, 1, 3), (past.TotalCount, past.PrivateCount, past.LateCount));
        Assert.Equal((DeadlineKind.ProjectStatusUpdate, "Secret deal", MONDAY.AddDays(3)), (await ReadPastAsync(_cast.Mona)).Items.Select(item => (item.Kind, item.Name, item.Day)).Last());
    }

    [Fact]
    public async Task What_the_reader_may_not_read_is_a_bare_number_and_the_work_of_a_team_is_what_is_assigned_through_it()
    {
        long secret = await _cast.Mona.CreateProjectAsync("Secret deal", (_cast.ArtId, ItemVisibility.Private));
        await SetCadenceAsync(secret, StatusCadence.Off);
        await _cast.Mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(await _cast.Mona.QuickAddOwnAsync(secret, "Close the deal"), MONDAY), Ct);
        await FinishOnAsync(secret, MONDAY.AddDays(1));
        long sent = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Sent to Studio");
        await DueAsync(sent, MONDAY);
        await _cast.Mona.AssignTeamAsync(sent, _cast.StudioId);
        _cast.MoveTo(MONDAY);

        WidgetDeadlines ofArt = await ReadAsync(_cast.Omar, _cast.ArtId);
        WidgetDeadlines ofStudio = await ReadAsync(_cast.Omar, _cast.StudioId);

        Assert.Empty(ofArt.Items);
        Assert.Equal((0, 2), (ofArt.TotalCount, ofArt.PrivateCount));
        Assert.Equal(("Sent to Studio", "Studio"), (Assert.Single(ofStudio.Items).Name, ofStudio.Items[0].TeamName));
        Assert.False((await ReadAsync(_cast.Omar)).HasTeams);
    }

    [Fact]
    public async Task A_subtask_of_its_own_date_comes_only_when_someone_other_than_its_parents_assignee_has_it_or_it_is_a_Milestone()
    {
        long hero = await _cast.Mona.QuickAddOwnAsync(_cast.ProjectId, "Hero");
        await SubtaskAsync(("Nobody's", hero));
        await SubtaskAsync(("Mona's", hero), _cast.Mona);
        await SubtaskAsync(("Dina's", hero), _cast.Dina);
        long milestone = await SubtaskAsync(("Launch", hero), _cast.Mona);
        await _cast.Mona.Tasks.SetMilestoneAsync(new MilestoneForm { TaskId = milestone, IsMilestone = true }, Ct);
        long unassigned = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Unassigned hero");
        await SubtaskAsync(("Mona's alone", unassigned), _cast.Mona);
        _cast.MoveTo(MONDAY);

        WidgetDeadlines shown = await ReadAsync(_cast.Mona);

        Assert.Equal([(DeadlineKind.Task, "Dina's"), (DeadlineKind.Task, "Mona's alone"), (DeadlineKind.Milestone, "Launch")], shown.Items.Select(item => (item.Kind, item.Name)));
        Assert.Equal((3, 0), (shown.TotalCount, shown.PrivateCount));
    }

    [Fact]
    public async Task A_guest_sees_what_they_were_let_into_and_the_rest_as_a_bare_number_and_a_lead_above_sees_it_all()
    {
        TestWorkspace.Member guest = await _cast.Workspace.AddPersonToAsync("Guest Gamal", (_cast.ArtId, TeamRole.Guest));
        long secret = await _cast.Mona.CreateProjectAsync("Secret deal", (_cast.ArtId, ItemVisibility.Private));
        await SetCadenceAsync(secret, StatusCadence.Off);
        long shared = await _cast.Mona.QuickAddOwnAsync(secret, "Close the deal");
        await DueAsync(shared, MONDAY);
        await SubtaskAsync(("Sign it", shared), _cast.Dina);
        await DueAsync(await _cast.Mona.QuickAddOwnAsync(secret, "Find the next one"), MONDAY);
        await DueAsync(await _cast.Mona.QuickAddOwnAsync(_cast.ProjectId, "Sketch the hero"), MONDAY);
        await using (HasanaDbContext db = _cast.Workspace.OpenDatabase())
        {
            db.TaskFollowers.Add(new TaskFollower { TaskId = shared, PersonId = guest.Id });
            await db.SaveChangesAsync(Ct);
        }

        _cast.MoveTo(MONDAY);

        WidgetDeadlines ofGuest = await ReadAsync(guest, _cast.ArtId);
        WidgetDeadlines ofLina = await ReadAsync(_cast.Lina, _cast.ArtId, _cast.StudioId);

        Assert.Equal(["Close the deal", "Sign it", "Sketch the hero"], ofGuest.Items.Select(item => item.Name));
        Assert.Equal((3, 1), (ofGuest.TotalCount, ofGuest.PrivateCount));
        Assert.Equal((4, 0), (ofLina.TotalCount, ofLina.PrivateCount));
    }

    [Fact]
    public async Task The_first_ten_are_listed_and_all_of_them_when_asked()
    {
        for (int number = 1; number <= 11; number++)
            await DueAsync(await _cast.Mona.QuickAddAsync(_cast.ProjectId, $"Task {number}"), MONDAY);
        _cast.MoveTo(MONDAY);

        WidgetDeadlines first = await ReadAsync(_cast.Mona);
        WidgetDeadlines all = await Service(_cast.Mona).GetAsync(new WidgetDeadlinesQuery { IsWhole = true }, Ct);

        Assert.Equal((10, 11, 11), (first.Items.Count, first.TotalCount, all.Items.Count));
    }

    private Task<WidgetDeadlines> ReadAsync(TestWorkspace.Member reader, params long[] teamIds) =>
        Service(reader).GetAsync(new WidgetDeadlinesQuery { TeamIds = teamIds.Length == 0 ? null : [.. teamIds] }, Ct);

    private Task<WidgetDeadlines> ReadPastAsync(TestWorkspace.Member reader) => Service(reader).GetAsync(new WidgetDeadlinesQuery { TeamIds = [_cast.ArtId], IsPast = true }, Ct);

    private IWidgetDeadlinesService Service(TestWorkspace.Member reader) => _cast.Workspace.Server.Api<IWidgetDeadlinesService>(_cast.Workspace.Server.CreateSessionBrowser(reader.Id));

    /// <summary>Adds a subtask due on Monday, assigned to <paramref name="assignee" /> when there is one; answers its id.</summary>
    private async Task<long> SubtaskAsync((string Name, long ParentId) subtaskToAdd, TestWorkspace.Member? assignee = null)
    {
        long subtask = await _cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = subtaskToAdd.ParentId, Name = subtaskToAdd.Name }, Ct);
        if (assignee is not null)
            await _cast.Sami.AssignAsync(subtask, assignee.Id);

        await DueAsync(subtask, MONDAY);
        return subtask;
    }

    private Task DueAsync(long taskId, DateOnly date) => _cast.Sami.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(taskId, date), Ct);

    private Task FinishOnAsync(long projectId, DateOnly date) => _cast.Mona.Projects.SetDatesAsync(new ProjectDatesForm { ProjectId = projectId, TargetFinish = new DateUpdate(date) }, Ct);

    private Task SetCadenceAsync(long projectId, StatusCadence cadence) =>
        _cast.Workspace.Server.Api<IStatusUpdateService>(_cast.Mona.Browser).SetCadenceAsync(new StatusCadenceForm { ProjectId = projectId, Cadence = cadence }, Ct);

    /// <summary>Makes a goal with a weekly Status cadence, of the team with <paramref name="teamId" /> by its lead, or the Organisation's by the admin.</summary>
    private async Task GoalAsync((string Name, DateOnly EndsOn) goalToMake, long? teamId = null)
    {
        IGoalService goals = _cast.Workspace.Server.Api<IGoalService>((teamId is null ? _cast.Workspace.Admin : _cast.Sami).Browser);
        long goal = await goals.CreateGoalAsync(new NewGoalForm { Name = goalToMake.Name, TeamId = teamId, Period = new GoalPeriod(GoalPeriodKind.Custom, 0, new DateOnly(2026, 12, 1), goalToMake.EndsOn) }, Ct);
        await goals.SetCadenceAsync(new GoalCadenceForm { GoalId = goal, Cadence = StatusCadence.Weekly }, Ct);
    }
}
