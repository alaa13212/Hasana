using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Domain.Views;

namespace Hasana.Server.Apis.Tests;

public sealed class CalendarChangeTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const int RACES = 5;

    private static readonly DateOnly TODAY = new(2026, 12, 14);
    private static readonly DateOnly TUESDAY = new(2026, 12, 15);
    private static readonly DateOnly THURSDAY = new(2026, 12, 17);
    private static readonly DateOnly FRIDAY = new(2026, 12, 18);
    private static readonly DateOnly SATURDAY = new(2026, 12, 19);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtTeamCast _cast = null!;

    public async ValueTask InitializeAsync() => _cast = await ArtTeamCast.StartAsync(postgres, TODAY);

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task A_task_added_on_a_day_is_its_makers_due_then_and_tells_nobody()
    {
        foreach (TestWorkspace.Member maker in new[] { _cast.Mona, _cast.Dina, _cast.Sami })
        {
            Assert.True(await CanAddOwnAsync(maker));

            long id = await AddOwnAsync(maker, SATURDAY);

            TaskDetail task = await maker.Tasks.GetTaskAsync(id, Ct);
            Assert.Equal((maker.Id, _cast.ArtId, SATURDAY, SATURDAY, null, 0), (task.Assignee?.Id, task.AssigneeTeam?.Id, task.DueDate, task.OriginalDueDate, task.StartDate, task.PushCount));
            Assert.Null(task.Requester);
            Assert.Contains(task.Followers, follower => follower.Id == maker.Id);
            Assert.Equal(0, await _cast.Workspace.ToldAsync(maker, NoticeKind.Assigned));
        }

        Assert.Equal(0, await _cast.Workspace.ToldAsync(_cast.Sami, NoticeKind.LandedInIntake));
    }

    [Fact]
    public async Task Whoever_may_not_assign_themselves_in_the_owning_team_has_no_adding_and_is_refused()
    {
        TestWorkspace.Member guest = await _cast.Workspace.AddPersonToAsync("Huda Karim", (_cast.ArtId, TeamRole.Guest));

        await AssertCannotAddAsync(_cast.Lina, Refusal.AssigneeNotInTeam);
        await AssertCannotAddAsync(_cast.Omar, Refusal.ProjectChangeNotAllowed);
        await AssertCannotAddAsync(guest, null);

        await _cast.Sami.Teams.ChangePoliciesAsync(new TeamPoliciesForm { TeamId = _cast.ArtId, IsLeadOnly = true, DispatcherIds = null }, Ct);

        await AssertCannotAddAsync(_cast.Mona, Refusal.AssignmentNotAllowed);
        Assert.True(await CanAddOwnAsync(_cast.Dina));
        Assert.Empty((await CalendarAsync(_cast.Mona)).Sections.SelectMany(section => section.Tasks));
    }

    [Fact]
    public async Task A_task_another_project_owns_is_marked_on_the_calendar_even_for_whoever_may_change_its_dates()
    {
        long own = await AddOwnAsync(_cast.Mona, THURSDAY);
        long engine = await _cast.Mona.QuickAddOwnAsync(await _cast.Mona.CreateProjectAsync("Engine", _cast.ArtId), "Engine upgrade");
        await _cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = engine, ProjectId = _cast.ProjectId }, Ct);

        Dictionary<long, (bool, bool)> rights = (await CalendarAsync(_cast.Mona)).DateRights.ToDictionary(right => right.TaskId, right => (right.CanChange, right.IsOfAnotherProject));

        Assert.Equal((true, false), rights[own]);
        Assert.Equal((true, true), rights[engine]);
    }

    [Fact]
    public async Task A_move_onto_a_day_off_is_saved_as_dropped()
    {
        long task = await AddOwnAsync(_cast.Mona, THURSDAY);

        await MoveAsync(_cast.Mona, new Move(task, THURSDAY, FRIDAY));

        Assert.Equal(FRIDAY, (await _cast.Mona.Tasks.GetTaskAsync(task, Ct)).DueDate);
    }

    [Fact]
    public async Task Of_two_people_who_move_a_task_from_the_same_day_at_once_one_is_refused()
    {
        for (int race = 0; race < RACES; race++)
        {
            long task = await AddOwnAsync(_cast.Mona, THURSDAY);

            Refusal?[] outcomes = await Task.WhenAll(
                TestWorkspace.OutcomeAsync(() => MoveAsync(_cast.Mona, new Move(task, THURSDAY, TUESDAY))),
                TestWorkspace.OutcomeAsync(() => MoveAsync(_cast.Dina, new Move(task, THURSDAY, SATURDAY))));

            Assert.Equal([null, Refusal.DatesChanged], outcomes.Order());
            Assert.Equal(outcomes[0] is null ? TUESDAY : SATURDAY, (await _cast.Mona.Tasks.GetTaskAsync(task, Ct)).DueDate);
        }
    }

    [Fact]
    public async Task An_undated_task_someone_dated_meanwhile_keeps_their_date()
    {
        long task = await _cast.Mona.QuickAddOwnAsync(_cast.ProjectId, "Someday");
        await MoveAsync(_cast.Dina, new Move(task, null, TUESDAY));

        await TestWorkspace.AssertRefusedAsync(Refusal.DatesChanged, () => MoveAsync(_cast.Mona, new Move(task, null, THURSDAY)));

        Assert.Equal(TUESDAY, (await _cast.Mona.Tasks.GetTaskAsync(task, Ct)).DueDate);
    }

    private static Task MoveAsync(TestWorkspace.Member mover, Move move) =>
        mover.Dates.ChangeDatesAsync(new ChangeDatesForm { TaskId = move.TaskId, Due = new DateUpdate(move.To), Seen = new SeenDates { Due = move.From } }, Ct);

    /// <summary>Asserts that <paramref name="person" /> sees no adding, when they may read the project, and is refused for <paramref name="refusal" />, or for any reason when it is null.</summary>
    private async Task AssertCannotAddAsync(TestWorkspace.Member person, Refusal? refusal)
    {
        Assert.False(await CanAddOwnAsync(person));
        Refusal? outcome = await TestWorkspace.OutcomeAsync(() => AddOwnAsync(person, THURSDAY));
        Assert.NotNull(outcome);
        Assert.Equal(refusal ?? outcome, outcome);
    }

    private Task<long> AddOwnAsync(TestWorkspace.Member maker, DateOnly due) =>
        maker.QuickAddAsync(new QuickAddForm { ProjectId = _cast.ProjectId, Name = "Sketch the hero", OwnDueDate = due });

    private async Task<bool> CanAddOwnAsync(TestWorkspace.Member reader) => (await CalendarAsync(reader)).CanAddOwn;

    private Task<ProjectDetail> CalendarAsync(TestWorkspace.Member reader) =>
        reader.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _cast.ProjectId, Filter = TaskFilter.All, Layout = ViewLayout.Calendar, ShouldReadDateRights = true }, Ct);

    private readonly record struct Move(long TaskId, DateOnly? From, DateOnly To);
}
