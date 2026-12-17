using System.Net;
using Hasana.Application.Activity;
using Hasana.Application.Attachments;
using Hasana.Application.Comments;
using Hasana.Application.Deletion;
using Hasana.Application.Inbox;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Deletion;
using Hasana.Domain.Inbox;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Deletion;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>Deleting tasks and projects, and what an admin does with them on the deleted list.</summary>
public sealed class DeletionTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _omar = null!;
    private TestWorkspace.Member _admin = null!;
    private long _art;
    private long _project;
    private IDeletionService _monaDeletion = null!;
    private IDeletionService _linaDeletion = null!;
    private IDeletionService _adminDeletion = null!;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        _omar = await _workspace.AddPersonToAsync("Omar Salem", (_art, TeamRole.Member));
        _admin = await _workspace.AddAdminAsync("Amal Admin");
        _monaDeletion = DeletionOf(_mona);
        _linaDeletion = DeletionOf(_lina);
        _adminDeletion = DeletionOf(_admin);
        _project = await _mona.CreateProjectAsync("Spring release", _art);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_task_goes_with_its_subtasks_at_any_depth_from_every_project_and_nobody_is_told()
    {
        long other = await _mona.CreateProjectAsync("Ideas", _art);
        long task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        long child = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = task, Name = "Pick colours" }, Ct);
        long grandchild = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = child, Name = "Check contrast" }, Ct);
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = other }, Ct);
        await _mona.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = task, PersonId = _omar.Id }, Ct);
        int noticesBefore = await CountNoticesAsync();

        await _monaDeletion.DeleteTaskAsync(task, Ct);

        foreach (long id in new[] { task, child, grandchild })
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _mona.Tasks.GetTaskAsync(id, Ct));

        foreach (long project in new[] { _project, other })
            Assert.Empty((await _mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = project }, Ct)).Sections.SelectMany(section => section.Tasks));

        Assert.Equal(noticesBefore, await CountNoticesAsync());
    }

    [Fact]
    public async Task The_assignee_who_may_change_a_task_may_not_delete_it()
    {
        long task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        await _mona.AssignAsync(task, _omar.Id);

        await TestWorkspace.AssertRefusedAsync(Refusal.TaskDeleteNotAllowed, () => DeletionOf(_omar).DeleteTaskAsync(task, Ct));
        Assert.True((await _omar.Tasks.GetTaskAsync(task, Ct)).CanEdit);
        Assert.False((await _omar.Tasks.GetTaskAsync(task, Ct)).CanDelete);
        Assert.True((await _mona.Tasks.GetTaskAsync(task, Ct)).CanDelete);
    }

    [Fact]
    public async Task A_task_with_a_Requester_is_deleted_by_the_Requester_and_not_by_the_one_who_created_it()
    {
        long engineering = await _workspace.CreateTeamAsync("Engineering");
        TestWorkspace.Member tariq = await _workspace.AddPersonToAsync("Tariq Mansour", (engineering, TeamRole.Lead));
        long task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        await _omar.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = task, TeamId = engineering }, Ct);

        Assert.True((await _omar.Tasks.GetTaskAsync(task, Ct)).CanDelete);
        Assert.False((await _mona.Tasks.GetTaskAsync(task, Ct)).CanDelete);
        Assert.True((await tariq.Tasks.GetTaskAsync(task, Ct)).CanDelete);
        await TestWorkspace.AssertRefusedAsync(Refusal.TaskDeleteNotAllowed, () => _monaDeletion.DeleteTaskAsync(task, Ct));
    }

    [Fact]
    public async Task A_lead_of_a_team_above_and_a_workspace_admin_delete_a_task_nobody_assigned_to_a_team()
    {
        long task = await _mona.QuickAddAsync(_project, "Sketch the hero");

        Assert.True((await _lina.Tasks.GetTaskAsync(task, Ct)).CanDelete);
        await _adminDeletion.DeleteTaskAsync(task, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _mona.Tasks.GetTaskAsync(task, Ct));
    }

    [Fact]
    public async Task Only_a_lead_of_the_owning_team_or_above_or_a_workspace_admin_deletes_a_project()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectDeleteNotAllowed, () => _monaDeletion.DeleteProjectAsync(_project, Ct));
        Assert.False((await _mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _project }, Ct)).CanDelete);
        Assert.True((await _lina.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _project }, Ct)).CanDelete);

        await _linaDeletion.DeleteProjectAsync(_project, Ct);

        Assert.DoesNotContain(await _mona.Projects.GetProjectsAsync(Ct), summary => summary.Id == _project);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => _mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _project }, Ct));
    }

    [Fact]
    public async Task A_project_takes_the_tasks_that_live_only_in_it_and_hands_a_shared_task_to_the_next_project_and_restoring_gives_it_back_in_its_old_section()
    {
        long other = await _mona.CreateProjectAsync("Ideas", _art);
        long review = await _mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = _project, Name = "Review" }, Ct);
        long only = await _mona.QuickAddAsync(_project, "Only here");
        long shared = await _mona.QuickAddAsync(new QuickAddForm { ProjectId = _project, SectionId = review, Name = "Shared" });
        long child = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = shared, Name = "Shared child" }, Ct);
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = shared, ProjectId = other }, Ct);

        await _linaDeletion.DeleteProjectAsync(_project, Ct);

        Assert.Equal(other, (await _mona.Tasks.GetTaskAsync(shared, Ct)).ProjectId);
        Assert.Equal(other, (await _mona.Tasks.GetTaskAsync(child, Ct)).ProjectId);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _mona.Tasks.GetTaskAsync(only, Ct));
        Assert.Equal(["Shared"], (await _mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = other }, Ct)).Sections.SelectMany(section => section.Tasks).Select(row => row.Name));
        Assert.Equal([(DeletedKind.Project, "Spring release")], (await _adminDeletion.GetDeletedAsync(Ct)).Select(item => (item.Kind, item.Name)));

        await _adminDeletion.RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Project, Id = _project }, Ct);

        ProjectDetail restored = await _mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _project }, Ct);
        Assert.Equal(["Only here"], restored.Sections.Single(section => section.Id is null).Tasks.Select(row => row.Name));
        Assert.Equal(["Shared"], restored.Sections.Single(section => section.Id == review).Tasks.Select(row => row.Name));
        Assert.Equal(_project, (await _mona.Tasks.GetTaskAsync(shared, Ct)).ProjectId);
        Assert.Equal(_project, (await _mona.Tasks.GetTaskAsync(child, Ct)).ProjectId);
        Assert.Equal(2, (await _mona.Tasks.GetTaskAsync(shared, Ct)).Homes.Count);
    }

    [Fact]
    public async Task A_task_deleted_on_its_own_before_its_project_keeps_its_own_row_and_stays_deleted_when_the_project_comes_back()
    {
        long early = await _mona.QuickAddAsync(_project, "Deleted early");
        long late = await _mona.QuickAddAsync(_project, "Deleted with the project");
        await _monaDeletion.DeleteTaskAsync(early, Ct);
        await _linaDeletion.DeleteProjectAsync(_project, Ct);

        IReadOnlyList<DeletedItem> deleted = await _adminDeletion.GetDeletedAsync(Ct);
        Assert.Equal(["Deleted early", "Spring release"], deleted.Select(item => item.Name).Order());
        Assert.True(deleted.Single(item => item.Name == "Deleted early").IsWithinDeleted);
        await TestWorkspace.AssertRefusedAsync(Refusal.DeletedWithin, () => _adminDeletion.RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Task, Id = early }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDeletedItem, () => _adminDeletion.RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Task, Id = late }, Ct));

        await _adminDeletion.RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Project, Id = _project }, Ct);

        Assert.Equal("Deleted with the project", (await _mona.Tasks.GetTaskAsync(late, Ct)).Name);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _mona.Tasks.GetTaskAsync(early, Ct));
        DeletedItem remaining = Assert.Single(await _adminDeletion.GetDeletedAsync(Ct));
        Assert.False(remaining.IsWithinDeleted);
        await _adminDeletion.RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Task, Id = early }, Ct);
        Assert.Equal("Deleted early", (await _mona.Tasks.GetTaskAsync(early, Ct)).Name);
    }

    [Fact]
    public async Task Restoring_a_task_brings_back_its_subtasks_except_one_deleted_on_its_own_and_the_history_says_who_and_when()
    {
        long task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        long kept = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = task, Name = "Goes with it" }, Ct);
        long early = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = task, Name = "Deleted before" }, Ct);
        await _monaDeletion.DeleteTaskAsync(early, Ct);
        _workspace.Server.Clock.Advance(TimeSpan.FromHours(2));
        await _monaDeletion.DeleteTaskAsync(task, Ct);
        IReadOnlyList<DeletedItem> deleted = await _adminDeletion.GetDeletedAsync(Ct);
        Assert.Equal(["Deleted before", "Sketch the hero"], deleted.Select(item => item.Name).Order());
        Assert.Equal(["Mona Al-Saud"], deleted.Select(item => item.DeletedBy.Name).Distinct());
        Assert.Equal(HasanaServer.START.AddHours(2).AddDays(DeletionRetention.DAYS), deleted.Single(item => item.Name == "Sketch the hero").PurgeAt);

        await _adminDeletion.RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Task, Id = task }, Ct);

        TaskDetail restored = await _mona.Tasks.GetTaskAsync(task, Ct);
        Assert.Equal(["Goes with it"], restored.Subtasks.Select(row => row.Name));
        Assert.Equal(kept, restored.Subtasks.Single().Id);
        IReadOnlyList<ActivityView> history = await _workspace.Server.Api<ITaskActivityService>(_mona.Browser).GetActivityAsync(task, Ct);
        Assert.Contains(history, entry => entry.Kind == ActivityKind.TaskDeleted && entry.Actor.Name == "Mona Al-Saud" && entry.At == HasanaServer.START.AddHours(2));
        Assert.Contains(history, entry => entry.Kind == ActivityKind.TaskRestored && entry.Actor.Name == "Amal Admin");
    }

    [Fact]
    public async Task A_subtask_deleted_and_restored_is_recorded_on_its_parent()
    {
        long task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        long child = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = task, Name = "Pick colours" }, Ct);

        await _monaDeletion.DeleteTaskAsync(child, Ct);
        await _adminDeletion.RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Task, Id = child }, Ct);

        IReadOnlyList<ActivityView> history = await _workspace.Server.Api<ITaskActivityService>(_mona.Browser).GetActivityAsync(task, Ct);
        Assert.Contains(history, entry => entry.Kind == ActivityKind.SubtaskDeleted && entry.From == "Pick colours");
        Assert.Contains(history, entry => entry.Kind == ActivityKind.SubtaskRestored && entry.To == "Pick colours");
    }

    [Fact]
    public async Task Only_a_workspace_admin_sees_restores_and_purges_the_deleted_list()
    {
        long task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        await _monaDeletion.DeleteTaskAsync(task, Ct);
        DeletedItemForm form = new() { Kind = DeletedKind.Task, Id = task };

        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => _linaDeletion.GetDeletedAsync(Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => _monaDeletion.RestoreAsync(form, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => _linaDeletion.PurgeAsync(form, Ct));
    }

    [Fact]
    public async Task A_purged_task_is_gone_with_its_subtasks_and_cannot_be_restored()
    {
        long task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        long child = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = task, Name = "Pick colours" }, Ct);
        await _monaDeletion.DeleteTaskAsync(task, Ct);
        DeletedItemForm form = new() { Kind = DeletedKind.Task, Id = task };

        await _adminDeletion.PurgeAsync(form, Ct);

        Assert.Empty(await _adminDeletion.GetDeletedAsync(Ct));
        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.False(await db.Tasks.IgnoreQueryFilters().AnyAsync(item => item.Id == task || item.Id == child, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDeletedItem, () => _adminDeletion.PurgeAsync(form, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDeletedItem, () => _adminDeletion.RestoreAsync(form, Ct));
    }

    [Fact]
    public async Task A_purged_project_removes_what_went_with_it_and_a_task_it_owned_that_was_deleted_earlier()
    {
        long early = await _mona.QuickAddAsync(_project, "Deleted early");
        long late = await _mona.QuickAddAsync(_project, "Deleted with the project");
        await _monaDeletion.DeleteTaskAsync(early, Ct);
        await _linaDeletion.DeleteProjectAsync(_project, Ct);

        await _adminDeletion.PurgeAsync(new DeletedItemForm { Kind = DeletedKind.Project, Id = _project }, Ct);

        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.False(await db.Tasks.IgnoreQueryFilters().AnyAsync(item => item.Id == early || item.Id == late, Ct));
        Assert.False(await db.Projects.IgnoreQueryFilters().AnyAsync(item => item.Id == _project, Ct));
        Assert.Empty(await _adminDeletion.GetDeletedAsync(Ct));
    }

    [Fact]
    public async Task The_nightly_purge_removes_what_was_deleted_more_than_30_days_ago_and_keeps_the_rest()
    {
        long old = await _mona.QuickAddAsync(_project, "Old");
        long recent = await _mona.QuickAddAsync(_project, "Recent");
        await _monaDeletion.DeleteTaskAsync(old, Ct);
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(DeletionRetention.DAYS - 1));
        await _monaDeletion.DeleteTaskAsync(recent, Ct);
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(1) + TimeSpan.FromMinutes(1));
        _adminDeletion = DeletionOf(_workspace.Server.CreateSessionBrowser(_admin.Id));

        await using (AsyncServiceScope scope = _workspace.Server.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IPurges>().PurgeExpiredAsync(Ct);

        Assert.Equal(["Recent"], (await _adminDeletion.GetDeletedAsync(Ct)).Select(item => item.Name));
    }

    [Fact]
    public async Task A_deleted_task_is_not_listed_anywhere_it_was_read_and_its_comments_and_files_go_with_it()
    {
        long task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        ICommentService comments = _workspace.Server.Api<ICommentService>(_mona.Browser);
        long comment = await comments.AddCommentAsync(new NewCommentForm { TaskId = task, Body = "Looks good" }, Ct);
        long file = await new AttachmentCalls(_workspace, _mona).UploadAsync(new AttachmentPlace { TaskId = task }, "hero.png");
        await _monaDeletion.DeleteTaskAsync(task, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => comments.GetCommentsAsync(task, Ct));
        Assert.Equal(HttpStatusCode.NotFound, await new AttachmentCalls(_workspace, _mona).DownloadStatusAsync(file));
        DeletedItem[] rows = (await _adminDeletion.GetDeletedAsync(Ct)).ToArray();
        Assert.Equal([DeletedKind.Task], rows.Select(item => item.Kind));
        Assert.NotEqual(0, comment);
    }

    [Fact]
    public async Task An_admin_restores_a_comment_of_anyone_and_the_author_restores_their_own()
    {
        long task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        ICommentService monaComments = _workspace.Server.Api<ICommentService>(_mona.Browser);
        long mine = await monaComments.AddCommentAsync(new NewCommentForm { TaskId = task, Body = "Mine" }, Ct);
        long other = await monaComments.AddCommentAsync(new NewCommentForm { TaskId = task, Body = "Second" }, Ct);
        await monaComments.DeleteCommentAsync(mine, Ct);
        await monaComments.DeleteCommentAsync(other, Ct);

        IReadOnlyList<DeletedItem> deleted = await _adminDeletion.GetDeletedAsync(Ct);
        Assert.Equal(["Mine", "Second"], deleted.Select(item => item.Name).Order());
        await _adminDeletion.RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Comment, Id = mine }, Ct);
        await monaComments.RestoreCommentAsync(other, Ct);

        Assert.Equal(["<p>Mine</p>\n", "<p>Second</p>\n"], (await monaComments.GetCommentsAsync(task, Ct)).Where(view => !view.IsDeleted).Select(view => view.BodyHtml));
        Assert.Empty(await _adminDeletion.GetDeletedAsync(Ct));
    }

    [Fact]
    public async Task An_attachment_taken_off_is_kept_for_an_admin_to_restore_and_vanishes_from_every_view_meanwhile()
    {
        long task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        AttachmentCalls files = new(_workspace, _mona);
        long file = await files.UploadAsync(new AttachmentPlace { TaskId = task }, "hero.png");
        await files.Service.RemoveAsync(file, Ct);

        Assert.Empty((await _mona.Tasks.GetTaskAsync(task, Ct)).Attachments!);
        Assert.Equal(HttpStatusCode.NotFound, await files.DownloadStatusAsync(file));
        DeletedItem row = Assert.Single(await _adminDeletion.GetDeletedAsync(Ct));
        Assert.Equal((DeletedKind.Attachment, "hero.png", "Sketch the hero"), (row.Kind, row.Name, row.WithinName));

        await _adminDeletion.RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Attachment, Id = file }, Ct);

        Assert.Equal(["hero.png"], (await _mona.Tasks.GetTaskAsync(task, Ct)).Attachments!.Select(view => view.Name));
        Assert.Equal(HttpStatusCode.OK, await files.DownloadStatusAsync(file));
    }

    [Fact]
    public async Task A_purged_attachment_forgets_its_file()
    {
        long task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        AttachmentCalls files = new(_workspace, _mona);
        long file = await files.UploadAsync(new AttachmentPlace { TaskId = task }, "hero.png");
        await files.Service.RemoveAsync(file, Ct);

        await _adminDeletion.PurgeAsync(new DeletedItemForm { Kind = DeletedKind.Attachment, Id = file }, Ct);

        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.False(await db.Attachments.IgnoreQueryFilters().AnyAsync(item => item.Id == file, Ct));
    }

    [Fact]
    public async Task A_deleted_task_leaves_the_Inbox_of_its_assignee_and_returns_with_its_restore()
    {
        long task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        await _mona.AssignAsync(task, _omar.Id);
        IInboxService inbox = _workspace.Server.Api<IInboxService>(_omar.Browser);
        Assert.Single(await inbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct));

        await _monaDeletion.DeleteTaskAsync(task, Ct);
        Assert.Empty(await inbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct));

        await _adminDeletion.RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Task, Id = task }, Ct);
        Assert.Single(await inbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct));
    }

    [Fact]
    public async Task Removing_a_section_while_a_deleted_task_sits_in_it_keeps_the_task_and_restoring_it_shows_it_with_no_section()
    {
        long review = await _mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = _project, Name = "Review" }, Ct);
        long task = await _mona.QuickAddAsync(new QuickAddForm { ProjectId = _project, SectionId = review, Name = "Sketch the hero" });
        await _monaDeletion.DeleteTaskAsync(task, Ct);

        await _mona.Projects.RemoveSectionAsync(new RemoveSectionForm { OwnerId = _project, SectionId = review }, Ct);
        await _adminDeletion.RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Task, Id = task }, Ct);

        SectionView none = Assert.Single((await _mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _project }, Ct)).Sections);
        Assert.Equal(["Sketch the hero"], none.Tasks.Select(row => row.Name));
    }

    [Fact]
    public async Task A_subtask_added_while_its_parent_is_deleted_is_never_left_standing_under_it()
    {
        for (int attempt = 0; attempt < 10; attempt++)
        {
            long task = await _mona.QuickAddAsync(_project, $"Parent {attempt}");

            await Task.WhenAll(IgnoringRefusalAsync(() => _monaDeletion.DeleteTaskAsync(task, Ct)),
                IgnoringRefusalAsync(() => _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = task, Name = "Racing" }, Ct)));

            await using HasanaDbContext db = _workspace.OpenDatabase();
            Assert.False(await db.Tasks.AnyAsync(child => child.ParentId == task, Ct));
        }
    }

    private IDeletionService DeletionOf(TestWorkspace.Member member) => DeletionOf(member.Browser);

    private IDeletionService DeletionOf(CookieContainer browser) => _workspace.Server.Api<IDeletionService>(browser);

    private static async Task IgnoringRefusalAsync(Func<Task> call)
    {
        try
        {
            await call();
        }
        catch (RefusedException)
        {
        }
    }

    private async Task<int> CountNoticesAsync()
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        return await db.InboxItems.CountAsync(Ct);
    }
}
