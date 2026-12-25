using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

public sealed class TaskRowRightsTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateOnly TODAY = new(2026, 12, 14);
    private static readonly DateOnly THURSDAY = new(2026, 12, 17);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private long _sketch;
    private ArtTeamCast _cast = null!;
    private TestWorkspace.Member _huda = null!;

    /// <summary>Mona is assigned the sketch, due on Thursday; Huda works in Art beside her.</summary>
    public async ValueTask InitializeAsync()
    {
        _cast = await ArtTeamCast.StartAsync(postgres, TODAY);
        _sketch = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Sketch the hero");
        await _cast.Mona.AssignAsync(_sketch, _cast.Mona.Id);
        await _cast.Mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(_sketch, THURSDAY), Ct);
        _huda = await _cast.Workspace.AddPersonToAsync("Huda Karim", (_cast.ArtId, TeamRole.Member));
    }

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task A_row_says_what_the_task_pane_says_the_reader_may_change()
    {
        long unassigned = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Ink the hero");
        long asked = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Rig the cape");
        await _cast.Mona.AssignTeamAsync(asked, _cast.StudioId);
        long[] taskIds = [_sketch, unassigned, asked];

        foreach (TestWorkspace.Member reader in new[] { _cast.Mona, _huda, _cast.Dina, _cast.Sami, _cast.Lina, _cast.Omar })
        {
            IReadOnlyList<TaskRowRights> rights = await RightsAsync(reader, taskIds);
            foreach (TaskRowRights right in rights)
            {
                TaskDetail pane = await reader.Tasks.GetTaskAsync(right.TaskId, Ct);
                Assert.Equal((pane.CanAssign, pane.CanEditDueDate, pane.CanEditStartDate), (right.CanAssign, right.CanChangeDates, right.CanChangeStart));
            }
        }
    }

    [Fact]
    public async Task A_row_says_what_the_task_pane_says_a_change_of_the_dates_reaches()
    {
        long asked = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Rig the cape");
        await _cast.Mona.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = asked, Date = THURSDAY }, Ct);
        await _cast.Mona.AssignTeamAsync(asked, _cast.StudioId);

        foreach (TestWorkspace.Member reader in new[] { _cast.Mona, _cast.Lina })
        {
            TaskDetail pane = await reader.Tasks.GetTaskAsync(asked, Ct);
            TaskDateStakes stakes = Assert.Single(await RightsAsync(reader, asked)).Dates!.Stakes;
            Assert.Equal(new TaskDateStakes { RequestedDate = THURSDAY, IsRequesterTold = reader != _cast.Mona }, stakes);
            Assert.Equal(TaskDateStakes.From(pane, reader.Id), stakes);
        }
    }

    [Fact]
    public async Task A_row_says_that_clearing_the_Due_date_stops_a_Repeat()
    {
        await _cast.Mona.Tasks.ChangeRepeatAsync(new RepeatForm { TaskId = _sketch, Kind = RepeatKind.Weekly, Weekdays = [DayOfWeek.Friday] }, Ct);

        Assert.Equal(new TaskDateStakes { HasRepeat = true }, Assert.Single(await RightsAsync(_cast.Mona, _sketch)).Dates!.Stakes);
    }

    [Fact]
    public async Task Someone_beside_the_assignee_may_assign_the_task_but_not_move_its_dates()
    {
        TaskRowRights right = Assert.Single(await RightsAsync(_huda, _sketch));

        Assert.Equal((true, false, false), (right.CanAssign, right.CanChangeDates, right.CanChangeStart));
    }

    [Fact]
    public async Task A_closed_task_keeps_its_dates()
    {
        await _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _sketch, Status = WorkStatus.Done }, Ct);

        TaskRowRights right = Assert.Single(await RightsAsync(_cast.Mona, _sketch));

        Assert.Equal((true, false), (right.CanAssign, right.CanChangeDates));
    }

    [Fact]
    public async Task A_task_out_of_the_readers_sight_is_left_out()
    {
        long vault = await _cast.Mona.CreateProjectAsync("Vault", (_cast.ArtId, ItemVisibility.Private));
        long hidden = await _cast.Mona.QuickAddAsync(vault, "Hidden sketch");
        TestWorkspace.Member outsider = await _cast.Workspace.AddPersonAsync("Noor Saleh");

        Assert.DoesNotContain(await RightsAsync(outsider, _sketch, hidden), right => right.TaskId == hidden);
        Assert.Contains(await RightsAsync(_cast.Mona, _sketch, hidden), right => right.TaskId == hidden);
    }

    private static async Task<IReadOnlyList<TaskRowRights>> RightsAsync(TestWorkspace.Member reader, params long[] taskIds) =>
        await reader.Tasks.GetRowRightsAsync(new TaskRowRightsQuery { TaskIds = taskIds.ToList() }, Ct);
}
