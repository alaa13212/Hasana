using Hasana.Application.Activity;
using Hasana.Application.Attachments;
using Hasana.Application.Comments;
using Hasana.Application.Decisions;
using Hasana.Application.Deletion;
using Hasana.Application.Inbox;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

/// <summary>What deleting and restoring reaches: requests for answers, the history, live updates and the deleted list's notes.</summary>
public sealed class DeletionReachTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly RecordingChangePublisher _publisher = new();
    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _omar = null!;
    private TestWorkspace.Member _admin = null!;
    private IDeletionService _monaDeletion = null!;
    private IDeletionService _linaDeletion = null!;
    private IDeletionService _adminDeletion = null!;
    private long _art;
    private long _project;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres, HasanaServer.Changes(_publisher));
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        _omar = await _workspace.AddPersonToAsync("Omar Salem", (_art, TeamRole.Member));
        _admin = await _workspace.AddAdminAsync("Amal Admin");
        _monaDeletion = _workspace.Server.Api<IDeletionService>(_mona.Browser);
        _linaDeletion = _workspace.Server.Api<IDeletionService>(_lina.Browser);
        _adminDeletion = _workspace.Server.Api<IDeletionService>(_admin.Browser);
        _project = await _mona.CreateProjectAsync("Spring release", _art);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_deleted_task_stops_asking_for_a_review_and_a_decision_and_asks_again_once_restored()
    {
        long task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        await _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = task, Deliverables = [new DeliverableForm { ReviewerIds = [_omar.Id] }] }, Ct);
        await _mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = task, Question = "Which style?", DeciderId = _omar.Id }, Ct);
        IInboxService inbox = _workspace.Server.Api<IInboxService>(_omar.Browser);
        Assert.Equal(2, (await inbox.GetItemsAsync(InboxQueue.ReviewsForMe, Ct)).Count);
        Assert.Equal(2, ReviewsCount(await inbox.GetQueuesAsync(Ct)));

        await _monaDeletion.DeleteTaskAsync(task, Ct);

        Assert.Empty(await inbox.GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
        Assert.Equal(0, ReviewsCount(await inbox.GetQueuesAsync(Ct)));
        await _adminDeletion.RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Task, Id = task }, Ct);
        Assert.Equal(2, (await inbox.GetItemsAsync(InboxQueue.ReviewsForMe, Ct)).Count);
        Assert.Equal(2, ReviewsCount(await inbox.GetQueuesAsync(Ct)));
    }

    [Fact]
    public async Task Deleting_and_restoring_tasks_in_bulk_reaches_the_Intake_of_their_team_and_the_project_list()
    {
        long task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        await _mona.AssignTeamAsync(task, _art);
        long project = await _mona.CreateProjectAsync("Ideas", _art);
        long other = await _mona.QuickAddAsync(project, "Brainstorm");
        await _mona.AssignTeamAsync(other, _art);
        await _monaDeletion.DeleteTaskAsync(task, Ct);
        await _linaDeletion.DeleteProjectAsync(project, Ct);

        await _publisher.WaitForAsync(items => items.Contains(new LiveItem(LiveItemKind.Intake, _art)) && items.Contains(LiveItem.ProjectList), Ct);

        int before = _publisher.Items.Count(item => item == new LiveItem(LiveItemKind.Intake, _art));
        await _adminDeletion.RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Project, Id = project }, Ct);
        await _publisher.WaitForAsync(items => items.Count(item => item == new LiveItem(LiveItemKind.Intake, _art)) > before, Ct);
    }

    [Fact]
    public async Task Every_task_that_goes_with_a_deleted_project_or_task_records_the_deletion_and_the_restore()
    {
        long task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        long child = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = task, Name = "Pose" }, Ct);
        long inProject = await _mona.QuickAddAsync(_project, "Ink");
        long projectChild = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = inProject, Name = "Outline" }, Ct);
        await _monaDeletion.DeleteTaskAsync(task, Ct);
        await _adminDeletion.RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Task, Id = task }, Ct);
        await _linaDeletion.DeleteProjectAsync(_project, Ct);
        await _adminDeletion.RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Project, Id = _project }, Ct);

        foreach (long id in new[] { task, child, inProject, projectChild })
        {
            IReadOnlyList<ActivityView> history = await _workspace.Server.Api<ITaskActivityService>(_mona.Browser).GetActivityAsync(id, Ct);
            Assert.Contains(history, entry => entry.Kind == ActivityKind.TaskRestored && entry.Actor.Name == "Amal Admin");
        }

        foreach (long id in new[] { task, child })
            Assert.Contains(await _workspace.Server.Api<ITaskActivityService>(_mona.Browser).GetActivityAsync(id, Ct), entry => entry.Kind == ActivityKind.TaskDeleted && entry.Actor.Name == "Mona Al-Saud");

        foreach (long id in new[] { inProject, projectChild })
            Assert.Contains(await _workspace.Server.Api<ITaskActivityService>(_mona.Browser).GetActivityAsync(id, Ct), entry => entry.Kind == ActivityKind.TaskDeleted && entry.Actor.Name == "Lina Haddad");
    }

    [Fact]
    public async Task A_restored_attachment_is_recorded_as_restored_and_not_as_added()
    {
        long task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        AttachmentCalls files = new(_workspace, _mona);
        long file = await files.UploadAsync(new AttachmentPlace { TaskId = task }, "hero.png");
        await files.Service.RemoveAsync(file, Ct);

        await _adminDeletion.RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Attachment, Id = file }, Ct);

        IReadOnlyList<ActivityView> history = await _workspace.Server.Api<ITaskActivityService>(_mona.Browser).GetActivityAsync(task, Ct);
        Assert.Single(history, entry => entry.Kind == ActivityKind.AttachmentAdded);
        Assert.Contains(history, entry => entry.Kind == ActivityKind.AttachmentRestored && entry.To == "hero.png");
    }

    [Fact]
    public async Task A_deleted_comment_of_a_deleted_task_or_project_keeps_its_row_and_names_what_to_restore_first()
    {
        long task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        ICommentService comments = _workspace.Server.Api<ICommentService>(_mona.Browser);
        long comment = await comments.AddCommentAsync(new NewCommentForm { TaskId = task, Body = "Looks good" }, Ct);
        await comments.DeleteCommentAsync(comment, Ct);
        await _monaDeletion.DeleteTaskAsync(task, Ct);

        DeletedItem row = Assert.Single(await _adminDeletion.GetDeletedAsync(Ct), item => item.Kind == DeletedKind.Comment);
        Assert.Equal(new DeletedContainer(DeletedKind.Task, "Sketch the hero"), row.DeletedWithin);
        Assert.True(row.IsWithinDeleted);
        await TestWorkspace.AssertRefusedAsync(Application.Refusals.Refusal.DeletedWithin, () => _adminDeletion.RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Comment, Id = comment }, Ct));
        await _linaDeletion.DeleteProjectAsync(_project, Ct);
        Assert.Equal(new DeletedContainer(DeletedKind.Project, "Spring release"), Assert.Single(await _adminDeletion.GetDeletedAsync(Ct), item => item.Kind == DeletedKind.Comment).DeletedWithin);
    }

    [Fact]
    public async Task A_deleted_attachment_names_its_deleted_comment_and_a_deleted_subtask_names_its_deleted_parent()
    {
        long task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        long child = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = task, Name = "Pose" }, Ct);
        await _monaDeletion.DeleteTaskAsync(child, Ct);
        await _monaDeletion.DeleteTaskAsync(task, Ct);

        DeletedItem row = Assert.Single(await _adminDeletion.GetDeletedAsync(Ct), item => item.Id == child);
        Assert.Equal(new DeletedContainer(DeletedKind.Task, "Sketch the hero"), row.DeletedWithin);
    }

    private static int ReviewsCount(IReadOnlyList<InboxQueueSummary> queues) => queues.Single(queue => queue.Queue == InboxQueue.ReviewsForMe).NewCount;
}
