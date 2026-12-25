using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Domain.Views;

namespace Hasana.Server.Apis.Tests;

public sealed class CalendarChangeTests(PostgresContainer postgres) : ArtTeamCalendarTestsBase(postgres)
{
    private const int RACES = 5;

    private static readonly DateOnly TUESDAY = new(2026, 12, 15);
    private static readonly DateOnly FRIDAY = new(2026, 12, 18);
    private static readonly DateOnly SATURDAY = new(2026, 12, 19);

    [Fact]
    public async Task A_task_added_on_a_day_is_its_makers_due_then_and_tells_nobody()
    {
        foreach (TestWorkspace.Member maker in new[] { Cast.Mona, Cast.Dina, Cast.Sami })
        {
            Assert.True(await CanAddOwnAsync(maker));

            long id = await AddOwnAsync(maker, SATURDAY);

            TaskDetail task = await maker.Tasks.GetTaskAsync(id, Ct);
            Assert.Equal((maker.Id, Cast.ArtId, SATURDAY, SATURDAY, null, 0), (task.Assignee?.Id, task.AssigneeTeam?.Id, task.DueDate, task.OriginalDueDate, task.StartDate, task.PushCount));
            Assert.Null(task.Requester);
            Assert.Contains(task.Followers, follower => follower.Id == maker.Id);
            Assert.Equal(0, await Cast.Workspace.ToldAsync(maker, NoticeKind.Assigned));
        }

        Assert.Equal(0, await Cast.Workspace.ToldAsync(Cast.Sami, NoticeKind.LandedInIntake));
    }

    [Fact]
    public async Task Whoever_may_not_assign_themselves_in_the_owning_team_has_no_adding_and_is_refused()
    {
        TestWorkspace.Member guest = await Cast.Workspace.AddPersonToAsync("Huda Karim", (Cast.ArtId, TeamRole.Guest));

        await AssertCannotAddAsync(Cast.Lina, Refusal.AssigneeNotInTeam);
        await AssertCannotAddAsync(Cast.Omar, Refusal.ProjectChangeNotAllowed);
        await AssertCannotAddAsync(guest, null);

        await Cast.Sami.Teams.ChangePoliciesAsync(new TeamPoliciesForm { TeamId = Cast.ArtId, IsLeadOnly = true, DispatcherIds = null }, Ct);

        await AssertCannotAddAsync(Cast.Mona, Refusal.AssignmentNotAllowed);
        Assert.True(await CanAddOwnAsync(Cast.Dina));
        Assert.Empty((await CalendarAsync(Cast.Mona)).Sections.SelectMany(section => section.Tasks));
    }

    [Fact]
    public async Task A_task_another_project_owns_is_marked_on_the_calendar_even_for_whoever_may_change_its_dates()
    {
        long own = await AddOwnAsync(Cast.Mona, THURSDAY);
        long engine = await Cast.Mona.QuickAddOwnAsync(await Cast.Mona.CreateProjectAsync("Engine", Cast.ArtId), "Engine upgrade");
        await Cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = engine, ProjectId = Cast.ProjectId }, Ct);

        Dictionary<long, (bool, bool)> rights = (await CalendarAsync(Cast.Mona)).DateRights.ToDictionary(right => right.TaskId, right => (right.CanChange, right.IsOfAnotherProject));

        Assert.Equal((true, false), rights[own]);
        Assert.Equal((true, true), rights[engine]);
    }

    [Fact]
    public async Task A_move_onto_a_day_off_is_saved_as_dropped()
    {
        long task = await AddOwnAsync(Cast.Mona, THURSDAY);

        await MoveAsync(Cast.Mona, new Move(task, THURSDAY, FRIDAY));

        Assert.Equal(FRIDAY, (await Cast.Mona.Tasks.GetTaskAsync(task, Ct)).DueDate);
    }

    [Fact]
    public async Task Of_two_people_who_move_a_task_from_the_same_day_at_once_one_is_refused()
    {
        for (int race = 0; race < RACES; race++)
        {
            long task = await AddOwnAsync(Cast.Mona, THURSDAY);

            Refusal?[] outcomes = await Task.WhenAll(
                TestWorkspace.OutcomeAsync(() => MoveAsync(Cast.Mona, new Move(task, THURSDAY, TUESDAY))),
                TestWorkspace.OutcomeAsync(() => MoveAsync(Cast.Dina, new Move(task, THURSDAY, SATURDAY))));

            Assert.Equal([null, Refusal.DatesChanged], outcomes.Order());
            Assert.Equal(outcomes[0] is null ? TUESDAY : SATURDAY, (await Cast.Mona.Tasks.GetTaskAsync(task, Ct)).DueDate);
        }
    }

    [Fact]
    public async Task An_undated_task_someone_dated_meanwhile_keeps_their_date()
    {
        long task = await Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "Someday");
        await MoveAsync(Cast.Dina, new Move(task, null, TUESDAY));

        await TestWorkspace.AssertRefusedAsync(Refusal.DatesChanged, () => MoveAsync(Cast.Mona, new Move(task, null, THURSDAY)));

        Assert.Equal(TUESDAY, (await Cast.Mona.Tasks.GetTaskAsync(task, Ct)).DueDate);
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
        maker.QuickAddAsync(new QuickAddForm { ProjectId = Cast.ProjectId, Name = "Sketch the hero", OwnDueDate = due });

    private async Task<bool> CanAddOwnAsync(TestWorkspace.Member reader) => (await CalendarAsync(reader)).CanAddOwn;

    private Task<ProjectDetail> CalendarAsync(TestWorkspace.Member reader) =>
        reader.Projects.GetProjectAsync(new ProjectQuery { ProjectId = Cast.ProjectId, Filter = TaskFilter.All, Layout = ViewLayout.Calendar, ShouldReadDateRights = true }, Ct);

    private readonly record struct Move(long TaskId, DateOnly? From, DateOnly To);
}
