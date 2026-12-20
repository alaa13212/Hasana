using Hasana.Application.Activity;
using Hasana.Application.Inbox;
using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Agents;
using Hasana.Domain.Inbox;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Hasana.Server.Apis.Tests;

public sealed class DateChangeTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateOnly REQUESTED = new(2026, 12, 18);
    private static readonly DateOnly START = new(2026, 12, 17);
    private static readonly DateOnly DUE = new(2026, 12, 18);
    private static readonly DateOnly LATER = new(2026, 12, 25);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _omar = null!;
    private long _project;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres, IsolatedServer.WebAndWorkers);
        long art = await _workspace.CreateTeamAsync("Art");
        long engineering = await _workspace.CreateTeamAsync("Engineering");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (engineering, TeamRole.Lead));
        _omar = await _workspace.AddPersonToAsync("Omar Salem", (engineering, TeamRole.Member));
        _project = await _mona.CreateProjectAsync("Spring release", art);
        _task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        await _mona.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = _task, Date = REQUESTED }, Ct);
        await _mona.AssignTeamAsync(_task, engineering);
        await _lina.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = _task, PersonId = _omar.Id, DueDate = DUE }, Ct);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_move_answers_what_changed_and_undo_erases_its_activity_dates_and_push()
    {
        await _omar.Dates.ChangeDatesAsync(ChangeDatesForm.ForStartDate(_task, START), Ct);
        int entries = (await ActivityAsync()).Count;

        DateChangeResult moved = await ChangeAsync(LATER);

        Assert.Equal((DUE, LATER, START, START), (moved.Due.From!.Value, moved.Due.To!.Value, moved.Start.From!.Value, moved.Start.To!.Value));
        Assert.Equal(_workspace.Server.Clock.GetUtcNow().AddMinutes(5), moved.UndoExpiresAt);
        Assert.Equal(1, (await DetailAsync()).ManualPushCount);

        await _omar.Dates.UndoDateChangeAsync(moved.UndoToken!.Value, Ct);

        TaskDetail detail = await DetailAsync();
        Assert.Equal((DUE, DUE, START, 0), (detail.DueDate!.Value, detail.OriginalDueDate!.Value, detail.StartDate!.Value, detail.ManualPushCount));
        Assert.Equal(entries, (await ActivityAsync()).Count);
        await TestWorkspace.AssertRefusedAsync(Refusal.DateUndoExpired, () => _omar.Dates.UndoDateChangeAsync(moved.UndoToken.Value, Ct));
    }

    [Fact]
    public async Task Undo_restores_the_Start_date_and_Repeat_that_clearing_the_Due_date_took()
    {
        await _omar.Dates.ChangeDatesAsync(ChangeDatesForm.ForStartDate(_task, START), Ct);
        await _omar.Tasks.ChangeRepeatAsync(new RepeatForm { TaskId = _task, Kind = RepeatKind.Weekly, Weekdays = [DayOfWeek.Friday] }, Ct);

        DateChangeResult cleared = await ChangeAsync(null);
        Assert.True(cleared.DidStopRepeat);
        await _omar.Dates.UndoDateChangeAsync(cleared.UndoToken!.Value, Ct);

        TaskDetail detail = await DetailAsync();
        Assert.Equal((DUE, START), (detail.DueDate!.Value, detail.StartDate!.Value));
        Assert.Equal(RepeatKind.Weekly, detail.Repeat!.Pattern.Kind);
    }

    [Fact]
    public async Task Undo_is_refused_once_a_moved_date_changed_again_even_back_and_to_anyone_but_the_mover()
    {
        DateChangeResult first = await ChangeAsync(LATER);
        await TestWorkspace.AssertRefusedAsync(Refusal.DateUndoNotYours, () => _lina.Dates.UndoDateChangeAsync(first.UndoToken!.Value, Ct));

        await _lina.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, DUE), Ct);
        await _lina.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, LATER), Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.UndoDatesChangedSince, () => _omar.Dates.UndoDateChangeAsync(first.UndoToken!.Value, Ct));
        Assert.Equal(LATER, (await DetailAsync()).DueDate);
    }

    [Fact]
    public async Task Held_notices_go_out_once_when_the_message_closes()
    {
        DateChangeResult moved = await ChangeAsync(LATER, isHeld: true);
        Assert.Equal(0, await ToldAsync(NoticeKind.DueDateChanged));

        await Task.WhenAll(_omar.Dates.CloseDateChangeAsync(moved.UndoToken!.Value, Ct), _omar.Dates.CloseDateChangeAsync(moved.UndoToken.Value, Ct));
        await ExpireAsync();

        Assert.Equal(1, await ToldAsync(NoticeKind.DueDateChanged));
    }

    [Fact]
    public async Task A_held_move_undone_tells_nobody_even_after_its_token_expires()
    {
        DateChangeResult moved = await ChangeAsync(LATER, isHeld: true);

        await _omar.Dates.UndoDateChangeAsync(moved.UndoToken!.Value, Ct);
        await ExpireAsync();

        Assert.Equal(0, await ToldAsync(NoticeKind.DueDateChanged) + await ToldAsync(NoticeKind.DueDateChangeUndone));
    }

    [Fact]
    public async Task Held_notices_go_out_when_the_token_expires_and_the_move_can_no_longer_be_undone()
    {
        DateChangeResult moved = await ChangeAsync(LATER, isHeld: true);

        await ExpireAsync();

        Assert.Equal(1, await ToldAsync(NoticeKind.DueDateChanged));
        await TestWorkspace.AssertRefusedAsync(Refusal.DateUndoExpired, () => _omar.Dates.UndoDateChangeAsync(moved.UndoToken!.Value, Ct));
        await _omar.Dates.CloseDateChangeAsync(moved.UndoToken!.Value, Ct);
        Assert.Equal(1, await ToldAsync(NoticeKind.DueDateChanged));
    }

    [Fact]
    public async Task The_reason_given_after_the_save_is_kept_on_the_move()
    {
        await _workspace.Server.Api<IOrganisationSettingsService>(_workspace.Admin.Browser).ChangeAsync(new OrganisationSettingsForm { DueDateReasonPresets = ["Scope grew"] }, Ct);
        DateChangeResult moved = await ChangeAsync(LATER, isHeld: true);

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDueDateReasonPreset, () =>
            _omar.Dates.GiveDateChangeReasonAsync(new DateChangeReasonForm { UndoToken = moved.UndoToken!.Value, ReasonPreset = "Made up" }, Ct));
        await _omar.Dates.GiveDateChangeReasonAsync(new DateChangeReasonForm { UndoToken = moved.UndoToken!.Value, ReasonPreset = "Scope grew", ReasonText = "Two more shots" }, Ct);

        Assert.Contains(await ActivityAsync(), entry => entry.Kind == ActivityKind.DueDateChanged && entry.Reason == "Scope grew: Two more shots");
    }

    [Fact]
    public async Task A_move_that_changes_nothing_offers_no_Undo()
    {
        DateChangeResult same = await ChangeAsync(DUE);

        Assert.Null(same.UndoToken);
    }

    [Fact]
    public async Task An_agent_moves_dates_with_notices_at_once_and_its_undo_sends_a_second_notice()
    {
        await using McpClient agent = await _workspace.Server.Agents.OpenMcpAsync((await _workspace.Server.Agents.ConnectAsync(_omar.Browser, AgentAccess.ReadAndChange)).AccessToken);

        DateChangeResult moved = await agent.ReadAsync<DateChangeResult>("change_dates", new { dates = new { taskId = _task, due = new { date = "2026-12-25" } } });

        Assert.Equal(LATER, moved.Due.To);
        Assert.Equal(1, await ToldAsync(NoticeKind.DueDateChanged));

        await agent.CallOkAsync("undo_date_change", new { undoToken = moved.UndoToken });

        Assert.Equal(DUE, (await DetailAsync()).DueDate);
        Assert.Equal(1, await ToldAsync(NoticeKind.DueDateChangeUndone));
    }

    [Fact]
    public async Task An_agent_undo_of_dates_changed_since_is_refused()
    {
        await using McpClient agent = await _workspace.Server.Agents.OpenMcpAsync((await _workspace.Server.Agents.ConnectAsync(_omar.Browser, AgentAccess.ReadAndChange)).AccessToken);
        DateChangeResult moved = await agent.ReadAsync<DateChangeResult>("change_dates", new { dates = new { taskId = _task, due = new { date = "2026-12-25" } } });
        await _lina.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, START), Ct);

        CallToolResult refused = await agent.CallToolAsync("undo_date_change", McpClientCalls.Args(new { undoToken = moved.UndoToken }), cancellationToken: Ct);

        Assert.True(refused.IsError);
        Assert.Contains("UndoDatesChangedSince", string.Concat(refused.Content.OfType<TextContentBlock>().Select(block => block.Text)));
    }

    private Task<DateChangeResult> ChangeAsync(DateOnly? due, bool isHeld = false) =>
        _omar.Dates.ChangeDatesAsync(new ChangeDatesForm { TaskId = _task, Due = new DateUpdate(due), IsNoticeHeld = isHeld }, Ct);

    private Task<TaskDetail> DetailAsync() => _omar.Tasks.GetTaskAsync(_task, Ct);

    private Task<IReadOnlyList<ActivityView>> ActivityAsync() => _workspace.Server.Api<ITaskActivityService>(_omar.Browser).GetActivityAsync(_task, Ct);

    private async Task<int> ToldAsync(NoticeKind kind) =>
        (await _workspace.Server.Api<IInboxService>(_mona.Browser).GetItemsAsync(InboxQueue.WaitingOnOthers, Ct)).Count(item => item.Kind == kind);

    /// <summary>Moves the clock past the Undo token's lifetime and waits for the queued end of it to run.</summary>
    private async Task ExpireAsync()
    {
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(5));
        await using HasanaDbContext db = _workspace.OpenDatabase();
        for (int tries = 0; await db.DateChanges.AnyAsync(Ct); tries++)
        {
            Assert.True(tries < 400, "The expiry job did not run: " + string.Join("; ", await db.Jobs.Select(job => job.Type + " " + job.Attempts + " " + job.LastError).ToListAsync(Ct)));
            _workspace.Server.Clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(TimeSpan.FromMilliseconds(25), TimeProvider.System, Ct);
        }
    }
}
