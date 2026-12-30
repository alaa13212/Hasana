using Hasana.Application.Activity;
using Hasana.Application.Comments;
using Hasana.Application.Inbox;
using Hasana.Application.Localisation;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;
using Hasana.Domain.Localisation;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

/// <summary>Changes made by an Actor that is no person, with the rights it was given and nobody else's.</summary>
public sealed class SystemActorTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly ActorSummary BY_HASANA = new(null, "Hasana", ActorKind.Hasana);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtTeamCast _cast = null!;
    private SystemActor _member = null!;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _cast = await ArtTeamCast.StartAsync(postgres);
        _member = new SystemActor(ActorKind.Hasana, new WorkspaceStanding(false, new Dictionary<long, TeamRole> { [_cast.ArtId] = TeamRole.Member }));
        _task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task What_it_makes_and_changes_is_recorded_as_its_own_and_never_as_a_person_s()
    {
        long other = await _cast.Mona.CreateProjectAsync("Ideas", _cast.ArtId);
        string description = $"Sent from outside to [@Mona Al-Saud](hasana:person/{_cast.Mona.Id})";
        long made = 0;
        await ActAsync(_member, async services =>
        {
            ITaskService tasks = services.GetRequiredService<ITaskService>();
            made = await tasks.QuickAddAsync(new QuickAddForm { ProjectId = _cast.ProjectId, Name = "Answer the request" }, Ct);
            await tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = made, Name = "Read it" }, Ct);
            await tasks.SetStatusAsync(new TaskStatusForm { TaskId = made, Status = WorkStatus.InProgress }, Ct);
            await tasks.DescribeTaskAsync(new TaskDescriptionForm { TaskId = made, Description = description }, Ct);
            await tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = made, Date = new DateOnly(2026, 12, 17) }, Ct);
            await tasks.AssignTaskAsync(new AssignTaskForm { TaskId = made, PersonId = _cast.Mona.Id, TeamId = _cast.ArtId }, Ct);
            await services.GetRequiredService<ITaskHomeService>().AddHomeAsync(new AddHomeForm { TaskId = made, ProjectId = other }, Ct);
            await services.GetRequiredService<ITagService>().AddNewTagAsync(new NewTaskTagForm { TaskId = made, Name = "outside" }, Ct);
            await services.GetRequiredService<ICommentService>().AddCommentAsync(new NewCommentForm { TaskId = made, Body = "Hello" }, Ct);
        });

        TaskDetail detail = await _cast.Mona.Tasks.GetTaskAsync(made, Ct);
        Assert.Equal((WorkStatus.InProgress, description, _cast.Mona.Id), (detail.Status, detail.Description, detail.Assignee!.Id));
        Assert.Null(detail.Requester);
        IReadOnlyList<ActivityView> history = await HistoryAsync(made);
        Assert.Contains(history, entry => entry.Kind == ActivityKind.Created);
        Assert.All(history, entry => Assert.Equal(BY_HASANA, entry.Actor));
        CommentView comment = Assert.Single(await _cast.Workspace.Server.Api<ICommentService>(_cast.Mona.Browser).GetCommentsAsync(made, Ct));
        Assert.Equal((BY_HASANA, false), (comment.Author, comment.IsOwn));
        Assert.Contains(await _cast.Workspace.Server.Api<IInboxService>(_cast.Mona.Browser).GetItemsAsync(InboxQueue.Activity, Ct), item => item.Kind == NoticeKind.MentionedYou);
    }

    [Fact]
    public async Task The_Inbox_names_it_in_the_reader_s_language()
    {
        await ActAsync(_member, services => services.GetRequiredService<ITaskService>().AssignTaskAsync(new AssignTaskForm { TaskId = _task, PersonId = _cast.Mona.Id, TeamId = _cast.ArtId }, Ct));

        InboxItemView english = await AssignedItemAsync();
        await _cast.Workspace.Server.Api<IPersonLanguageService>(_cast.Mona.Browser).SaveAsync(Language.ARABIC, Ct);
        InboxItemView arabic = await AssignedItemAsync();

        Assert.Equal(BY_HASANA, english.Actor);
        Assert.Contains("Hasana", english.Text, StringComparison.Ordinal);
        Assert.Contains("Hasana", arabic.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("Mona", arabic.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task It_offers_no_Undo_and_holds_no_notice()
    {
        AssignmentChangeResult assigned = null!;
        StatusChangeResult started = null!;
        await ActAsync(_member, async services =>
        {
            ITaskService tasks = services.GetRequiredService<ITaskService>();
            assigned = await tasks.AssignTaskAsync(new AssignTaskForm { TaskId = _task, PersonId = _cast.Mona.Id, TeamId = _cast.ArtId, IsNoticeHeld = true }, Ct);
            started = await tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.InProgress, IsNoticeHeld = true }, Ct);
        });

        Assert.Null(assigned.UndoToken);
        Assert.Null(started.UndoToken);
        Assert.Equal(BY_HASANA, (await AssignedItemAsync()).Actor);
    }

    [Fact]
    public async Task With_a_Dispatcher_s_rights_it_changes_a_Due_date_nobody_can_undo()
    {
        DateOnly due = new(2026, 12, 17);
        DateChangeResult moved = null!;
        await ActAsync(Dispatcher(), async services => moved = await services.GetRequiredService<ITaskDateService>().ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, due), Ct));

        Assert.Equal((due, null, null), (moved.Due.To, moved.UndoToken, moved.UndoExpiresAt));
        await AssertNoDateChangeAsync();
        Assert.Equal(due, (await _cast.Mona.Tasks.GetTaskAsync(_task, Ct)).DueDate);
        Assert.Equal(BY_HASANA, Assert.Single(await HistoryAsync(_task), entry => entry.Kind == ActivityKind.DueDateChanged).Actor);
    }

    [Fact]
    public async Task A_Due_date_it_changes_shifts_the_tasks_that_wait_on_it_which_nobody_can_undo_either()
    {
        long waiting = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Ink the hero");
        await _cast.Mona.AssignAsync(waiting, _cast.Mona.Id);
        DateOnly due = new(2026, 12, 17);
        DateChangeResult linked = null!;
        DateChangeResult moved = null!;
        await ActAsync(Dispatcher(), async services =>
        {
            ITaskDateService dates = services.GetRequiredService<ITaskDateService>();
            await dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, due), Ct);
            await dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(waiting, due), Ct);
            linked = await services.GetRequiredService<IDependencyService>().SetDependencyAsync(new DependencyForm { TaskId = waiting, OtherTaskId = _task, Direction = DependencyDirection.BlockedBy, IsNoticeHeld = true }, Ct);
            ChangeDatesForm later = ChangeDatesForm.ForDueDate(_task, due.AddDays(14));
            later.IsNoticeHeld = true;
            moved = await dates.ChangeDatesAsync(later, Ct);
        });

        Assert.Equal((null, null), (linked.UndoToken, moved.UndoToken));
        ShiftedTask shifted = Assert.Single(moved.Shifted);
        Assert.Equal((waiting, true), (shifted.TaskId, shifted.Due.To > due.AddDays(13)));
        Assert.Equal(shifted.Due.To, (await _cast.Mona.Tasks.GetTaskAsync(waiting, Ct)).DueDate);
        await AssertNoDateChangeAsync();
        Assert.Contains(await HistoryAsync(waiting), entry => entry.Kind == ActivityKind.DueDateShifted && entry.Actor == BY_HASANA);
    }

    [Fact]
    public async Task A_Milestone_it_reaches_is_in_the_Project_activity_as_its_own_with_or_without_an_assignee()
    {
        long unassigned = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Open the doors");
        await _cast.Mona.AssignAsync(_task, _cast.Mona.Id);
        foreach (long milestone in new[] { _task, unassigned })
            await _cast.Mona.Tasks.SetMilestoneAsync(new MilestoneForm { TaskId = milestone, IsMilestone = true }, Ct);

        await ActAsync(_member, async services =>
        {
            ITaskService tasks = services.GetRequiredService<ITaskService>();
            await tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct);
            await tasks.SetStatusAsync(new TaskStatusForm { TaskId = unassigned, Status = WorkStatus.Done }, Ct);
        });

        ProjectActivityView[] reached = (await _cast.Workspace.Server.Api<IProjectOverviewService>(_cast.Mona.Browser).GetActivityAsync(_cast.ProjectId, Ct))
            .Where(entry => entry.Kind == ProjectActivityKind.MilestoneReached).ToArray();
        Assert.Equal(["Open the doors", "Sketch the hero"], reached.Select(entry => entry.ToLabelOrName).Order());
        Assert.All(reached, entry => Assert.Equal(BY_HASANA, entry.Actor));
    }

    [Theory]
    [InlineData(false, ActorKind.Hasana)]
    [InlineData(true, ActorKind.GitHub)]
    public async Task A_late_Milestone_GitHub_touches_is_told_as_Hasana_s_unless_GitHub_s_change_made_it_late(bool isMadeLate, ActorKind expected)
    {
        DateOnly today = DateOnly.FromDateTime(_cast.Workspace.Server.Clock.GetUtcNow().UtcDateTime);
        await _cast.Mona.Tasks.SetMilestoneAsync(new MilestoneForm { TaskId = _task, IsMilestone = true }, Ct);
        await _cast.Mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, today.AddDays(1)), Ct);
        if (!isMadeLate)
            _cast.MoveTo(today.AddDays(3));

        await ActAsync(SystemActor.GITHUB, services => services.GetRequiredService<IWorkChanges>().ChangeTasksAsync([_task], async () =>
        {
            TaskItem milestone = await services.GetRequiredService<HasanaDbContext>().Tasks.SingleAsync(task => task.Id == _task, Ct);
            if (isMadeLate)
                milestone.ChangeDueDate(today.AddDays(-7));
        }, Ct));

        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        InboxItem told = await db.InboxItems.SingleAsync(item => item.Kind == NoticeKind.MilestoneLate && item.TaskId == _task, Ct);
        Assert.Equal((_cast.Mona.Id, null, expected), (told.RecipientId, told.ActorId, told.ActorKind));
    }

    [Fact]
    public async Task A_task_it_sends_to_a_team_is_asked_for_by_whoever_created_it()
    {
        long made = 0;
        await ActAsync(_member, async services =>
        {
            ITaskService tasks = services.GetRequiredService<ITaskService>();
            made = await tasks.QuickAddAsync(new QuickAddForm { ProjectId = _cast.ProjectId, Name = "Answer the request" }, Ct);
            await tasks.AssignTaskAsync(new AssignTaskForm { TaskId = made, TeamId = _cast.StudioId }, Ct);
            await tasks.AssignTaskAsync(new AssignTaskForm { TaskId = _task, TeamId = _cast.StudioId }, Ct);
        });

        Assert.Null((await _cast.Mona.Tasks.GetTaskAsync(made, Ct)).Requester);
        Assert.Equal(_cast.Mona.Id, (await _cast.Mona.Tasks.GetTaskAsync(_task, Ct)).Requester!.Id);
    }

    [Fact]
    public async Task A_member_s_rights_do_not_let_it_do_what_a_member_may_not()
    {
        await _cast.Workspace.MakeLeadOnlyAsync(_cast.ArtId);

        await TestWorkspace.AssertRefusedAsync(Refusal.AssignmentNotAllowed, () => ActAsync(_member, services => services.GetRequiredService<ITaskService>().AssignTaskAsync(new AssignTaskForm { TaskId = _task, PersonId = _cast.Mona.Id }, Ct)));
        await TestWorkspace.AssertRefusedAsync(Refusal.DueDateNotAllowed, () => ActAsync(_member, services => services.GetRequiredService<ITaskDateService>().ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, new DateOnly(2026, 12, 17)), Ct)));
        await TestWorkspace.AssertRefusedAsync(Refusal.HandOffNotAllowed, () => ActAsync(_member, services => services.GetRequiredService<ITaskService>().HandOffAsync(new SendToTeamForm { TaskId = _task, TeamId = _cast.StudioId }, Ct)));
    }

    [Fact]
    public async Task Without_rights_it_is_refused_what_a_stranger_is_even_on_a_task_nobody_holds()
    {
        long hidden = await _cast.Mona.QuickAddAsync(await _cast.Mona.CreateProjectAsync("Pay", (_cast.ArtId, ItemVisibility.Private)), "Raise");

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => ActAsync(SystemActor.GITHUB, services => services.GetRequiredService<ITaskService>().SetStatusAsync(new TaskStatusForm { TaskId = hidden, Status = WorkStatus.Done }, Ct)));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => ActAsync(SystemActor.GITHUB, services => services.GetRequiredService<ITaskService>().SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct)));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => ActAsync(SystemActor.GITHUB, services => services.GetRequiredService<ITaskService>().QuickAddAsync(new QuickAddForm { ProjectId = _cast.ProjectId, Name = "Anything" }, Ct)));
        await TestWorkspace.AssertRefusedAsync(Refusal.AssignmentNotAllowed, () => ActAsync(SystemActor.GITHUB, services => services.GetRequiredService<ITaskService>().AssignTaskAsync(new AssignTaskForm { TaskId = _task, PersonId = _cast.Mona.Id }, Ct)));
        await TestWorkspace.AssertRefusedAsync(Refusal.DueDateNotAllowed, () => ActAsync(SystemActor.GITHUB, services => services.GetRequiredService<ITaskDateService>().ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, new DateOnly(2026, 12, 17)), Ct)));
        await TestWorkspace.AssertRefusedAsync(Refusal.RequestedDateNotAllowed, () => ActAsync(SystemActor.GITHUB, services => services.GetRequiredService<ITaskService>().SetRequestedDateAsync(new TaskDateForm { TaskId = _task, Date = new DateOnly(2026, 12, 17) }, Ct)));
    }

    /// <summary>Runs <paramref name="change" /> as a job would, made by <paramref name="system" />.</summary>
    private async Task ActAsync(SystemActor system, Func<IServiceProvider, Task> change)
    {
        await using AsyncServiceScope scope = _cast.Workspace.Server.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<IChangeActor>().ActAs(system);
        await change(scope.ServiceProvider);
    }

    private SystemActor Dispatcher() => new(ActorKind.Hasana, new WorkspaceStanding(false, new Dictionary<long, TeamRole> { [_cast.ArtId] = TeamRole.Dispatcher }));

    /// <summary>Checks that no Date change and no held notice waits for somebody to undo or close it.</summary>
    private async Task AssertNoDateChangeAsync()
    {
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        Assert.False(await db.DateChanges.AnyAsync(Ct));
        Assert.False(await db.HeldConflicts.AnyAsync(Ct));
    }

    private async Task<InboxItemView> AssignedItemAsync() =>
        Assert.Single(await _cast.Workspace.Server.Api<IInboxService>(_cast.Mona.Browser).GetItemsAsync(InboxQueue.AssignedToMe, Ct), item => item.Kind == NoticeKind.Assigned);

    private Task<IReadOnlyList<ActivityView>> HistoryAsync(long taskId) => _cast.Workspace.Server.Api<ITaskActivityService>(_cast.Mona.Browser).GetActivityAsync(taskId, Ct);
}
