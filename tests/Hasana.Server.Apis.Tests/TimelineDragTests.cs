using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

public sealed class TimelineDragTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateOnly TODAY = new(2026, 12, 14);
    private static readonly DateOnly TUESDAY = new(2026, 12, 15);
    private static readonly DateOnly THURSDAY = new(2026, 12, 17);
    private static readonly DateOnly FRIDAY = new(2026, 12, 18);
    private static readonly DateOnly NEXT_SUNDAY = new(2026, 12, 20);
    private static readonly DateOnly NEXT_MONDAY = new(2026, 12, 21);
    private static readonly DateOnly NEXT_TUESDAY = new(2026, 12, 22);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtTeamCast _cast = null!;
    private TestWorkspace.Member _huda = null!;
    private long _sketch;

    /// <summary>Mona is assigned the sketch, due on Thursday; Huda works in Art beside her.</summary>
    public async ValueTask InitializeAsync()
    {
        _cast = await ArtTeamCast.StartAsync(postgres, TODAY);
        _huda = await _cast.Workspace.AddPersonToAsync("Huda Karim", (_cast.ArtId, TeamRole.Member));
        _sketch = await DatedAsync("Sketch the hero", THURSDAY);
    }

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task The_Timeline_reads_whose_dates_the_reader_may_change_by_the_right_the_change_itself_asks()
    {
        Assert.Equal(new TaskDateRights(_sketch, true, true, "Art"), Assert.Single(await RightsAsync(_cast.Mona)));
        Assert.Equal(new TaskDateRights(_sketch, true, true, "Art"), Assert.Single(await RightsAsync(_cast.Dina)));
        Assert.Equal(new TaskDateRights(_sketch, true, true, "Art"), Assert.Single(await RightsAsync(_cast.Lina)));
        Assert.Equal(new TaskDateRights(_sketch, false, false, "Art"), Assert.Single(await RightsAsync(_huda)));
        Assert.Equal(new TaskDateRights(_sketch, false, false, "Art"), Assert.Single(await RightsAsync(_cast.Omar)));
    }

    [Fact]
    public async Task Each_reader_may_change_exactly_the_dates_the_Timeline_says_they_may()
    {
        long beta = await DatedAsync("Beta", THURSDAY);
        await _cast.Mona.Tasks.SetMilestoneAsync(new MilestoneForm { TaskId = beta, IsMilestone = true }, Ct);
        long asked = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Rig the cape");
        await _cast.Mona.AssignTeamAsync(asked, _cast.StudioId);
        await _cast.Lina.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(asked, THURSDAY), Ct);
        DateOnly day = NEXT_SUNDAY;
        List<bool> answers = [];

        foreach (TestWorkspace.Member reader in new[] { _cast.Mona, _huda, _cast.Dina, _cast.Sami, _cast.Lina, _cast.Omar })
        {
            foreach (TaskDateRights right in await RightsAsync(reader))
            {
                day = day.AddDays(1);
                Assert.Equal(right.CanChange, await TryAsync(reader, ChangeDatesForm.ForDueDate(right.TaskId, day)));
                if (right.CanChange)
                    Assert.Equal(right.CanChangeStart, await TryAsync(reader, ChangeDatesForm.ForStartDate(right.TaskId, day)));

                answers.Add(right.CanChange);
            }
        }

        Assert.Equal((18, 10), (answers.Count, answers.Count(canChange => canChange)));
    }

    [Fact]
    public async Task A_dated_task_of_another_project_that_blocks_one_shown_says_who_may_change_its_dates()
    {
        long other = await _cast.Mona.CreateProjectAsync("Engine", _cast.ArtId);
        long engine = await _cast.Mona.QuickAddAsync(other, "Engine upgrade");
        await _cast.Mona.AssignAsync(engine, _cast.Mona.Id);
        await _cast.Mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(engine, TUESDAY), Ct);
        await _cast.Workspace.Server.Api<IDependencyService>(_cast.Mona.Browser).SetDependencyAsync(new DependencyForm { TaskId = _sketch, OtherTaskId = engine, Direction = DependencyDirection.BlockedBy }, Ct);

        Assert.Equal(new TaskDateRights(engine, true, true, "Art"), await RightAsync(_cast.Mona, engine));
        Assert.Equal(new TaskDateRights(engine, false, false, "Art"), await RightAsync(_huda, engine));
    }

    [Fact]
    public async Task A_Milestone_moves_for_whoever_may_change_it_and_a_task_in_Intake_takes_no_Start_date()
    {
        long beta = await DatedAsync("Beta", THURSDAY);
        await _cast.Mona.Tasks.SetMilestoneAsync(new MilestoneForm { TaskId = beta, IsMilestone = true }, Ct);
        long asked = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Rig the cape");
        await _cast.Mona.AssignTeamAsync(asked, _cast.StudioId);
        await _cast.Lina.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(asked, THURSDAY), Ct);

        Assert.Equal(new TaskDateRights(beta, true, false, "Art"), await RightAsync(_huda, beta));
        Assert.Equal(new TaskDateRights(beta, false, false, "Art"), await RightAsync(_cast.Omar, beta));
        Assert.Equal(new TaskDateRights(asked, true, false, "Studio"), await RightAsync(_cast.Lina, asked));
        Assert.Equal(new TaskDateRights(asked, false, false, "Studio"), await RightAsync(_cast.Mona, asked));
    }

    [Fact]
    public async Task Only_open_tasks_the_view_lists_are_read_and_only_when_asked()
    {
        long someday = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Someday");
        long done = await DatedAsync("Rig", THURSDAY);
        await _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = done, Status = WorkStatus.Done }, Ct);

        Assert.Equal([_sketch, someday], (await RightsAsync(_cast.Mona)).Select(right => right.TaskId).Order());
        Assert.Empty((await _cast.Mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _cast.ProjectId }, Ct)).DateRights);
    }

    [Fact]
    public async Task A_task_owned_by_another_project_names_no_team_until_it_is_assigned_to_one()
    {
        long secret = await _cast.Mona.CreateProjectAsync("Secret plans", (_cast.ArtId, ItemVisibility.Private));
        long cape = await _cast.Mona.QuickAddAsync(secret, "Sew the cape");
        await _cast.Mona.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = secret, PersonId = _cast.Dina.Id }, Ct);
        await _cast.Dina.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(cape, THURSDAY), Ct);
        await _cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = cape, ProjectId = _cast.ProjectId }, Ct);

        Assert.Equal(new TaskDateRights(cape, false, false, null), await RightAsync(_cast.Omar, cape));
    }

    [Fact]
    public async Task Moving_both_dates_keeps_the_length_in_calendar_days_shifts_dependents_in_Working_days_and_one_undo_takes_it_all_back()
    {
        await _cast.Mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForStartDate(_sketch, TUESDAY), Ct);
        long ink = await DatedAsync("Ink the hero", NEXT_MONDAY);
        await _cast.Mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForStartDate(ink, NEXT_SUNDAY), Ct);
        await _cast.Workspace.Server.Api<IDependencyService>(_cast.Mona.Browser).SetDependencyAsync(new DependencyForm { TaskId = ink, OtherTaskId = _sketch, Direction = DependencyDirection.BlockedBy }, Ct);

        DateChangeResult moved = await _cast.Mona.Dates.ChangeDatesAsync(
            new ChangeDatesForm { TaskId = _sketch, Start = new DateUpdate(FRIDAY), Due = new DateUpdate(NEXT_SUNDAY), IsNoticeHeld = true }, Ct);

        Assert.Equal((FRIDAY, NEXT_SUNDAY), await DatesAsync(_sketch));
        Assert.Equal((ink, new DateMove(NEXT_MONDAY, NEXT_TUESDAY)), (Assert.Single(moved.Shifted).TaskId, moved.Shifted[0].Due));
        Assert.Equal((NEXT_MONDAY, NEXT_TUESDAY), await DatesAsync(ink));

        await _cast.Mona.Undo.UndoAsync(moved.UndoToken!.Value, Ct);

        Assert.Equal((TUESDAY, THURSDAY), await DatesAsync(_sketch));
        Assert.Equal((NEXT_SUNDAY, NEXT_MONDAY), await DatesAsync(ink));
        Assert.Equal((0, 0), ((await _cast.Mona.Tasks.GetTaskAsync(_sketch, Ct)).PushCount, (await _cast.Mona.Tasks.GetTaskAsync(ink, Ct)).ShiftPushCount));
    }

    [Fact]
    public async Task Both_dates_move_earlier_together_past_the_old_start_date()
    {
        await _cast.Mona.Dates.ChangeDatesAsync(new ChangeDatesForm { TaskId = _sketch, Start = new DateUpdate(NEXT_SUNDAY), Due = new DateUpdate(NEXT_TUESDAY) }, Ct);

        await _cast.Mona.Dates.ChangeDatesAsync(new ChangeDatesForm { TaskId = _sketch, Start = new DateUpdate(TUESDAY), Due = new DateUpdate(THURSDAY) }, Ct);

        Assert.Equal((TUESDAY, THURSDAY), await DatesAsync(_sketch));
    }

    /// <summary>Whether <paramref name="person" /> may make <paramref name="change" />, by the rules on who changes dates and which tasks take a Start date.</summary>
    private static async Task<bool> TryAsync(TestWorkspace.Member person, ChangeDatesForm change)
    {
        try
        {
            await person.Dates.ChangeDatesAsync(change, Ct);
            return true;
        }
        catch (RefusedException refused) when (refused.Reason is Refusal.DueDateNotAllowed or Refusal.StartDateNotOnMilestone or Refusal.StartDateNotInIntake)
        {
            return false;
        }
    }

    private async Task<(DateOnly? Start, DateOnly? Due)> DatesAsync(long taskId)
    {
        TaskDetail detail = await _cast.Mona.Tasks.GetTaskAsync(taskId, Ct);
        return (detail.StartDate, detail.DueDate);
    }

    private async Task<long> DatedAsync(string name, DateOnly due)
    {
        long id = await _cast.Mona.QuickAddAsync(_cast.ProjectId, name);
        await _cast.Mona.AssignAsync(id, _cast.Mona.Id);
        await _cast.Mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(id, due), Ct);
        return id;
    }

    /// <summary>What a project's Timeline tells <paramref name="reader" /> of the dates they may change.</summary>
    private async Task<IReadOnlyList<TaskDateRights>> RightsAsync(TestWorkspace.Member reader) =>
        (await reader.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _cast.ProjectId, Filter = TaskFilter.All, ShouldReadDateRights = true, ShouldReadDependencies = true }, Ct)).DateRights;

    private async Task<TaskDateRights> RightAsync(TestWorkspace.Member reader, long taskId) => Assert.Single(await RightsAsync(reader), right => right.TaskId == taskId);
}
