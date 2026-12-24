using Hasana.Application.Comments;
using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Inbox;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Projects;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Hasana.Server.Apis.Tests;

/// <summary>What one change that concerns a person in several ways puts in their Inbox.</summary>
public sealed class OneRowPerTaskTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateOnly PASSED = new(2026, 12, 1);
    private static readonly DateOnly PASSED_LATER = new(2026, 12, 2);
    private static readonly DateOnly MONDAY = new(2026, 12, 14);
    private static readonly DateOnly TUESDAY = new(2026, 12, 15);
    private static readonly DateOnly THURSDAY = new(2026, 12, 17);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _huda = null!;
    private long _art;
    private long _project;
    private long _sketch;

    /// <summary>Mona leads Art, where Huda works, and owns a project of it with a task.</summary>
    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres, IsolatedServer.WebAndWorkers);
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Lead));
        _huda = await _workspace.AddPersonToAsync("Huda Karim", (_art, TeamRole.Member));
        _project = await _mona.CreateProjectAsync("Spring release", _art);
        _sketch = await _mona.QuickAddAsync(_project, "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Handing_a_task_to_a_person_its_new_note_mentions_gives_them_one_row_in_Assigned_to_me()
    {
        await using McpClient agent = await OpenAgentAsync(_mona);

        await agent.CallOkAsync("update_task", new { update = new { taskId = _sketch, previousDescription = "", description = Mention(_huda), assigneeId = _huda.Id } });

        Assert.Equal([(InboxQueue.AssignedToMe, NoticeKind.Assigned, _sketch)], await RowsAsync(_huda));
    }

    [Fact]
    public async Task A_change_refused_after_it_mentioned_a_person_tells_them_nothing_then_or_later()
    {
        await using McpClient agent = await OpenAgentAsync(_mona);

        object update = new { taskId = _sketch, previousDescription = "", description = Mention(_huda), assigneeId = _huda.Id, addRelatedTaskIds = new[] { TestWorkspace.UNKNOWN_ID } };
        CallToolResult refused = await agent.CallToolAsync("update_task", new Dictionary<string, object?> { ["update"] = update }, cancellationToken: Ct);
        Assert.True(refused.IsError);
        await _mona.AssignAsync(await _mona.QuickAddAsync(_project, "Ink the hero"), _huda.Id);

        Assert.Equal([NoticeKind.Assigned], (await RowsAsync(_huda)).Select(row => row.Kind));
    }

    [Fact]
    public async Task A_question_that_mentions_the_Requester_reaches_them_as_the_question_and_its_answer_reaches_a_mentioned_asker_once()
    {
        long asked = await RequestAsync("Ink the hero");

        await _workspace.Server.Api<IIntakeService>(_mona.Browser).AskRequesterAsync(new AskRequesterForm { TaskId = asked, Question = $"Which hero, {Mention(_huda)}?" }, Ct);
        Assert.Equal([(InboxQueue.WaitingOnOthers, NoticeKind.QuestionAsked, asked)], await RowsAsync(_huda));

        await _workspace.Server.Api<ICommentService>(_huda.Browser).AddCommentAsync(new NewCommentForm { TaskId = asked, Body = $"The tall one, {Mention(_mona)}" }, Ct);
        Assert.Equal([(InboxQueue.TeamIntake, NoticeKind.LandedInIntake, asked), (InboxQueue.Activity, NoticeKind.MentionedYou, asked)], await RowsAsync(_mona));
    }

    [Fact]
    public async Task What_happens_later_is_news_and_gets_its_own_row()
    {
        await _mona.AssignAsync(_sketch, _huda.Id);
        _workspace.Server.Clock.Advance(TimeSpan.FromHours(5));
        await _mona.RequestApprovalAsync(_sketch, _huda);

        Assert.Equal([(InboxQueue.AssignedToMe, NoticeKind.Assigned, _sketch), (InboxQueue.ReviewsForMe, NoticeKind.ReviewRequested, _sketch)], await RowsAsync(_huda));
    }

    [Fact]
    public async Task One_change_that_touches_several_tasks_gives_a_row_for_each()
    {
        long ink = await AssignedAsync("Ink the hero");
        long colour = await AssignedAsync("Colour the hero");
        await BlockAsync(ink);
        await BlockAsync(colour);
        await ArchiveAllAsync(_huda);

        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _sketch, Status = WorkStatus.Done }, Ct);

        Assert.Equal([(InboxQueue.WaitingOnOthers, NoticeKind.BlockingTaskCompleted, ink), (InboxQueue.WaitingOnOthers, NoticeKind.BlockingTaskCompleted, colour)], await RowsAsync(_huda));
    }

    [Theory]
    [InlineData(HeldEnd.Closed)]
    [InlineData(HeldEnd.Expired)]
    [InlineData(HeldEnd.Undone)]
    public async Task A_held_assignment_that_also_moves_the_Due_date_gives_one_row_when_its_offer_ends_and_none_when_undone(HeldEnd end)
    {
        long asked = await RequestAsync("Ink the hero");
        await _huda.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = asked, Date = MONDAY }, Ct);

        AssignmentChangeResult assigned = await _mona.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = asked, PersonId = _huda.Id, DueDate = THURSDAY, IsNoticeHeld = true }, Ct);
        Assert.Empty(await RowsAsync(_huda));
        await EndAsync(assigned.UndoToken!.Value, end);

        Assert.Equal(end == HeldEnd.Undone ? [] : [(InboxQueue.AssignedToMe, NoticeKind.Assigned, asked)], await RowsAsync(_huda));
    }

    [Theory]
    [InlineData(HeldEnd.Closed, InboxQueue.WaitingOnOthers, NoticeKind.DueDateChanged)]
    [InlineData(HeldEnd.Expired, InboxQueue.WaitingOnOthers, NoticeKind.DueDateChanged)]
    [InlineData(HeldEnd.Undone, InboxQueue.Activity, NoticeKind.BlockingTaskAddedInConflict)]
    public async Task A_dependency_that_shifts_a_task_its_Requester_works_on_gives_them_one_row_when_the_offer_ends(HeldEnd end, InboxQueue queue, NoticeKind kind)
    {
        (long ink, Guid linked) = await LinkHeldAsync();
        Assert.Empty(await RowsAsync(_huda));
        await EndAsync(linked, end);

        Assert.Equal([(queue, kind, ink)], await RowsAsync(_huda));
    }

    [Fact]
    public async Task A_dependency_removed_while_its_notice_was_held_tells_nobody_of_it()
    {
        (long ink, Guid linked) = await LinkHeldAsync();
        await _workspace.Server.Api<IDependencyService>(_mona.Browser).RemoveDependencyAsync(new DependencyLinkForm { TaskId = ink, OtherTaskId = _sketch, Direction = DependencyDirection.BlockedBy }, Ct);
        await EndAsync(linked, HeldEnd.Undone);

        Assert.Empty(await RowsAsync(_huda));
    }

    [Theory]
    [InlineData(HeldEnd.Closed)]
    [InlineData(HeldEnd.Expired)]
    [InlineData(HeldEnd.Undone)]
    public async Task A_held_move_of_a_Milestone_to_a_date_already_passed_is_told_when_its_offer_ends_and_not_when_undone(HeldEnd end)
    {
        long beta = await MilestoneOfHudaAsync();

        DateChangeResult moved = await MoveHeldAsync(beta, PASSED);
        Assert.Empty(await RowsAsync(_huda));
        await EndAsync(moved.UndoToken!.Value, end);

        Assert.Equal(end == HeldEnd.Undone ? [] : [(InboxQueue.Activity, NoticeKind.MilestoneLate, beta)], await RowsAsync(_huda));
    }

    [Theory]
    [InlineData(true, HeldEnd.Undone)]
    [InlineData(false, HeldEnd.Closed)]
    [InlineData(false, HeldEnd.Expired)]
    [InlineData(false, HeldEnd.Undone)]
    public async Task A_Milestone_moved_between_passed_dates_is_told_of_once_whichever_offer_ends_first(bool isFirstClosedEarly, HeldEnd end)
    {
        long beta = await MilestoneOfHudaAsync();
        DateChangeResult first = await MoveHeldAsync(beta, PASSED);
        DateChangeResult second = await MoveHeldAsync(beta, PASSED_LATER);
        if (isFirstClosedEarly)
            await EndAsync(first.UndoToken!.Value, HeldEnd.Closed);

        Assert.Empty(await RowsAsync(_huda));
        await EndAsync(second.UndoToken!.Value, end);
        await _workspace.ExpireDateChangesAsync();
        await _workspace.Server.RunCheckAsync<LateMilestoneWorker>();

        Assert.Equal(1, await _workspace.ToldAsync(_huda, NoticeKind.MilestoneLate));
    }

    [Theory]
    [InlineData(HeldEnd.Closed)]
    [InlineData(HeldEnd.Expired)]
    [InlineData(HeldEnd.Undone)]
    public async Task A_Milestone_moved_back_to_a_passed_date_it_just_left_is_told_of_once(HeldEnd end)
    {
        long beta = await MilestoneOfHudaAsync();
        DateChangeResult first = await MoveHeldAsync(beta, PASSED);
        await MoveHeldAsync(beta, PASSED_LATER);
        await EndAsync(first.UndoToken!.Value, HeldEnd.Closed);
        DateChangeResult again = await MoveHeldAsync(beta, PASSED);
        await _workspace.Server.RunCheckAsync<LateMilestoneWorker>();
        Assert.Empty(await RowsAsync(_huda));

        await EndAsync(again.UndoToken!.Value, end);
        await _workspace.ExpireDateChangesAsync();
        await _workspace.Server.RunCheckAsync<LateMilestoneWorker>();

        Assert.Equal(1, await _workspace.ToldAsync(_huda, NoticeKind.MilestoneLate));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_late_Milestone_completed_while_its_date_offer_ends_is_told_of_once_it_is_open_again(bool isUndone)
    {
        long beta = await MilestoneOfHudaAsync();
        DateChangeResult moved = await MoveHeldAsync(beta, PASSED);
        StatusChangeResult completed = await SetHeldAsync(beta, WorkStatus.Done);
        await EndAsync(moved.UndoToken!.Value, HeldEnd.Closed);
        Assert.Empty(await RowsAsync(_huda));

        if (isUndone)
            await EndAsync(completed.UndoToken!.Value, HeldEnd.Undone);
        else
            await SetHeldAsync(beta, WorkStatus.ToDo);

        await _workspace.ExpireDateChangesAsync();
        await _workspace.Server.RunCheckAsync<LateMilestoneWorker>();

        Assert.Equal(1, await _workspace.ToldAsync(_huda, NoticeKind.MilestoneLate));
    }

    [Theory]
    [InlineData(HeldEnd.Closed, true)]
    [InlineData(HeldEnd.Expired, true)]
    [InlineData(HeldEnd.Undone, true)]
    [InlineData(HeldEnd.Closed, false)]
    [InlineData(HeldEnd.Expired, false)]
    public async Task A_new_dependency_whose_offer_ends_while_a_task_of_it_is_closed_is_told_of_once_that_closing_is_undone(HeldEnd end, bool isBlockingClosed)
    {
        (long ink, Guid linked) = await LinkHeldAsync();
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(2));
        StatusChangeResult completed = await SetHeldAsync(isBlockingClosed ? _sketch : ink, WorkStatus.Done);

        if (end == HeldEnd.Expired)
            await ExpireOfferAsync(linked);
        else
            await EndAsync(linked, end);

        Assert.Equal(0, await ToldOfWaitingAsync());
        await EndAsync(completed.UndoToken!.Value, HeldEnd.Undone);
        await _workspace.ExpireDateChangesAsync();

        Assert.Equal(1, await ToldOfWaitingAsync());
    }

    [Theory]
    [InlineData(HeldEnd.Closed)]
    [InlineData(HeldEnd.Undone)]
    public async Task A_new_dependency_on_a_task_that_stays_completed_is_not_told_of(HeldEnd end)
    {
        (long _, Guid linked) = await LinkHeldAsync();
        await SetHeldAsync(_sketch, WorkStatus.Done);
        await EndAsync(linked, end);
        await _workspace.ExpireDateChangesAsync();

        Assert.Equal(0, await ToldOfWaitingAsync());
    }

    [Fact]
    public async Task A_dependency_removed_and_added_again_within_the_offer_is_told_of_once()
    {
        (long ink, Guid _) = await LinkHeldAsync();
        await _workspace.Server.Api<IDependencyService>(_mona.Browser).RemoveDependencyAsync(new DependencyLinkForm { TaskId = ink, OtherTaskId = _sketch, Direction = DependencyDirection.BlockedBy }, Ct);
        await BlockAsync(ink, isHeld: true);
        _workspace.Server.Clock.Advance(TimeSpan.FromHours(1));
        await _workspace.ExpireDateChangesAsync();

        Assert.Equal(1, await ToldOfWaitingAsync());
    }

    [Fact]
    public async Task Nobody_gets_a_row_for_a_task_they_may_not_read_however_often_a_change_names_them()
    {
        long engineering = await _workspace.CreateTeamAsync("Engineering");
        long sound = await _workspace.CreateTeamAsync("Sound");
        TestWorkspace.Member lina = await _workspace.AddPersonToAsync("Lina Haddad", (engineering, TeamRole.Lead));
        await _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = sound, PersonId = lina.Id, Role = TeamRole.Lead }, Ct);
        long secret = await _mona.QuickAddAsync(await _mona.CreateProjectAsync("Layoffs", (_art, ItemVisibility.Private)), "Draft the letter");

        await _workspace.Server.Api<ICommentService>(_mona.Browser).AddCommentAsync(new NewCommentForm { TaskId = secret, Body = $"[Engineering](hasana:team/{engineering}) [Sound](hasana:team/{sound})" }, Ct);

        Assert.Empty(await RowsAsync(lina));
        Assert.All(await _workspace.Server.Api<IInboxService>(lina.Browser).GetQueuesAsync(Ct), queue => Assert.Equal(0, queue.NewCount));
    }

    private static string Mention(TestWorkspace.Member member) => $"[@x](hasana:person/{member.Id})";

    private async Task<McpClient> OpenAgentAsync(TestWorkspace.Member member) =>
        await _workspace.Server.Agents.OpenMcpAsync((await _workspace.Server.Agents.ConnectAsync(member.Browser)).AccessToken);

    /// <summary>A task Huda asks Art for, which waits in its Intake.</summary>
    private async Task<long> RequestAsync(string name)
    {
        long task = await _huda.QuickAddAsync(_project, name);
        await _huda.AssignTeamAsync(task, _art);
        return task;
    }

    private async Task<long> AssignedAsync(string name)
    {
        long task = await _mona.QuickAddAsync(_project, name);
        await _mona.AssignAsync(task, _huda.Id);
        return task;
    }

    /// <summary>Makes the task wait on the project's first one.</summary>
    private Task<DateChangeResult> BlockAsync(long taskId, bool isHeld = false) =>
        _workspace.Server.Api<IDependencyService>(_mona.Browser).SetDependencyAsync(
            new DependencyForm { TaskId = taskId, OtherTaskId = _sketch, Direction = DependencyDirection.BlockedBy, IsNoticeHeld = isHeld }, Ct);

    /// <summary>Makes a task Huda asked for and works on wait on the project's first one, which shifts it, with an offer that holds its notices; answers the task and the offer's token.</summary>
    private async Task<(long Task, Guid Token)> LinkHeldAsync()
    {
        long ink = await RequestAsync("Ink the hero");
        await _mona.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = ink, PersonId = _huda.Id, DueDate = MONDAY }, Ct);
        await _mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(_sketch, TUESDAY), Ct);
        await ArchiveAllAsync(_huda);
        DateChangeResult linked = await BlockAsync(ink, isHeld: true);
        Assert.Equal(ink, Assert.Single(linked.Shifted).TaskId);
        return (ink, linked.UndoToken!.Value);
    }

    /// <summary>A Milestone without a date in a project Huda owns.</summary>
    private async Task<long> MilestoneOfHudaAsync()
    {
        long beta = await _huda.QuickAddAsync(await _huda.CreateProjectAsync("Beta", _art), "Ship the beta");
        await _huda.Tasks.SetMilestoneAsync(new MilestoneForm { TaskId = beta, IsMilestone = true }, Ct);
        return beta;
    }

    private Task<DateChangeResult> MoveHeldAsync(long taskId, DateOnly due) =>
        _mona.Dates.ChangeDatesAsync(new ChangeDatesForm { TaskId = taskId, Due = new DateUpdate(due), IsNoticeHeld = true }, Ct);

    private Task<StatusChangeResult> SetHeldAsync(long taskId, WorkStatus status) =>
        _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = taskId, Status = status, IsNoticeHeld = true }, Ct);

    /// <summary>How often Huda was told that a task of theirs waits on another.</summary>
    private async Task<int> ToldOfWaitingAsync() =>
        await _workspace.ToldAsync(_huda, NoticeKind.BlockingTaskAdded) + await _workspace.ToldAsync(_huda, NoticeKind.BlockingTaskAddedInConflict);

    /// <summary>Lets the offer under <paramref name="token" /> run out while a later one stays open.</summary>
    private async Task ExpireOfferAsync(Guid token)
    {
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(3));
        await using HasanaDbContext db = _workspace.OpenDatabase();
        for (int tries = 0; await db.DateChanges.AnyAsync(change => change.Token == token && change.IsNoticeHeld, Ct); tries++)
        {
            Assert.True(tries < 100, "The expiry job did not run");
            _workspace.Server.Clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(TimeSpan.FromMilliseconds(25), TimeProvider.System, Ct);
        }
    }

    /// <summary>Ends the offer to undo the change Mona made under <paramref name="token" />.</summary>
    private Task EndAsync(Guid token, HeldEnd end)
    {
        ITaskUndoService undo = _workspace.Server.Api<ITaskUndoService>(_mona.Browser);
        return end switch
        {
            HeldEnd.Closed => undo.CloseAsync(token, Ct),
            HeldEnd.Undone => undo.UndoAsync(token, Ct),
            _ => _workspace.ExpireDateChangesAsync(),
        };
    }

    private async Task ArchiveAllAsync(TestWorkspace.Member member)
    {
        IInboxService inbox = _workspace.Server.Api<IInboxService>(member.Browser);
        foreach (InboxQueue queue in Enum.GetValues<InboxQueue>())
        {
            foreach (InboxItemView item in await inbox.GetItemsAsync(queue, Ct))
                await inbox.ArchiveAsync(item.Id, Ct);
        }
    }

    /// <summary>The rows about tasks in the member's Inbox, queue by queue, the tasks of each in the order they were made.</summary>
    private async Task<IReadOnlyList<(InboxQueue Queue, NoticeKind Kind, long TaskId)>> RowsAsync(TestWorkspace.Member member)
    {
        List<(InboxQueue Queue, NoticeKind Kind, long TaskId)> rows = [];
        foreach (InboxQueue queue in Enum.GetValues<InboxQueue>())
        {
            IReadOnlyList<InboxItemView> items = await _workspace.Server.Api<IInboxService>(member.Browser).GetItemsAsync(queue, Ct);
            rows.AddRange(items.Where(item => item.TaskId is not null).OrderBy(item => item.TaskId).Select(item => (queue, item.Kind, item.TaskId!.Value)));
        }

        return rows;
    }

    /// <summary>How the offer to undo a change ends.</summary>
    public enum HeldEnd
    {
        Closed,
        Expired,
        Undone,
    }
}
