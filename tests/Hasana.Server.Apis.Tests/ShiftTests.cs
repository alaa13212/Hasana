using Hasana.Application.Activity;
using Hasana.Application.Deletion;
using Hasana.Application.Filtering;
using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using ModelContextProtocol.Client;
using Hasana.Domain.Visibility;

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
        _workspace = await TestWorkspace.StartAloneAsync(postgres, ServerKind.WebAndWorkers);
        (Team art, Team engineering, Person mona, Person huda, Person lina, Person omar) = await _workspace.SeedAsync(seed =>
        {
            Team artTeam = seed.Team("Art");
            Team engineeringTeam = seed.Team("Engineering");
            return (
                artTeam,
                engineeringTeam,
                seed.Person("Mona Al-Saud", (artTeam, TeamRole.Lead)),
                seed.Person("Huda Nasser", (artTeam, TeamRole.Member)),
                seed.Person("Lina Haddad", (engineeringTeam, TeamRole.Lead)),
                seed.Person("Omar Salem", (engineeringTeam, TeamRole.Member)));
        });
        _art = art.Id;
        _engineering = engineering.Id;
        _mona = _workspace.MemberFor(mona);
        _huda = _workspace.MemberFor(huda);
        _lina = _workspace.MemberFor(lina);
        _omar = _workspace.MemberFor(omar);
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
        Assert.Equal((THURSDAY, NEXT_SUNDAY, WEDNESDAY, 0, 1), (detail.StartDate!.Value, detail.DueDate!.Value, detail.OriginalDueDate!.Value, detail.PushCount, detail.ShiftPushCount));
        Assert.Equal(NEXT_WEDNESDAY, (await _omar.Tasks.GetTaskAsync(colour, Ct)).DueDate);
        ActivityView push = Assert.Single(await ActivityAsync(_omar, ink), entry => entry.Kind == ActivityKind.DueDateShifted);
        Assert.Equal(("Sketch the hero", "Omar Salem", (long?)_sketch), (push.Reason, push.Actor.Name, push.ReasonTaskId));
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
    public async Task Every_shift_down_a_chain_names_the_task_moved_by_hand()
    {
        await SetModeAsync(_project, ShiftMode.MaintainBuffer);
        long ink = await EngineeringTaskAsync((_project, "Ink the hero"), (NEXT_SUNDAY, NEXT_MONDAY));
        long colour = await EngineeringTaskAsync((_project, "Colour the hero"), (null, NEXT_TUESDAY));
        await BlocksAsync((_sketch, ink));
        await BlocksAsync((ink, colour));

        await MoveDueAsync(new DueMove(_omar, _sketch, WEDNESDAY));

        foreach (long shifted in new[] { ink, colour })
        {
            ActivityView entry = Assert.Single(await ActivityAsync(_omar, shifted), entry => entry.Kind == ActivityKind.DueDateShifted);
            Assert.Equal(("Sketch the hero", (long?)_sketch), (entry.Reason, entry.ReasonTaskId));
        }
    }

    [Fact]
    public async Task A_task_moved_by_hand_the_reader_may_not_read_stays_unnamed_down_the_chain()
    {
        long legal = await _workspace.CreateTeamAsync("Legal");
        TestWorkspace.Member rana = await _workspace.AddPersonToAsync("Rana Aziz", (legal, TeamRole.Member));
        long plan = await ArtTaskAsync((await _mona.CreateProjectAsync("Surprise", (_art, ItemVisibility.Private)), "Plan the surprise"), MONDAY);
        long ink = await ArtTaskAsync((_project, "Ink the hero"), TUESDAY);
        long colour = await ArtTaskAsync((_project, "Colour the hero"), WEDNESDAY);
        await BlocksAsync((plan, ink), _mona);
        await BlocksAsync((ink, colour), _mona);

        DateChangeResult moved = await MoveDueAsync(new DueMove(_mona, plan, WEDNESDAY));

        Assert.Equal([ink, colour], moved.Shifted.Select(task => task.TaskId));
        Assert.Equal("Plan the surprise", Assert.Single(await ActivityAsync(_mona, colour), entry => entry.Kind == ActivityKind.DueDateShifted).Reason);
        ActivityView unnamed = Assert.Single(await ActivityAsync(rana, colour), entry => entry.Kind == ActivityKind.DueDateShifted);
        Assert.Equal((null, null), (unnamed.Reason, unnamed.ReasonTaskId));
    }

    [Fact]
    public async Task A_dependency_names_its_blocking_task_on_the_blocked_task_and_the_blocked_task_further_down()
    {
        long ink = await EngineeringTaskAsync((_project, "Ink the hero"), (null, MONDAY));
        long colour = await EngineeringTaskAsync((_project, "Colour the hero"), (null, TUESDAY));
        await BlocksAsync((ink, colour));
        await MoveDueAsync(new DueMove(_omar, _sketch, WEDNESDAY));

        DateChangeResult linked = await BlocksAsync((_sketch, ink));

        Assert.Equal([ink, colour], linked.Shifted.Select(task => task.TaskId));
        ActivityView byLink = Assert.Single(await ActivityAsync(_omar, ink), entry => entry.Kind == ActivityKind.DueDateShiftedByLink);
        Assert.Equal(("Sketch the hero", (long?)_sketch), (byLink.Reason, byLink.ReasonTaskId));
        ActivityView further = Assert.Single(await ActivityAsync(_omar, colour), entry => entry.Kind == ActivityKind.DueDateShifted);
        Assert.Equal(("Ink the hero", (long?)ink), (further.Reason, further.ReasonTaskId));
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
        long secret = await ArtTaskAsync((await _mona.CreateProjectAsync("Surprise", (_art, ItemVisibility.Private)), "Hide the easter egg"), WEDNESDAY);
        foreach (long dependent in new[] { closed, paused, others, secret })
            await BlocksAsync((_sketch, dependent), _mona);
        await _omar.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = closed, Status = WorkStatus.Done }, Ct);
        await _workspace.PauseAsync(paused);

        DateChangeResult moved = await MoveDueAsync(new DueMove(_omar, _sketch, WEDNESDAY));

        Assert.Empty(moved.Shifted);
        Assert.Equal(
            [((long?)null, (string?)null, ShiftKeptReason.NoRight), (closed, "Ink the hero", ShiftKeptReason.Closed), (paused, "Colour the hero", ShiftKeptReason.Paused), (others, "Letter the title", ShiftKeptReason.NoRight)],
            moved.Kept.Select(kept => (kept.TaskId, kept.Name, kept.Reason)).OrderBy(kept => kept.TaskId));
        Assert.Equal(WEDNESDAY, (await _mona.Tasks.GetTaskAsync(secret, Ct)).DueDate);
        Assert.Equal(WEDNESDAY, (await _mona.Tasks.GetTaskAsync(others, Ct)).DueDate);
    }

    [Fact]
    public async Task A_shift_tells_the_Requester_and_the_lead_once_it_passes_the_Requested_date()
    {
        long ink = await EngineeringTaskAsync((_project, "Ink the hero"), (TUESDAY, WEDNESDAY));
        await _mona.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = ink, Date = WEDNESDAY }, Ct);
        await BlocksAsync((_sketch, ink));
        int changed = await _workspace.ToldAsync(_mona, NoticeKind.DueDateChanged);
        int passed = await _workspace.ToldAsync(_lina, NoticeKind.DueDatePassedRequested);

        await MoveDueAsync(new DueMove(_omar, _sketch, WEDNESDAY));

        Assert.Equal(changed + 2, await _workspace.ToldAsync(_mona, NoticeKind.DueDateChanged));
        Assert.Equal(passed + 1, await _workspace.ToldAsync(_lina, NoticeKind.DueDatePassedRequested));
    }

    [Fact]
    public async Task A_blocking_task_the_reader_may_not_read_is_never_named_by_the_shift_it_made()
    {
        long legal = await _workspace.CreateTeamAsync("Legal");
        TestWorkspace.Member rana = await _workspace.AddPersonToAsync("Rana Aziz", (legal, TeamRole.Member));
        long plan = await ArtTaskAsync((await _mona.CreateProjectAsync("Surprise", (_art, ItemVisibility.Private)), "Plan the surprise"), MONDAY);
        long ink = await ArtTaskAsync((_project, "Ink the hero"), WEDNESDAY);
        await BlocksAsync((plan, ink), _mona);

        DateChangeResult moved = await MoveDueAsync(new DueMove(_mona, plan, WEDNESDAY));

        Assert.Equal(ink, Assert.Single(moved.Shifted).TaskId);
        Assert.Equal("Plan the surprise", Assert.Single(await ActivityAsync(_mona, ink), entry => entry.Kind == ActivityKind.DueDateShifted).Reason);
        ActivityView unnamed = Assert.Single(await ActivityAsync(rana, ink), entry => entry.Kind == ActivityKind.DueDateShifted);
        Assert.Equal((null, null), (unnamed.Reason, unnamed.ReasonTaskId));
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
        int told = await _workspace.ToldAsync(_mona, NoticeKind.DueDateChanged) + await _workspace.ToldAsync(_mona, NoticeKind.DueDateChangeUndone);

        DateChangeResult moved = await MoveDueAsync(new DueMove(_omar, _sketch, WEDNESDAY, IsHeld: true));
        await _omar.Dates.UndoDateChangeAsync(moved.UndoToken!.Value, Ct);

        TaskDetail inked = await _omar.Tasks.GetTaskAsync(ink, Ct);
        Assert.Equal((NEXT_SUNDAY, NEXT_MONDAY, NEXT_MONDAY, 0, 0), (inked.StartDate!.Value, inked.DueDate!.Value, inked.OriginalDueDate!.Value, inked.PushCount, inked.ShiftPushCount));
        Assert.Equal((NEXT_TUESDAY, 0), ((await _omar.Tasks.GetTaskAsync(colour, Ct)).DueDate!.Value, (await _omar.Tasks.GetTaskAsync(colour, Ct)).PushCount));
        Assert.Equal(MONDAY, (await _omar.Tasks.GetTaskAsync(_sketch, Ct)).DueDate);
        Assert.Equal(entries, (await ActivityAsync(_omar, colour)).Count);
        await _workspace.ExpireDateChangesAsync();
        Assert.Equal(told, await _workspace.ToldAsync(_mona, NoticeKind.DueDateChanged) + await _workspace.ToldAsync(_mona, NoticeKind.DueDateChangeUndone));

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
        int told = await _workspace.ToldAsync(_mona, NoticeKind.DueDateChanged);

        DateChangeResult moved = await MoveDueAsync(new DueMove(_omar, _sketch, WEDNESDAY, IsHeld: true));
        Assert.Equal(told, await _workspace.ToldAsync(_mona, NoticeKind.DueDateChanged));

        await _omar.Dates.CloseDateChangeAsync(moved.UndoToken!.Value, Ct);
        await _workspace.ExpireDateChangesAsync();

        Assert.Equal(told + 2, await _workspace.ToldAsync(_mona, NoticeKind.DueDateChanged));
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
        int told = await _workspace.ToldAsync(_mona, NoticeKind.DueDateChanged);
        await using McpClient agent = await _workspace.Server.Agents.OpenMcpAsync((await _workspace.Server.Agents.ConnectAsync(_omar.Browser)).AccessToken);

        DateChangeResult linked = await agent.ReadAsync<DateChangeResult>("change_dependencies",
            new { change = new { taskId = ink, add = new object[] { new { otherTaskId = _sketch }, new { otherTaskId = colour } } } });

        ShiftedTask linkShift = Assert.Single(linked.Shifted);
        Assert.Equal((ink, new DateMove(WEDNESDAY, THURSDAY), new DateMove(TUESDAY, WEDNESDAY)), (linkShift.TaskId, linkShift.Due, linkShift.Start));
        Assert.NotNull(linked.UndoToken);

        DateChangeResult moved = await agent.ReadAsync<DateChangeResult>("change_dates", new { dates = new { taskId = _sketch, due = new { date = "2026-12-16" } } });

        ShiftedTask shifted = Assert.Single(moved.Shifted);
        Assert.Equal((ink, new DateMove(THURSDAY, NEXT_SUNDAY)), (shifted.TaskId, shifted.Due));
        Assert.Equal(told + 3, await _workspace.ToldAsync(_mona, NoticeKind.DueDateChanged));

        await agent.CallOkAsync("undo_date_change", new { undoToken = moved.UndoToken });

        Assert.Equal((WEDNESDAY, THURSDAY), ((await _omar.Tasks.GetTaskAsync(ink, Ct)).StartDate!.Value, (await _omar.Tasks.GetTaskAsync(ink, Ct)).DueDate!.Value));
        Assert.Equal(2, await _workspace.ToldAsync(_mona, NoticeKind.DueDateChangeUndone));
    }

    [Fact]
    public async Task Maintain_buffer_lists_a_kept_dependent_only_when_it_now_overlaps()
    {
        await SetModeAsync(_project, ShiftMode.MaintainBuffer);
        long apart = await EngineeringTaskAsync((_project, "Ink the hero"), (NEXT_SUNDAY, NEXT_MONDAY));
        long overlapping = await EngineeringTaskAsync((_project, "Colour the hero"), (TUESDAY, WEDNESDAY));
        await BlocksAsync((_sketch, apart));
        await BlocksAsync((_sketch, overlapping));
        foreach (long dependent in new[] { apart, overlapping })
            await _omar.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = dependent, Status = WorkStatus.Done }, Ct);

        DateChangeResult moved = await MoveDueAsync(new DueMove(_omar, _sketch, WEDNESDAY));

        Assert.Empty(moved.Shifted);
        Assert.Equal(overlapping, Assert.Single(moved.Kept).TaskId);
    }

    [Fact]
    public async Task A_diamond_moves_its_last_task_once_after_both_paths_in_one_move()
    {
        long ink = await EngineeringTaskAsync((_project, "Ink the hero"), (TUESDAY, TUESDAY));
        long colour = await EngineeringTaskAsync((_project, "Colour the hero"), (TUESDAY, WEDNESDAY));
        long letter = await EngineeringTaskAsync((_project, "Letter the title"), (THURSDAY, THURSDAY));
        await BlocksAsync((_sketch, ink));
        await BlocksAsync((_sketch, colour));
        await BlocksAsync((ink, letter));
        await BlocksAsync((colour, letter));

        DateChangeResult moved = await MoveDueAsync(new DueMove(_omar, _sketch, WEDNESDAY));

        Assert.Equal([ink, colour, letter], moved.Shifted.Select(task => task.TaskId).Order());
        ShiftedTask lettered = Assert.Single(moved.Shifted, task => task.TaskId == letter);
        Assert.Equal((new DateMove(THURSDAY, NEXT_MONDAY), new DateMove(THURSDAY, NEXT_MONDAY)), (lettered.Due, lettered.Start));
        Assert.Equal(1, (await _omar.Tasks.GetTaskAsync(letter, Ct)).ShiftPushCount);
    }

    [Fact]
    public async Task A_dependency_that_shifts_its_blocked_task_says_so_holds_the_notices_and_is_undone_by_its_own_token()
    {
        long ink = await EngineeringTaskAsync((_project, "Ink the hero"), (TUESDAY, WEDNESDAY));
        await MoveDueAsync(new DueMove(_omar, _sketch, WEDNESDAY));
        int told = await _workspace.ToldAsync(_mona, NoticeKind.DueDateChanged);

        DateChangeResult linked = await _workspace.Server.Api<IDependencyService>(_omar.Browser).SetDependencyAsync(
            new DependencyForm { TaskId = ink, OtherTaskId = _sketch, Direction = DependencyDirection.BlockedBy, IsNoticeHeld = true }, Ct);

        Assert.Equal((ink, new DateMove(WEDNESDAY, NEXT_SUNDAY)), (Assert.Single(linked.Shifted).TaskId, linked.Shifted[0].Due));
        ActivityView shift = Assert.Single(await ActivityAsync(_omar, ink), entry => entry.Kind == ActivityKind.DueDateShiftedByLink);
        Assert.Equal(("Sketch the hero", (long?)_sketch), (shift.Reason, shift.ReasonTaskId));
        Assert.Equal(told, await _workspace.ToldAsync(_mona, NoticeKind.DueDateChanged));

        await _omar.Dates.UndoDateChangeAsync(linked.UndoToken!.Value, Ct);

        TaskDetail undone = await _omar.Tasks.GetTaskAsync(ink, Ct);
        Assert.Equal((TUESDAY, WEDNESDAY, 0), (undone.StartDate!.Value, undone.DueDate!.Value, undone.PushCount));
        Assert.Equal(_sketch, Assert.Single(undone.Dependencies.BlockingTasks).TaskId);
        Assert.DoesNotContain(await ActivityAsync(_omar, ink), entry => entry.Kind == ActivityKind.DueDateShiftedByLink);
    }

    [Fact]
    public async Task Held_notices_of_a_dependencys_shifts_go_out_when_the_message_closes()
    {
        long ink = await EngineeringTaskAsync((_project, "Ink the hero"), (MONDAY, MONDAY));
        int told = await _workspace.ToldAsync(_mona, NoticeKind.DueDateChanged);

        DateChangeResult linked = await _workspace.Server.Api<IDependencyService>(_omar.Browser).SetDependencyAsync(
            new DependencyForm { TaskId = ink, OtherTaskId = _sketch, Direction = DependencyDirection.BlockedBy, IsNoticeHeld = true }, Ct);
        Assert.Equal(told, await _workspace.ToldAsync(_mona, NoticeKind.DueDateChanged));

        await _omar.Dates.CloseDateChangeAsync(linked.UndoToken!.Value, Ct);
        await _workspace.ExpireDateChangesAsync();

        Assert.Equal(told + 1, await _workspace.ToldAsync(_mona, NoticeKind.DueDateChanged));
    }

    [Fact]
    public async Task A_dependency_that_only_meets_kept_tasks_answers_them_without_an_undo_token()
    {
        long ink = await EngineeringTaskAsync((_project, "Ink the hero"), (MONDAY, MONDAY));
        await _omar.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = ink, Status = WorkStatus.Done }, Ct);

        DateChangeResult linked = await _workspace.Server.Api<IDependencyService>(_omar.Browser).SetDependencyAsync(
            new DependencyForm { TaskId = ink, OtherTaskId = _sketch, Direction = DependencyDirection.BlockedBy, IsNoticeHeld = true }, Ct);

        Assert.Empty(linked.Shifted);
        Assert.Equal((ink, ShiftKeptReason.Closed), (Assert.Single(linked.Kept).TaskId, linked.Kept[0].Reason));
        Assert.Null(linked.UndoToken);
    }

    [Fact]
    public async Task Undo_is_refused_once_a_shifted_dependent_closed_or_the_mover_may_no_longer_change_it()
    {
        long ink = await EngineeringTaskAsync((_project, "Ink the hero"), (TUESDAY, WEDNESDAY));
        await BlocksAsync((_sketch, ink));
        DateChangeResult first = await MoveDueAsync(new DueMove(_omar, _sketch, WEDNESDAY));
        await _omar.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = ink, Status = WorkStatus.Done }, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.ClosedTaskDatesNotChanged, () => _omar.Dates.UndoDateChangeAsync(first.UndoToken!.Value, Ct));

        await _omar.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = ink, Status = WorkStatus.ToDo }, Ct);
        DateChangeResult second = await MoveDueAsync(new DueMove(_omar, _sketch, THURSDAY));
        await _lina.AssignAsync(ink, _lina.Id);

        await TestWorkspace.AssertRefusedAsync(Refusal.DueDateNotAllowed, () => _omar.Dates.UndoDateChangeAsync(second.UndoToken!.Value, Ct));
        Assert.Equal(THURSDAY, (await _omar.Tasks.GetTaskAsync(_sketch, Ct)).DueDate);
    }

    [Fact]
    public async Task Reassigning_with_a_later_Due_date_shifts_the_dependents()
    {
        long ink = await EngineeringTaskAsync((_project, "Ink the hero"), (TUESDAY, WEDNESDAY));
        await BlocksAsync((_sketch, ink));

        await _lina.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = _sketch, PersonId = _lina.Id, DueDate = WEDNESDAY }, Ct);

        TaskDetail detail = await _omar.Tasks.GetTaskAsync(ink, Ct);
        Assert.Equal((THURSDAY, NEXT_SUNDAY, 1), (detail.StartDate!.Value, detail.DueDate!.Value, detail.ShiftPushCount));
        Assert.Equal("Lina Haddad", Assert.Single(await ActivityAsync(_omar, ink), entry => entry.Kind == ActivityKind.DueDateShifted).Actor.Name);
    }

    [Fact]
    public async Task A_move_that_would_follow_more_dependencies_in_a_row_than_a_shift_reaches_is_refused()
    {
        await _workspace.AddLongChainAsync(_sketch, (_mona, _project));

        await TestWorkspace.AssertRefusedAsync(Refusal.TooManyDependentsToShift, () => MoveDueAsync(new DueMove(_omar, _sketch, WEDNESDAY)));

        Assert.Equal(MONDAY, (await _omar.Tasks.GetTaskAsync(_sketch, Ct)).DueDate);
        await _omar.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(_sketch, NEXT_SUNDAY.AddDays(-14)), Ct);
        Assert.Equal(NEXT_SUNDAY.AddDays(-14), (await _omar.Tasks.GetTaskAsync(_sketch, Ct)).DueDate);
    }

    [Fact]
    public async Task A_task_with_more_dependents_than_a_shift_reaches_is_unknown_to_whoever_may_not_read_it()
    {
        long secretProject = await _mona.CreateProjectAsync("Reorganisation", (_art, ItemVisibility.Private));
        long secret = await _mona.QuickAddAsync(secretProject, "Merge teams");
        await _workspace.AddLongChainAsync(secret, (_mona, secretProject));

        foreach (long unread in new[] { secret, TestWorkspace.UNKNOWN_ID })
        {
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => BlocksAsync((unread, _sketch)));
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => BlocksAsync((_sketch, unread)));
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _omar.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = unread, PersonId = _omar.Id, StartDate = MONDAY }, Ct));
        }
    }

    [Fact]
    public async Task A_dependent_added_while_a_move_waits_for_its_dependents_is_shifted_too()
    {
        long ink = await EngineeringTaskAsync((_project, "Ink the hero"), (TUESDAY, WEDNESDAY));
        long colour = await EngineeringTaskAsync((_project, "Colour the hero"), (WEDNESDAY, THURSDAY));
        await BlocksAsync((_sketch, ink));
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await using IDbContextTransaction stall = await db.Database.BeginTransactionAsync(Ct);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM tasks WHERE id = {ink} FOR NO KEY UPDATE", Ct);

        Task<DateChangeResult> move = MoveDueAsync(new DueMove(_omar, _sketch, WEDNESDAY));
        await _workspace.WaitForBlockedAsync(1);
        db.Dependencies.Add(new Dependency { BlockingTaskId = ink, BlockedTaskId = colour, Type = DependencyType.FinishToStart });
        await db.SaveChangesAsync(Ct);
        await stall.CommitAsync(Ct);

        Assert.Equal([ink, colour], (await move).Shifted.Select(task => task.TaskId));
        TaskDetail coloured = await _omar.Tasks.GetTaskAsync(colour, Ct);
        Assert.Equal((NEXT_MONDAY, NEXT_TUESDAY), (coloured.StartDate!.Value, coloured.DueDate!.Value));
    }

    [Fact]
    public async Task An_undo_that_waits_behind_another_shift_onto_a_task_it_shifted_is_refused_whole()
    {
        long outline = await EngineeringTaskAsync((_project, "Outline the hero"), (null, MONDAY));
        long ink = await EngineeringTaskAsync((_project, "Ink the hero"), (TUESDAY, WEDNESDAY));
        await BlocksAsync((_sketch, ink));
        await BlocksAsync((outline, ink));
        DateChangeResult moved = await MoveDueAsync(new DueMove(_omar, _sketch, WEDNESDAY));
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await using IDbContextTransaction stall = await db.Database.BeginTransactionAsync(Ct);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM tasks WHERE id = {ink} FOR NO KEY UPDATE", Ct);

        Task<DateChangeResult> shift = MoveDueAsync(new DueMove(_lina, outline, NEXT_SUNDAY));
        await _workspace.WaitForBlockedAsync(1);
        Task undo = _omar.Dates.UndoDateChangeAsync(moved.UndoToken!.Value, Ct);
        await _workspace.WaitForBlockedAsync(2);
        await stall.CommitAsync(Ct);

        Assert.Equal(ink, Assert.Single((await shift).Shifted).TaskId);
        await TestWorkspace.AssertRefusedAsync(Refusal.UndoDatesChangedSince, () => undo);
        Assert.Equal(WEDNESDAY, (await _omar.Tasks.GetTaskAsync(_sketch, Ct)).DueDate);
        Assert.Equal(NEXT_TUESDAY, (await _omar.Tasks.GetTaskAsync(ink, Ct)).DueDate);
    }

    [Fact]
    public async Task Shift_pushes_count_and_filter_apart_from_pushes_people_made()
    {
        long ink = await EngineeringTaskAsync((_project, "Ink the hero"), (TUESDAY, WEDNESDAY));
        await BlocksAsync((_sketch, ink));

        await MoveDueAsync(new DueMove(_omar, _sketch, WEDNESDAY));

        TaskDetail sketched = await _omar.Tasks.GetTaskAsync(_sketch, Ct);
        TaskDetail inked = await _omar.Tasks.GetTaskAsync(ink, Ct);
        Assert.Equal((1, 0, 0, 1), (sketched.PushCount, sketched.ShiftPushCount, inked.PushCount, inked.ShiftPushCount));
        Assert.Equal([_sketch], await FindAsync(_omar, new FilterCondition { Field = FilterField.PushCount, Operator = FilterOperator.AtLeast, Values = ["1"] }));
        Assert.Equal([ink], await FindAsync(_omar, new FilterCondition { Field = FilterField.ShiftPushCount, Operator = FilterOperator.AtLeast, Values = ["1"] }));
        Assert.Equal([_sketch], await FindAsync(_omar, new FilterCondition { Field = FilterField.ShiftPushCount, Operator = FilterOperator.Is, Values = ["0"] }));
    }

    [Fact]
    public async Task A_move_under_None_tells_the_dependents_assignee_in_Activity_once_per_change_and_nobody_else()
    {
        long idea = await ArtTaskAsync((await _mona.CreateBacklogAsync("Ideas", _art), "Try a darker palette"), WEDNESDAY);
        await BlocksAsync((_sketch, idea), _mona);

        DateChangeResult moved = await MoveDueAsync(new DueMove(_omar, _sketch, WEDNESDAY));

        Assert.Equal((idea, ShiftKeptReason.ShiftModeNone), (Assert.Single(moved.Kept).TaskId, moved.Kept[0].Reason));
        InboxItemView told = Assert.Single(await _workspace.Server.Api<IInboxService>(_huda.Browser).GetItemsAsync(InboxQueue.Activity, Ct), item => item.Kind == NoticeKind.LeftInConflict);
        Assert.Equal((idea, "Omar Salem"), (told.TaskId!.Value, told.Actor.Name));

        await MoveDueAsync(new DueMove(_omar, _sketch, NEXT_MONDAY));
        await MoveDueAsync(new DueMove(_omar, _sketch, TUESDAY));

        Assert.Equal(2, await _workspace.ToldAsync(_huda, NoticeKind.LeftInConflict));
        foreach (TestWorkspace.Member other in new[] { _mona, _lina, _omar })
            Assert.Equal(0, await _workspace.ToldAsync(other, NoticeKind.LeftInConflict));
    }

    [Fact]
    public async Task A_kept_dependent_tells_its_assignee_unless_it_is_closed_waits_in_an_Intake_or_is_the_movers_own()
    {
        long backlog = await _mona.CreateBacklogAsync("Ideas", _art);
        long closed = await ArtTaskAsync((_project, "Ink the hero"), WEDNESDAY);
        long paused = await ArtTaskAsync((_project, "Colour the hero"), WEDNESDAY);
        long others = await ArtTaskAsync((_project, "Letter the title"), WEDNESDAY);
        long waiting = await ArtTaskAsync((_project, "Frame the page"), WEDNESDAY);
        long own = await EngineeringTaskAsync((backlog, "Try a darker palette"), (null, WEDNESDAY));
        foreach (long dependent in new[] { closed, paused, others, waiting, own })
            await BlocksAsync((_sketch, dependent), _mona);
        await _huda.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = closed, Status = WorkStatus.Done }, Ct);
        await _workspace.PauseAsync(paused);
        await _mona.AssignTeamAsync(waiting, _engineering);

        DateChangeResult moved = await MoveDueAsync(new DueMove(_omar, _sketch, WEDNESDAY));

        Assert.Equal(5, moved.Kept.Count);
        Assert.Equal(new[] { paused, others }.Order(), (await _workspace.Server.Api<IInboxService>(_huda.Browser).GetItemsAsync(InboxQueue.Activity, Ct))
            .Where(item => item.Kind == NoticeKind.LeftInConflict).Select(item => item.TaskId!.Value).Order());
        foreach (TestWorkspace.Member other in new[] { _mona, _lina, _omar })
            Assert.Equal(0, await _workspace.ToldAsync(other, NoticeKind.LeftInConflict));
    }

    [Fact]
    public async Task A_held_move_tells_of_its_conflicts_once_its_message_closes_or_ends_and_an_undone_one_never()
    {
        long idea = await ArtTaskAsync((await _mona.CreateBacklogAsync("Ideas", _art), "Try a darker palette"), WEDNESDAY);
        await BlocksAsync((_sketch, idea), _mona);

        DateChangeResult undone = await MoveDueAsync(new DueMove(_omar, _sketch, WEDNESDAY, IsHeld: true));
        Assert.Equal(0, await _workspace.ToldAsync(_huda, NoticeKind.LeftInConflict));
        await _omar.Dates.UndoDateChangeAsync(undone.UndoToken!.Value, Ct);
        await _workspace.ExpireDateChangesAsync();
        Assert.Equal(0, await _workspace.ToldAsync(_huda, NoticeKind.LeftInConflict));

        DateChangeResult closed = await MoveDueAsync(new DueMove(_omar, _sketch, WEDNESDAY, IsHeld: true));
        await _omar.Dates.CloseDateChangeAsync(closed.UndoToken!.Value, Ct);
        Assert.Equal(1, await _workspace.ToldAsync(_huda, NoticeKind.LeftInConflict));
        await _workspace.ExpireDateChangesAsync();
        Assert.Equal(1, await _workspace.ToldAsync(_huda, NoticeKind.LeftInConflict));

        await MoveDueAsync(new DueMove(_omar, _sketch, NEXT_MONDAY, IsHeld: true));
        await _workspace.ExpireDateChangesAsync();
        Assert.Equal(2, await _workspace.ToldAsync(_huda, NoticeKind.LeftInConflict));
    }

    [Fact]
    public async Task A_held_conflict_notice_goes_out_only_while_its_task_is_still_in_conflict()
    {
        long idea = await ArtTaskAsync((await _mona.CreateBacklogAsync("Ideas", _art), "Try a darker palette"), WEDNESDAY);
        await BlocksAsync((_sketch, idea), _mona);

        DateChangeResult closed = await MoveDueAsync(new DueMove(_omar, _sketch, WEDNESDAY, IsHeld: true));
        await _mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(idea, NEXT_MONDAY), Ct);
        await _omar.Dates.CloseDateChangeAsync(closed.UndoToken!.Value, Ct);
        Assert.Equal(0, await _workspace.ToldAsync(_huda, NoticeKind.LeftInConflict));

        await MoveDueAsync(new DueMove(_omar, _sketch, NEXT_MONDAY, IsHeld: true));
        await _huda.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = idea, Status = WorkStatus.Done }, Ct);
        await _workspace.ExpireDateChangesAsync();
        Assert.Equal(0, await _workspace.ToldAsync(_huda, NoticeKind.LeftInConflict));
    }

    [Fact]
    public async Task A_held_move_with_shifts_tells_of_its_conflicts_once_for_the_whole_move()
    {
        long ink = await EngineeringTaskAsync((_project, "Ink the hero"), (TUESDAY, WEDNESDAY));
        long idea = await ArtTaskAsync((await _mona.CreateBacklogAsync("Ideas", _art), "Try a darker palette"), WEDNESDAY);
        await BlocksAsync((_sketch, ink));
        await BlocksAsync((_sketch, idea), _mona);

        DateChangeResult moved = await MoveDueAsync(new DueMove(_omar, _sketch, WEDNESDAY, IsHeld: true));
        Assert.Equal((ink, idea), (Assert.Single(moved.Shifted).TaskId, Assert.Single(moved.Kept).TaskId!.Value));
        Assert.Equal(0, await _workspace.ToldAsync(_huda, NoticeKind.LeftInConflict));

        await _workspace.ExpireDateChangesAsync();
        Assert.Equal(1, await _workspace.ToldAsync(_huda, NoticeKind.LeftInConflict));
    }

    [Fact]
    public async Task A_task_someone_else_moves_earlier_than_its_blocking_task_allows_tells_its_assignee_and_never_the_mover()
    {
        long ink = await ArtTaskAsync((_project, "Ink the hero"), NEXT_MONDAY);
        await BlocksAsync((_sketch, ink), _mona);

        await MoveDueAsync(new DueMove(_huda, ink, MONDAY));
        Assert.Equal(0, await _workspace.ToldAsync(_huda, NoticeKind.LeftInConflict));

        await MoveDueAsync(new DueMove(_huda, ink, THURSDAY));
        DateChangeResult held = await MoveDueAsync(new DueMove(_mona, ink, MONDAY, IsHeld: true));
        Assert.Equal(0, await _workspace.ToldAsync(_huda, NoticeKind.LeftInConflict));
        await _mona.Dates.CloseDateChangeAsync(held.UndoToken!.Value, Ct);

        InboxItemView told = Assert.Single(await _workspace.Server.Api<IInboxService>(_huda.Browser).GetItemsAsync(InboxQueue.Activity, Ct), item => item.Kind == NoticeKind.LeftInConflict);
        Assert.Equal((ink, "Mona Al-Saud"), (told.TaskId!.Value, told.Actor.Name));
        await MoveDueAsync(new DueMove(_mona, ink, TUESDAY));
        Assert.Equal(1, await _workspace.ToldAsync(_huda, NoticeKind.LeftInConflict));
        foreach (TestWorkspace.Member other in new[] { _mona, _lina, _omar })
            Assert.Equal(0, await _workspace.ToldAsync(other, NoticeKind.LeftInConflict));
    }

    [Fact]
    public async Task A_dependency_tells_of_the_conflicts_its_shifts_leave_and_its_own_blocked_task_once_saying_whether_it_is_in_conflict()
    {
        long backlog = await _mona.CreateBacklogAsync("Ideas", _art);
        long ink = await EngineeringTaskAsync((_project, "Ink the hero"), (TUESDAY, WEDNESDAY));
        long idea = await ArtTaskAsync((backlog, "Try a darker palette"), THURSDAY);
        long poster = await ArtTaskAsync((backlog, "Print the poster"), MONDAY);
        long frame = await ArtTaskAsync((backlog, "Frame the page"), NEXT_MONDAY);
        await BlocksAsync((ink, idea), _mona);
        await MoveDueAsync(new DueMove(_omar, _sketch, WEDNESDAY));

        DateChangeResult linked = await _workspace.Server.Api<IDependencyService>(_omar.Browser).SetDependencyAsync(
            new DependencyForm { TaskId = ink, OtherTaskId = _sketch, Direction = DependencyDirection.BlockedBy, IsNoticeHeld = true }, Ct);
        Assert.Equal((ink, idea), (Assert.Single(linked.Shifted).TaskId, Assert.Single(linked.Kept).TaskId!.Value));
        Assert.Equal(0, await _workspace.ToldAsync(_huda, NoticeKind.LeftInConflict));
        await _omar.Dates.CloseDateChangeAsync(linked.UndoToken!.Value, Ct);
        Assert.Equal(1, await _workspace.ToldAsync(_huda, NoticeKind.LeftInConflict));

        DateChangeResult blocked = await BlocksAsync((_sketch, poster));
        await BlocksAsync((_sketch, frame));

        Assert.Equal(poster, Assert.Single(blocked.Kept).TaskId);
        Assert.Equal(1, await _workspace.ToldAsync(_huda, NoticeKind.LeftInConflict));
        IReadOnlyList<InboxItemView> told = await _workspace.Server.Api<IInboxService>(_huda.Browser).GetItemsAsync(InboxQueue.Activity, Ct);
        Assert.Equal([NoticeKind.BlockingTaskAddedInConflict], told.Where(item => item.TaskId == poster).Select(item => item.Kind));
        Assert.Equal([NoticeKind.BlockingTaskAdded], told.Where(item => item.TaskId == frame).Select(item => item.Kind));
    }

    [Fact]
    public async Task A_project_names_the_open_tasks_whose_dates_break_a_dependency_of_any_type_on_an_open_task_when_asked()
    {
        await SetModeAsync(_project, ShiftMode.None);
        Dictionary<(DependencyType Type, DateOnly Due), long> blocked = new();
        foreach (DependencyType type in Enum.GetValues<DependencyType>())
        {
            foreach (DateOnly due in new[] { MONDAY.AddDays(-1), MONDAY, TUESDAY })
            {
                blocked[(type, due)] = await ArtTaskAsync((_project, $"{type} {due}"), due);
                await _workspace.Server.Api<IDependencyService>(_mona.Browser).SetDependencyAsync(
                    new DependencyForm { TaskId = blocked[(type, due)], OtherTaskId = _sketch, Direction = DependencyDirection.BlockedBy, Type = type }, Ct);
            }
        }

        long closed = await ArtTaskAsync((_project, "Ink the hero"), MONDAY);
        long undated = await _mona.QuickAddAsync(_project, "Frame the page");
        long unassigned = await _mona.QuickAddAsync(_project, "Letter the title");
        await MoveDueAsync(new DueMove(_mona, unassigned, MONDAY));
        foreach (long task in new[] { closed, undated, unassigned })
            await BlocksAsync((_sketch, task), _mona);
        long done = await ArtTaskAsync((_project, "Choose the font"), WEDNESDAY);
        await BlocksAsync((done, blocked[(DependencyType.StartToStart, TUESDAY)]), _mona);
        await _huda.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = done, Status = WorkStatus.Done }, Ct);
        await _huda.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = closed, Status = WorkStatus.Done }, Ct);

        long[] broken = [.. blocked.Where(task => task.Key.Due < MONDAY || task.Key == (DependencyType.FinishToStart, MONDAY)).Select(task => task.Value), unassigned];
        Assert.Equal(broken.Order(), await InConflictAsync(_omar, _project));
        Assert.Empty((await _omar.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _project }, Ct)).Dependencies.FindTaskIdsInConflict());
    }

    [Fact]
    public async Task A_task_is_named_in_conflict_only_to_a_reader_of_its_blocking_task_and_under_a_filter_that_shows_it()
    {
        long secret = await _mona.CreateProjectAsync("Secret", (_art, ItemVisibility.Private));
        await SetModeAsync(_project, ShiftMode.None);
        long ink = await ArtTaskAsync((_project, "Ink the hero"), MONDAY);
        await BlocksAsync((await ArtTaskAsync((secret, "Contract"), TUESDAY), ink), _mona);

        Assert.Empty(await InConflictAsync(_omar, _project));
        Assert.Equal([ink], await InConflictAsync(_mona, _project));
        FilterGroup late = new() { Conditions = [new FilterCondition { Field = FilterField.Late, Operator = FilterOperator.Is }] };
        Assert.Empty((await _mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _project, Where = late, ShouldReadDependencies = true }, Ct)).Dependencies.FindTaskIdsInConflict());
    }

    [Fact]
    public async Task A_new_dependency_and_a_blocking_task_moved_in_another_project_reach_a_reader_of_the_blocked_tasks_project()
    {
        long backlog = await _mona.CreateBacklogAsync("Ideas", _art);
        long idea = await ArtTaskAsync((backlog, "Try a darker palette"), WEDNESDAY);
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_huda.Browser).WatchAsync(new LiveItem(LiveItemKind.Project, backlog), signal.SignalAsync);

        await BlocksAsync((_sketch, idea), _mona);
        await signal.WaitAsync();
        await signal.DrainAsync();
        await MoveDueAsync(new DueMove(_omar, _sketch, THURSDAY));
        await signal.WaitAsync();

        Assert.Equal([idea], await InConflictAsync(_huda, backlog));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Deleting_a_blocking_task_or_merging_it_into_one_that_blocks_the_same_task_reaches_a_reader_of_the_blocked_tasks_project(bool isMerged)
    {
        long backlog = await _mona.CreateBacklogAsync("Ideas", _art);
        long idea = await ArtTaskAsync((backlog, "Try a darker palette"), MONDAY);
        long darker = await _mona.QuickAddAsync(_project, "Darken the palette");
        await MoveDueAsync(new DueMove(_mona, darker, TUESDAY));
        await _mona.AssignTeamAsync(darker, _engineering);
        await BlocksAsync((darker, idea), _mona);
        await _workspace.Server.Api<IDependencyService>(_mona.Browser).SetDependencyAsync(
            new DependencyForm { TaskId = idea, OtherTaskId = _sketch, Direction = DependencyDirection.BlockedBy, Type = DependencyType.StartToStart }, Ct);
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_huda.Browser).WatchAsync(new LiveItem(LiveItemKind.Project, backlog), signal.SignalAsync);
        await signal.DrainAsync();
        Assert.Equal([idea], await InConflictAsync(_huda, backlog));

        if (isMerged)
            await _workspace.Server.Api<IIntakeService>(_lina.Browser).MergeAsync(new MergeDuplicateForm { TaskId = darker, OriginalId = _sketch }, Ct);
        else
            await _workspace.Server.Api<IDeletionService>(_mona.Browser).DeleteTaskAsync(darker, Ct);

        await signal.WaitAsync();
        Assert.Empty(await InConflictAsync(_huda, backlog));
    }

    [Fact]
    public async Task A_projects_lines_name_each_dependency_between_dated_tasks_the_reader_may_read_with_whether_the_dates_break_it()
    {
        await SetModeAsync(_project, ShiftMode.None);
        long ink = await ArtTaskAsync((_project, "Ink the hero"), MONDAY);
        long colour = await ArtTaskAsync((_project, "Colour the hero"), TUESDAY);
        long undated = await _mona.QuickAddAsync(_project, "Frame the page");
        long secret = await ArtTaskAsync((await _mona.CreateProjectAsync("Secret", (_art, ItemVisibility.Private)), "Contract"), THURSDAY);
        foreach ((long, long) link in new[] { (_sketch, ink), (_sketch, undated), (secret, colour) })
            await BlocksAsync(link, _mona);
        await _workspace.Server.Api<IDependencyService>(_mona.Browser).SetDependencyAsync(
            new DependencyForm { TaskId = colour, OtherTaskId = _sketch, Direction = DependencyDirection.BlockedBy, Type = DependencyType.FinishToFinish }, Ct);

        DependencyLine[] known = [new(_sketch, ink, DependencyType.FinishToStart, true), new(_sketch, colour, DependencyType.FinishToFinish, false)];
        ProjectDependencies seen = await DependenciesAsync(_omar, _project);
        Assert.Equal(known, seen.Lines);
        Assert.Empty(seen.OutsideTasks);
        Assert.Equal([colour], seen.TaskIdsWaitingOnPrivate);
        ProjectDependencies whole = await DependenciesAsync(_mona, _project);
        Assert.Equal([.. known, new DependencyLine(secret, colour, DependencyType.FinishToStart, true)], whole.Lines);
        Assert.Equal(secret, Assert.Single(whole.OutsideTasks).Id);
        Assert.Empty(whole.TaskIdsWaitingOnPrivate);

        await _huda.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = secret, Status = WorkStatus.Done }, Ct);
        await _omar.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _sketch, Status = WorkStatus.Done }, Ct);

        seen = await DependenciesAsync(_omar, _project);
        Assert.Equal(known.Select(line => line with { IsInConflict = false }), seen.Lines);
        Assert.Empty(seen.TaskIdsWaitingOnPrivate);
    }

    [Fact]
    public async Task A_projects_outside_tasks_are_the_dated_ones_in_no_list_of_it_that_block_a_dated_one_it_shows()
    {
        long backlog = await _mona.CreateBacklogAsync("Ideas", _art);
        long late = await ArtTaskAsync((backlog, "Print the poster"), THURSDAY);
        long early = await ArtTaskAsync((backlog, "Try a darker palette"), MONDAY);
        long undated = await _mona.QuickAddAsync(backlog, "Someday");
        long waiting = await ArtTaskAsync((backlog, "Frame the page"), NEXT_MONDAY);
        long listed = await ArtTaskAsync((backlog, "Choose the font"), MONDAY);
        await _workspace.Server.Api<ITaskHomeService>(_mona.Browser).AddHomeAsync(new AddHomeForm { TaskId = listed, ProjectId = _project }, Ct);
        long subtask = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _sketch, Name = "Pose" }, Ct);
        await MoveDueAsync(new DueMove(_mona, subtask, MONDAY));
        long ink = await ArtTaskAsync((_project, "Ink the hero"), NEXT_MONDAY);
        foreach ((long, long) link in new[] { (late, ink), (early, ink), (undated, ink), (listed, ink), (subtask, ink), (ink, waiting), (_sketch, late) })
            await BlocksAsync(link, _mona);

        ProjectDependencies seen = await DependenciesAsync(_omar, _project);
        Assert.Equal([early, late], seen.OutsideTasks.Select(task => task.Id));
        Assert.Contains(seen.Lines, line => (line.BlockingTaskId, line.BlockedTaskId) == (_sketch, late));
        Assert.DoesNotContain(seen.Lines, line => line.BlockedTaskId == waiting || line.BlockingTaskId == undated);

        await _huda.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = early, Status = WorkStatus.Done }, Ct);
        Assert.Equal([early, late], (await DependenciesAsync(_omar, _project)).OutsideTasks.Select(task => task.Id));
        Assert.Equal([late], (await DependenciesAsync(_omar, (_project, TaskFilter.Incomplete))).OutsideTasks.Select(task => task.Id));
    }

    [Fact]
    public async Task A_project_says_which_of_its_tasks_and_the_outside_ones_the_reader_may_change_and_so_link()
    {
        long idea = await ArtTaskAsync((await _mona.CreateBacklogAsync("Ideas", _art), "Try a darker palette"), MONDAY);
        long ink = await ArtTaskAsync((_project, "Ink the hero"), NEXT_MONDAY);
        await BlocksAsync((idea, ink), _mona);
        TestWorkspace.Member nora = await _workspace.AddPersonToAsync("Nora Aziz", (_engineering, TeamRole.Member));

        Assert.Equal(new[] { _sketch, idea, ink }.Order(), (await DependenciesAsync(_huda, _project)).ChangeableTaskIds.Order());
        ProjectDependencies omars = await DependenciesAsync(_omar, _project);
        Assert.Equal([_sketch], omars.ChangeableTaskIds);
        Assert.Equal((true, false), (omars.CanLink(ink, _sketch), omars.CanLink(ink, idea)));
        Assert.Empty((await DependenciesAsync(nora, _project)).ChangeableTaskIds);
    }

    [Fact]
    public async Task An_outside_task_renamed_or_linked_to_wait_on_a_projects_task_reaches_a_reader_of_that_project()
    {
        long idea = await ArtTaskAsync((await _mona.CreateBacklogAsync("Ideas", _art), "Try a darker palette"), MONDAY);
        long ink = await ArtTaskAsync((_project, "Ink the hero"), NEXT_MONDAY);
        await BlocksAsync((idea, ink), _mona);
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Project, _project), signal.SignalAsync);
        await signal.DrainAsync();

        await _mona.Tasks.RenameTaskAsync(new TaskRenameForm { TaskId = idea, Name = "Try a lighter palette" }, Ct);
        await signal.WaitAsync();
        Assert.Equal("Try a lighter palette", Assert.Single((await DependenciesAsync(_omar, _project)).OutsideTasks).Name);

        await signal.DrainAsync();
        await BlocksAsync((_sketch, idea), _mona);
        await signal.WaitAsync();
        Assert.Contains((await DependenciesAsync(_omar, _project)).Lines, line => line.BlockedTaskId == idea);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_outside_task_going_out_of_a_readers_sight_with_its_project_or_by_a_move_and_coming_back_reaches_that_reader_of_the_project_it_blocks(bool isMoved)
    {
        ITaskHomeService homes = _workspace.Server.Api<ITaskHomeService>(_mona.Browser);
        long ideas = await _mona.CreateBacklogAsync("Ideas", _art);
        long secret = await _mona.CreateProjectAsync("Secret", (_art, ItemVisibility.Private));
        long idea = await ArtTaskAsync((ideas, "Try a darker palette"), MONDAY);
        long ink = await ArtTaskAsync((_project, "Ink the hero"), NEXT_MONDAY);
        await BlocksAsync((idea, ink), _mona);
        if (isMoved)
            await homes.AddHomeAsync(new AddHomeForm { TaskId = idea, ProjectId = secret }, Ct);

        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Project, _project), signal.SignalAsync);
        await signal.DrainAsync();

        await (isMoved ? homes.RemoveHomeAsync(new RemoveHomeForm { TaskId = idea, ProjectId = ideas }, Ct) : ShowIdeasAsync(ItemVisibility.Private));
        await signal.WaitAsync();
        ProjectDependencies hidden = await DependenciesAsync(_omar, _project);
        Assert.Empty(hidden.OutsideTasks);
        Assert.Equal([ink], hidden.TaskIdsWaitingOnPrivate);

        await signal.DrainAsync();
        await (isMoved ? homes.AddHomeAsync(new AddHomeForm { TaskId = idea, ProjectId = ideas }, Ct) : ShowIdeasAsync(ItemVisibility.Public));
        await signal.WaitAsync();
        ProjectDependencies shown = await DependenciesAsync(_omar, _project);
        Assert.Equal(idea, Assert.Single(shown.OutsideTasks).Id);
        Assert.Empty(shown.TaskIdsWaitingOnPrivate);

        Task ShowIdeasAsync(ItemVisibility visibility) => _mona.Projects.SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = ideas, Visibility = visibility }, Ct);
    }

    [Fact]
    public async Task An_outside_task_names_the_project_whose_page_shows_it_to_the_reader_and_none_when_they_may_read_no_project_of_it()
    {
        ITaskHomeService homes = _workspace.Server.Api<ITaskHomeService>(_mona.Browser);
        long posters = await _mona.CreateBacklogAsync("Posters", _art);
        long ideas = await _mona.CreateBacklogAsync("Ideas", _art);
        long secret = await _mona.CreateProjectAsync("Secret", (_art, ItemVisibility.Private));
        long owned = await ArtTaskAsync((ideas, "Try a darker palette"), MONDAY);
        long shared = await ArtTaskAsync((secret, "Print the poster"), TUESDAY);
        long inIntake = await _mona.QuickAddAsync(secret, "Contract");
        await MoveDueAsync(new DueMove(_mona, inIntake, WEDNESDAY));
        await _mona.AssignTeamAsync(inIntake, _engineering);
        long ink = await ArtTaskAsync((_project, "Ink the hero"), NEXT_MONDAY);
        foreach (long blocking in new[] { owned, shared, inIntake })
            await BlocksAsync((blocking, ink), _mona);
        foreach (long listed in new[] { owned, shared })
            await homes.AddHomeAsync(new AddHomeForm { TaskId = listed, ProjectId = posters }, Ct);

        ProjectDependencies linas = await DependenciesAsync(_lina, _project);
        Assert.Equal([owned, shared, inIntake], linas.OutsideTasks.Select(task => task.Id));
        Assert.Equal([(owned, "Ideas"), (shared, "Posters")], NamesIn(linas));
        Assert.Equal([(owned, "Ideas"), (shared, "Secret"), (inIntake, "Secret")], NamesIn(await DependenciesAsync(_mona, _project)));

        static IEnumerable<(long, string)> NamesIn(ProjectDependencies seen) => seen.OutsideProjectNames.OrderBy(name => name.Key).Select(name => (name.Key, name.Value));
    }

    [Fact]
    public async Task A_hidden_project_of_an_outside_task_that_stays_readable_reaches_a_reader_of_the_project_it_blocks_with_the_name_they_may_read()
    {
        long ideas = await _mona.CreateBacklogAsync("Ideas", _art);
        long idea = await ArtTaskAsync((ideas, "Try a darker palette"), MONDAY);
        await _workspace.Server.Api<ITaskHomeService>(_mona.Browser).AddHomeAsync(new AddHomeForm { TaskId = idea, ProjectId = await _mona.CreateBacklogAsync("Posters", _art) }, Ct);
        await BlocksAsync((idea, await ArtTaskAsync((_project, "Ink the hero"), NEXT_MONDAY)), _mona);
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Project, _project), signal.SignalAsync);
        await signal.DrainAsync();

        Assert.Equal("Ideas", Assert.Single((await DependenciesAsync(_omar, _project)).OutsideProjectNames).Value);

        await _mona.Projects.SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = ideas, Visibility = ItemVisibility.Private }, Ct);
        await signal.WaitAsync();
        Assert.Equal("Posters", Assert.Single((await DependenciesAsync(_omar, _project)).OutsideProjectNames).Value);
    }

    [Fact]
    public async Task An_outside_task_asked_of_a_team_or_paused_with_no_new_status_reaches_a_reader_of_the_project_it_blocks()
    {
        long contract = await _mona.QuickAddAsync(await _mona.CreateProjectAsync("Secret", (_art, ItemVisibility.Private)), "Contract");
        await MoveDueAsync(new DueMove(_mona, contract, MONDAY));
        long ink = await ArtTaskAsync((_project, "Ink the hero"), NEXT_MONDAY);
        await BlocksAsync((contract, ink), _mona);
        Assert.Equal([ink], (await DependenciesAsync(_lina, _project)).TaskIdsWaitingOnPrivate);
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_lina.Browser).WatchAsync(new LiveItem(LiveItemKind.Project, _project), signal.SignalAsync);
        await signal.DrainAsync();

        await _mona.AssignTeamAsync(contract, _engineering);
        await signal.WaitAsync();
        TaskRow asked = Assert.Single((await DependenciesAsync(_lina, _project)).OutsideTasks);
        Assert.Equal((contract, false), (asked.Id, asked.IsPaused));

        long deliverable = await RequestDeclinedApprovalAsync(contract);
        TaskRow declined = Assert.Single((await DependenciesAsync(_lina, _project)).OutsideTasks);
        Assert.Equal((WorkStatus.InReview, false), (declined.Status, declined.IsPaused));
        await signal.DrainAsync();
        await _mona.Reviews.ChangeRequestAsync(new RequestApprovalForm { TaskId = contract, Deliverables = [new DeliverableForm { Id = deliverable, TeamId = _art }] }, Ct);
        await signal.WaitAsync();
        TaskRow paused = Assert.Single((await DependenciesAsync(_lina, _project)).OutsideTasks);
        Assert.Equal((WorkStatus.InReview, true), (paused.Status, paused.IsPaused));
    }

    [Fact]
    public async Task A_dependency_between_two_outside_tasks_added_retyped_or_removed_reaches_a_reader_of_the_project_both_block()
    {
        IDependencyService dependencies = _workspace.Server.Api<IDependencyService>(_mona.Browser);
        long idea = await ArtTaskAsync((await _mona.CreateBacklogAsync("Ideas", _art), "Try a darker palette"), MONDAY);
        long poster = await ArtTaskAsync((await _mona.CreateBacklogAsync("Posters", _art), "Print the poster"), WEDNESDAY);
        long ink = await ArtTaskAsync((_project, "Ink the hero"), NEXT_MONDAY);
        foreach (long blocking in new[] { idea, poster })
            await BlocksAsync((blocking, ink), _mona);

        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Project, _project), signal.SignalAsync);
        await signal.DrainAsync();
        foreach (DependencyType type in new[] { DependencyType.FinishToStart, DependencyType.StartToStart })
        {
            await dependencies.SetDependencyAsync(new DependencyForm { TaskId = idea, OtherTaskId = poster, Direction = DependencyDirection.Blocking, Type = type }, Ct);
            await signal.WaitAsync();
            Assert.Equal(type, Assert.Single((await DependenciesAsync(_omar, _project)).Lines, line => line.BlockedTaskId == poster).Type);
            await signal.DrainAsync();
        }

        await dependencies.RemoveDependencyAsync(new DependencyLinkForm { TaskId = idea, OtherTaskId = poster, Direction = DependencyDirection.Blocking }, Ct);
        await signal.WaitAsync();
        Assert.DoesNotContain((await DependenciesAsync(_omar, _project)).Lines, line => line.BlockedTaskId == poster);
    }

    [Fact]
    public async Task A_task_moved_earlier_than_a_closed_blocking_task_tells_nobody_of_a_conflict()
    {
        await SetModeAsync(_project, ShiftMode.None);
        long ink = await ArtTaskAsync((_project, "Ink the hero"), THURSDAY);
        await BlocksAsync((_sketch, ink), _mona);
        await _omar.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _sketch, Status = WorkStatus.Done }, Ct);

        await MoveDueAsync(new DueMove(_mona, ink, MONDAY));

        Assert.Equal(0, await _workspace.ToldAsync(_huda, NoticeKind.LeftInConflict));
        Assert.Empty(await InConflictAsync(_huda, _project));
    }

    /// <summary>What the project's tasks wait on, as the reader's Timeline draws it.</summary>
    private static Task<ProjectDependencies> DependenciesAsync(TestWorkspace.Member reader, long projectId) => DependenciesAsync(reader, (projectId, TaskFilter.All));

    private static async Task<ProjectDependencies> DependenciesAsync(TestWorkspace.Member reader, (long ProjectId, TaskFilter Filter) view) =>
        (await reader.Projects.GetProjectAsync(new ProjectQuery { ProjectId = view.ProjectId, Filter = view.Filter, ShouldReadDependencies = true }, Ct)).Dependencies;

    /// <summary>The ids of the project's tasks in conflict, of those the reader may read.</summary>
    private static async Task<IEnumerable<long>> InConflictAsync(TestWorkspace.Member reader, long projectId) => (await DependenciesAsync(reader, projectId)).FindTaskIdsInConflict().Order();

    private static Task<DateChangeResult> MoveDueAsync(DueMove move) =>
        move.Mover.Dates.ChangeDatesAsync(new ChangeDatesForm { TaskId = move.TaskId, Due = new DateUpdate(move.Due), IsNoticeHeld = move.IsHeld }, Ct);

    private Task SetModeAsync(long projectId, ShiftMode mode) => _mona.Projects.SetShiftModeAsync(new ShiftModeForm { ProjectId = projectId, ShiftMode = mode }, Ct);

    private Task<DateChangeResult> BlocksAsync((long Blocking, long Blocked) link, TestWorkspace.Member? by = null) =>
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

    /// <summary>Asks Huda to approve the task, has them decline, which leaves nobody to answer, and returns the deliverable.</summary>
    private async Task<long> RequestDeclinedApprovalAsync(long taskId)
    {
        await _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = taskId, Deliverables = [new DeliverableForm { ReviewerIds = [_huda.Id] }] }, Ct);
        long deliverable = Assert.Single((await _mona.Tasks.GetTaskAsync(taskId, Ct)).Review!.Deliverables).Id;
        await _huda.Reviews.DeclineAsync(new DeclineReviewForm { TaskId = taskId, DeliverableId = deliverable, Comment = "Away" }, Ct);
        return deliverable;
    }

    private async Task<long[]> FindAsync(TestWorkspace.Member member, FilterCondition condition) =>
        (await _workspace.Server.Api<ISearchService>(member.Browser).SearchAsync(new SearchForm { Where = new FilterGroup { Conditions = [condition] } }, Ct)).Tasks.Items.Select(task => task.Id).Order().ToArray();

    private Task<IReadOnlyList<ActivityView>> ActivityAsync(TestWorkspace.Member reader, long taskId) =>
        _workspace.Server.Api<ITaskActivityService>(reader.Browser).GetActivityAsync(taskId, Ct);

    private readonly record struct DueMove(TestWorkspace.Member Mover, long TaskId, DateOnly Due, bool IsHeld = false);
}
