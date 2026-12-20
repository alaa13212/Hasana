using Hasana.Application.Activity;
using Hasana.Application.Inbox;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

public sealed class ShiftTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateOnly MONDAY = new(2026, 12, 14);
    private static readonly DateOnly TUESDAY = new(2026, 12, 15);
    private static readonly DateOnly WEDNESDAY = new(2026, 12, 16);
    private static readonly DateOnly THURSDAY = new(2026, 12, 17);
    private static readonly DateOnly NEXT_SUNDAY = new(2026, 12, 20);
    private static readonly DateOnly NEXT_MONDAY = new(2026, 12, 21);
    private static readonly DateOnly NEXT_TUESDAY = new(2026, 12, 22);
    private static readonly DateOnly NEXT_WEDNESDAY = new(2026, 12, 23);
    private static readonly DateOnly NEXT_THURSDAY = new(2026, 12, 24);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _huda = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _omar = null!;
    private long _art;
    private long _engineering;
    private long _project;
    private long _sketch;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres, IsolatedServer.WebAndWorkers);
        _art = await _workspace.CreateTeamAsync("Art");
        _engineering = await _workspace.CreateTeamAsync("Engineering");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Lead));
        _huda = await _workspace.AddPersonToAsync("Huda Nasser", (_art, TeamRole.Member));
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (_engineering, TeamRole.Lead));
        _omar = await _workspace.AddPersonToAsync("Omar Salem", (_engineering, TeamRole.Member));
        _project = await _mona.CreateProjectAsync("Spring release", _art);
        _sketch = await EngineeringTaskAsync((_project, "Sketch the hero"), (null, MONDAY));
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_Delivery_project_starts_on_Consume_buffer_a_Backlog_on_None_and_its_editors_change_it_on_the_record()
    {
        long backlog = await _mona.CreateBacklogAsync("Ideas", _art);

        Assert.Equal(ShiftMode.ConsumeBuffer, (await _mona.Projects.GetProjectSettingsAsync(_project, Ct)).ShiftMode);
        Assert.Equal(ShiftMode.None, (await _mona.Projects.GetProjectSettingsAsync(backlog, Ct)).ShiftMode);

        await SetModeAsync(_project, ShiftMode.MaintainBuffer);

        Assert.Equal(ShiftMode.MaintainBuffer, (await _omar.Projects.GetProjectSettingsAsync(_project, Ct)).ShiftMode);
        ProjectActivityView entry = Assert.Single(await _workspace.Server.Api<IProjectOverviewService>(_omar.Browser).GetActivityAsync(_project, Ct),
            item => item.Kind == ProjectActivityKind.ShiftModeChanged);
        Assert.Equal((ShiftMode.ConsumeBuffer, ShiftMode.MaintainBuffer, "Mona Al-Saud"), (entry.FromShiftMode!.Value, entry.ToShiftMode!.Value, entry.Actor.Name));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed,
            () => _omar.Projects.SetShiftModeAsync(new ShiftModeForm { ProjectId = _project, ShiftMode = ShiftMode.None }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownShiftMode,
            () => _mona.Projects.SetShiftModeAsync(new ShiftModeForm { ProjectId = _project, ShiftMode = (ShiftMode)9 }, Ct));
    }

    [Fact]
    public async Task Consume_buffer_moves_only_an_overlapping_dependent_in_Working_days_keeping_its_length_as_a_push_with_Hasanas_reason()
    {
        long ink = await EngineeringTaskAsync((_project, "Ink the hero"), (TUESDAY, WEDNESDAY));
        long colour = await EngineeringTaskAsync((_project, "Colour the hero"), (NEXT_WEDNESDAY, NEXT_WEDNESDAY));
        await BlocksAsync((_sketch, ink));
        await BlocksAsync((_sketch, colour));

        DateChangeResult moved = await MoveDueAsync(new DueMove(_omar, _sketch, WEDNESDAY));

        ShiftedTask shifted = Assert.Single(moved.Shifted);
        Assert.Equal((ink, "Ink the hero"), (shifted.TaskId, shifted.Name));
        Assert.Equal((new DateMove(WEDNESDAY, NEXT_SUNDAY), new DateMove(TUESDAY, THURSDAY)), (shifted.Due, shifted.Start));
        Assert.Empty(moved.Kept);
        TaskDetail detail = await _omar.Tasks.GetTaskAsync(ink, Ct);
        Assert.Equal((THURSDAY, NEXT_SUNDAY, WEDNESDAY, 1), (detail.StartDate!.Value, detail.DueDate!.Value, detail.OriginalDueDate!.Value, detail.ManualPushCount));
        Assert.Equal(NEXT_WEDNESDAY, (await _omar.Tasks.GetTaskAsync(colour, Ct)).DueDate);
        ActivityView push = Assert.Single(await ActivityAsync(_omar, ink), entry => entry.Kind == ActivityKind.DueDateShifted);
        Assert.Equal(("Sketch the hero", "Omar Salem"), (push.Reason, push.Actor.Name));
    }

    [Fact]
    public async Task The_reason_of_a_shift_cannot_be_replaced_by_a_preset()
    {
        long ink = await EngineeringTaskAsync((_project, "Ink the hero"), (TUESDAY, WEDNESDAY));
        await BlocksAsync((_sketch, ink));

        DateChangeResult moved = await MoveDueAsync(new DueMove(_omar, _sketch, WEDNESDAY, IsHeld: true));
        await _omar.Dates.GiveDateChangeReasonAsync(new DateChangeReasonForm { UndoToken = moved.UndoToken!.Value, ReasonText = "Scope grew" }, Ct);

        Assert.Equal("Sketch the hero", Assert.Single(await ActivityAsync(_omar, ink), entry => entry.Kind == ActivityKind.DueDateShifted).Reason);
        Assert.Contains(await ActivityAsync(_omar, _sketch), entry => entry.Kind == ActivityKind.DueDateChanged && entry.Reason == "Scope grew");
    }

    [Fact]
    public async Task Maintain_buffer_keeps_every_gap_down_the_chain_and_moving_earlier_shifts_nothing()
    {
        await SetModeAsync(_project, ShiftMode.MaintainBuffer);
        long ink = await EngineeringTaskAsync((_project, "Ink the hero"), (NEXT_SUNDAY, NEXT_MONDAY));
        long colour = await EngineeringTaskAsync((_project, "Colour the hero"), (null, NEXT_TUESDAY));
        await BlocksAsync((_sketch, ink));
        await BlocksAsync((ink, colour));

        DateChangeResult moved = await MoveDueAsync(new DueMove(_omar, _sketch, WEDNESDAY));

        Assert.Equal([ink, colour], moved.Shifted.Select(task => task.TaskId));
        TaskDetail inked = await _omar.Tasks.GetTaskAsync(ink, Ct);
        Assert.Equal((NEXT_TUESDAY, NEXT_WEDNESDAY), (inked.StartDate!.Value, inked.DueDate!.Value));
        TaskDetail coloured = await _omar.Tasks.GetTaskAsync(colour, Ct);
        Assert.Equal((null, NEXT_THURSDAY), (coloured.StartDate, coloured.DueDate!.Value));

        DateChangeResult earlier = await MoveDueAsync(new DueMove(_omar, _sketch, TUESDAY));

        Assert.Empty(earlier.Shifted);
        Assert.Equal(NEXT_WEDNESDAY, (await _omar.Tasks.GetTaskAsync(ink, Ct)).DueDate);
    }

    [Fact]
    public async Task Each_dependent_follows_its_own_projects_Shift_mode_across_projects()
    {
        long backlog = await _mona.CreateBacklogAsync("Ideas", _art);
        long idea = await EngineeringTaskAsync((backlog, "Try a darker palette"), (TUESDAY, WEDNESDAY));
        long ink = await EngineeringTaskAsync((_project, "Ink the hero"), (TUESDAY, WEDNESDAY));
        long rough = await EngineeringTaskAsync((backlog, "Rough the poster"), (null, MONDAY));
        long poster = await EngineeringTaskAsync((_project, "Print the poster"), (TUESDAY, TUESDAY));
        await BlocksAsync((_sketch, idea));
        await BlocksAsync((_sketch, ink));
        await BlocksAsync((rough, poster));

        DateChangeResult moved = await MoveDueAsync(new DueMove(_omar, _sketch, WEDNESDAY));
        DateChangeResult fromBacklog = await MoveDueAsync(new DueMove(_omar, rough, TUESDAY));

        Assert.Equal(ink, Assert.Single(moved.Shifted).TaskId);
        KeptTask kept = Assert.Single(moved.Kept);
        Assert.Equal((idea, ShiftKeptReason.ShiftModeNone), (kept.TaskId, kept.Reason));
        Assert.Equal(WEDNESDAY, (await _omar.Tasks.GetTaskAsync(idea, Ct)).DueDate);
        Assert.Equal(poster, Assert.Single(fromBacklog.Shifted).TaskId);
    }

    [Fact]
    public async Task Closed_paused_and_unchangeable_dependents_keep_their_dates_and_are_listed_with_why_a_private_one_unnamed()
    {
        long closed = await EngineeringTaskAsync((_project, "Ink the hero"), (TUESDAY, WEDNESDAY));
        long paused = await EngineeringTaskAsync((_project, "Colour the hero"), (TUESDAY, WEDNESDAY));
        long others = await ArtTaskAsync((_project, "Letter the title"), WEDNESDAY);
        long secret = await ArtTaskAsync((await _mona.CreateProjectAsync("Surprise", (_art, ProjectVisibility.Private)), "Hide the easter egg"), WEDNESDAY);
        foreach (long dependent in new[] { closed, paused, others, secret })
            await BlocksAsync((_sketch, dependent), _mona);
        await _omar.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = closed, Status = WorkStatus.Done }, Ct);
        await PauseAsync(paused);

        DateChangeResult moved = await MoveDueAsync(new DueMove(_omar, _sketch, WEDNESDAY));

        Assert.Empty(moved.Shifted);
        Assert.Equal(
            [(closed, "Ink the hero", ShiftKeptReason.Closed), (paused, "Colour the hero", ShiftKeptReason.Paused), (others, "Letter the title", ShiftKeptReason.NoRight), (secret, null, ShiftKeptReason.NoRight)],
            moved.Kept.Select(kept => (kept.TaskId, kept.Name, kept.Reason)).OrderBy(kept => kept.TaskId));
        Assert.Equal(WEDNESDAY, (await _mona.Tasks.GetTaskAsync(others, Ct)).DueDate);
    }

    [Fact]
    public async Task A_shift_tells_the_Requester_and_the_lead_once_it_passes_the_Requested_date()
    {
        long ink = await EngineeringTaskAsync((_project, "Ink the hero"), (TUESDAY, WEDNESDAY));
        await _mona.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = ink, Date = WEDNESDAY }, Ct);
        await BlocksAsync((_sketch, ink));
        int changed = await ToldAsync(_mona, NoticeKind.DueDateChanged);
        int passed = await ToldAsync(_lina, NoticeKind.DueDatePassedRequested);

        await MoveDueAsync(new DueMove(_omar, _sketch, WEDNESDAY));

        Assert.Equal(changed + 2, await ToldAsync(_mona, NoticeKind.DueDateChanged));
        Assert.Equal(passed + 1, await ToldAsync(_lina, NoticeKind.DueDatePassedRequested));
    }

    [Fact]
    public async Task A_blocking_task_the_reader_may_not_read_is_never_named_by_the_shift_it_made()
    {
        long legal = await _workspace.CreateTeamAsync("Legal");
        TestWorkspace.Member rana = await _workspace.AddPersonToAsync("Rana Aziz", (legal, TeamRole.Member));
        long plan = await ArtTaskAsync((await _mona.CreateProjectAsync("Surprise", (_art, ProjectVisibility.Private)), "Plan the surprise"), MONDAY);
        long ink = await ArtTaskAsync((_project, "Ink the hero"), WEDNESDAY);
        await BlocksAsync((plan, ink), _mona);

        DateChangeResult moved = await MoveDueAsync(new DueMove(_mona, plan, WEDNESDAY));

        Assert.Equal(ink, Assert.Single(moved.Shifted).TaskId);
        Assert.Equal("Plan the surprise", Assert.Single(await ActivityAsync(_mona, ink), entry => entry.Kind == ActivityKind.DueDateShifted).Reason);
        Assert.Null(Assert.Single(await ActivityAsync(rana, ink), entry => entry.Kind == ActivityKind.DueDateShifted).Reason);
    }

    [Fact]
    public async Task One_Undo_takes_back_the_move_and_every_push_it_made_and_is_refused_once_a_shifted_date_changed()
    {
        await SetModeAsync(_project, ShiftMode.MaintainBuffer);
        long ink = await EngineeringTaskAsync((_project, "Ink the hero"), (NEXT_SUNDAY, NEXT_MONDAY));
        long colour = await EngineeringTaskAsync((_project, "Colour the hero"), (null, NEXT_TUESDAY));
        await BlocksAsync((_sketch, ink));
        await BlocksAsync((ink, colour));
        int entries = (await ActivityAsync(_omar, colour)).Count;
        int told = await ToldAsync(_mona, NoticeKind.DueDateChanged) + await ToldAsync(_mona, NoticeKind.DueDateChangeUndone);

        DateChangeResult moved = await MoveDueAsync(new DueMove(_omar, _sketch, WEDNESDAY, IsHeld: true));
        await _omar.Dates.UndoDateChangeAsync(moved.UndoToken!.Value, Ct);

        TaskDetail inked = await _omar.Tasks.GetTaskAsync(ink, Ct);
        Assert.Equal((NEXT_SUNDAY, NEXT_MONDAY, NEXT_MONDAY, 0), (inked.StartDate!.Value, inked.DueDate!.Value, inked.OriginalDueDate!.Value, inked.ManualPushCount));
        Assert.Equal((NEXT_TUESDAY, 0), ((await _omar.Tasks.GetTaskAsync(colour, Ct)).DueDate!.Value, (await _omar.Tasks.GetTaskAsync(colour, Ct)).ManualPushCount));
        Assert.Equal(MONDAY, (await _omar.Tasks.GetTaskAsync(_sketch, Ct)).DueDate);
        Assert.Equal(entries, (await ActivityAsync(_omar, colour)).Count);
        await ExpireAsync();
        Assert.Equal(told, await ToldAsync(_mona, NoticeKind.DueDateChanged) + await ToldAsync(_mona, NoticeKind.DueDateChangeUndone));

        DateChangeResult again = await MoveDueAsync(new DueMove(_omar, _sketch, WEDNESDAY));
        await _lina.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(colour, NEXT_THURSDAY.AddDays(7)), Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.UndoDatesChangedSince, () => _omar.Dates.UndoDateChangeAsync(again.UndoToken!.Value, Ct));
        Assert.Equal(WEDNESDAY, (await _omar.Tasks.GetTaskAsync(_sketch, Ct)).DueDate);
        Assert.Equal(NEXT_WEDNESDAY, (await _omar.Tasks.GetTaskAsync(ink, Ct)).DueDate);
    }

    [Fact]
    public async Task Held_notices_of_every_shift_go_out_when_the_message_closes()
    {
        long ink = await EngineeringTaskAsync((_project, "Ink the hero"), (TUESDAY, WEDNESDAY));
        await BlocksAsync((_sketch, ink));
        int told = await ToldAsync(_mona, NoticeKind.DueDateChanged);

        DateChangeResult moved = await MoveDueAsync(new DueMove(_omar, _sketch, WEDNESDAY, IsHeld: true));
        Assert.Equal(told, await ToldAsync(_mona, NoticeKind.DueDateChanged));

        await _omar.Dates.CloseDateChangeAsync(moved.UndoToken!.Value, Ct);
        await ExpireAsync();

        Assert.Equal(told + 2, await ToldAsync(_mona, NoticeKind.DueDateChanged));
    }

    [Fact]
    public async Task Two_blocking_tasks_moved_at_once_leave_their_dependent_after_both()
    {
        long outline = await EngineeringTaskAsync((_project, "Outline the hero"), (null, MONDAY));
        long ink = await EngineeringTaskAsync((_project, "Ink the hero"), (TUESDAY, WEDNESDAY));
        await BlocksAsync((_sketch, ink));
        await BlocksAsync((outline, ink));

        await Task.WhenAll(MoveDueAsync(new DueMove(_omar, _sketch, WEDNESDAY)), MoveDueAsync(new DueMove(_lina, outline, THURSDAY)));

        TaskDetail detail = await _omar.Tasks.GetTaskAsync(ink, Ct);
        Assert.Equal((NEXT_SUNDAY, NEXT_MONDAY), (detail.StartDate!.Value, detail.DueDate!.Value));
    }

    [Fact]
    public async Task A_move_while_a_dependency_is_added_shifts_the_new_dependent_either_way()
    {
        long ink = await EngineeringTaskAsync((_project, "Ink the hero"), (TUESDAY, WEDNESDAY));
        long colour = await EngineeringTaskAsync((_project, "Colour the hero"), (WEDNESDAY, THURSDAY));
        await BlocksAsync((_sketch, ink));

        await Task.WhenAll(MoveDueAsync(new DueMove(_omar, ink, THURSDAY)), BlocksAsync((ink, colour)));

        TaskDetail detail = await _omar.Tasks.GetTaskAsync(colour, Ct);
        Assert.Equal((NEXT_SUNDAY, NEXT_MONDAY), (detail.StartDate!.Value, detail.DueDate!.Value));
    }

    [Fact]
    public async Task An_agents_date_and_dependency_changes_answer_the_shift_list_and_one_undo_token()
    {
        long ink = await EngineeringTaskAsync((_project, "Ink the hero"), (TUESDAY, WEDNESDAY));
        long colour = await EngineeringTaskAsync((_project, "Colour the hero"), (MONDAY, TUESDAY));
        int told = await ToldAsync(_mona, NoticeKind.DueDateChanged);
        await using McpClient agent = await _workspace.Server.Agents.OpenMcpAsync((await _workspace.Server.Agents.ConnectAsync(_omar.Browser)).AccessToken);

        DateChangeResult linked = await agent.ReadAsync<DateChangeResult>("change_dependencies",
            new { change = new { taskId = ink, add = new object[] { new { otherTaskId = _sketch }, new { otherTaskId = colour } } } });

        ShiftedTask linkShift = Assert.Single(linked.Shifted);
        Assert.Equal((ink, new DateMove(WEDNESDAY, THURSDAY), new DateMove(TUESDAY, WEDNESDAY)), (linkShift.TaskId, linkShift.Due, linkShift.Start));
        Assert.NotNull(linked.UndoToken);

        DateChangeResult moved = await agent.ReadAsync<DateChangeResult>("change_dates", new { dates = new { taskId = _sketch, due = new { date = "2026-12-16" } } });

        ShiftedTask shifted = Assert.Single(moved.Shifted);
        Assert.Equal((ink, new DateMove(THURSDAY, NEXT_SUNDAY)), (shifted.TaskId, shifted.Due));
        Assert.Equal(told + 3, await ToldAsync(_mona, NoticeKind.DueDateChanged));

        await agent.CallOkAsync("undo_date_change", new { undoToken = moved.UndoToken });

        Assert.Equal((WEDNESDAY, THURSDAY), ((await _omar.Tasks.GetTaskAsync(ink, Ct)).StartDate!.Value, (await _omar.Tasks.GetTaskAsync(ink, Ct)).DueDate!.Value));
        Assert.Equal(2, await ToldAsync(_mona, NoticeKind.DueDateChangeUndone));
    }

    private static Task<DateChangeResult> MoveDueAsync(DueMove move) =>
        move.Mover.Dates.ChangeDatesAsync(new ChangeDatesForm { TaskId = move.TaskId, Due = new DateUpdate(move.Due), IsNoticeHeld = move.IsHeld }, Ct);

    private Task SetModeAsync(long projectId, ShiftMode mode) => _mona.Projects.SetShiftModeAsync(new ShiftModeForm { ProjectId = projectId, ShiftMode = mode }, Ct);

    private Task BlocksAsync((long Blocking, long Blocked) link, TestWorkspace.Member? by = null) =>
        _workspace.Server.Api<IDependencyService>((by ?? _omar).Browser).SetDependencyAsync(new DependencyForm { TaskId = link.Blocked, OtherTaskId = link.Blocking, Direction = DependencyDirection.BlockedBy }, Ct);

    /// <summary>A task Mona asks Engineering for, which Lina gives Omar with the dates.</summary>
    private async Task<long> EngineeringTaskAsync((long ProjectId, string Name) made, (DateOnly? Start, DateOnly Due) dates)
    {
        long task = await _mona.QuickAddAsync(made.ProjectId, made.Name);
        await _mona.AssignTeamAsync(task, _engineering);
        await _lina.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = task, PersonId = _omar.Id, DueDate = dates.Due }, Ct);
        if (dates.Start is { } start)
            await _omar.Dates.ChangeDatesAsync(ChangeDatesForm.ForStartDate(task, start), Ct);

        return task;
    }

    /// <summary>A task Mona gives Huda in Art with the Due date.</summary>
    private async Task<long> ArtTaskAsync((long ProjectId, string Name) made, DateOnly due)
    {
        long task = await _mona.QuickAddAsync(made.ProjectId, made.Name);
        await _mona.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = task, PersonId = _huda.Id, DueDate = due }, Ct);
        return task;
    }

    private async Task PauseAsync(long taskId)
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        db.DueDatePauses.Add(new DueDatePause { TaskId = taskId, PausedAt = _workspace.Server.Clock.GetUtcNow() });
        await db.SaveChangesAsync(Ct);
    }

    private Task<IReadOnlyList<ActivityView>> ActivityAsync(TestWorkspace.Member reader, long taskId) =>
        _workspace.Server.Api<ITaskActivityService>(reader.Browser).GetActivityAsync(taskId, Ct);

    private async Task<int> ToldAsync(TestWorkspace.Member member, NoticeKind kind)
    {
        int count = 0;
        foreach (InboxQueue queue in Enum.GetValues<InboxQueue>())
            count += (await _workspace.Server.Api<IInboxService>(member.Browser).GetItemsAsync(queue, Ct)).Count(item => item.Kind == kind);

        return count;
    }

    /// <summary>Moves the clock past the Undo token's lifetime and waits for the queued ends of it to run.</summary>
    private async Task ExpireAsync()
    {
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(5));
        await using HasanaDbContext db = _workspace.OpenDatabase();
        for (int tries = 0; await db.DateChanges.AnyAsync(Ct); tries++)
        {
            Assert.True(tries < 400, "The expiry job did not run");
            _workspace.Server.Clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(TimeSpan.FromMilliseconds(25), TimeProvider.System, Ct);
        }
    }

    private readonly record struct DueMove(TestWorkspace.Member Mover, long TaskId, DateOnly Due, bool IsHeld = false);
}
