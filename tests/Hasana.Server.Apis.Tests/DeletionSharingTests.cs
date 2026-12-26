using Hasana.Application.Attachments;
using Hasana.Application.Comments;
using Hasana.Application.Deletion;
using Hasana.Application.Forms;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Deletion;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Apis.Tests;

/// <summary>Deleting, restoring and purging tasks that several projects list, subtasks deleted on their own, and the races between them.</summary>
public sealed class DeletionSharingTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const int WAIT_ATTEMPTS = 300;

    private static readonly TimeSpan WAIT_STEP = TimeSpan.FromMilliseconds(100);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _admin = null!;
    private TestWorkspace.Member _lina = null!;
    private IDeletionService _monaDeletion = null!;
    private IDeletionService _linaDeletion = null!;
    private IDeletionService _adminDeletion = null!;
    private long _art;
    private long _a;
    private long _b;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        _admin = await _workspace.AddAdminAsync("Amal Admin");
        _monaDeletion = _workspace.Server.Api<IDeletionService>(_mona.Browser);
        _linaDeletion = _workspace.Server.Api<IDeletionService>(_lina.Browser);
        _adminDeletion = _workspace.Server.Api<IDeletionService>(_admin.Browser);
        _a = await _mona.CreateProjectAsync("Alpha", _art);
        _b = await _mona.CreateProjectAsync("Beta", _art);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_subtask_deleted_on_its_own_follows_its_parent_when_its_project_is_deleted_and_can_be_restored_and_survives_a_purge()
    {
        (long task, long child) = await SharedTaskWithDeletedChildAsync();

        await _linaDeletion.DeleteProjectAsync(_a, Ct);

        Assert.Equal(_b, await OwnerOfAsync(child));
        await RestoreAsync(DeletedKind.Task, child);
        Assert.Equal(_b, (await _mona.Tasks.GetTaskAsync(child, Ct)).ProjectId);
        await PurgeAsync(DeletedKind.Project, _a);
        Assert.True(await ExistsAsync(task));
        Assert.True(await ExistsAsync(child));
    }

    [Fact]
    public async Task A_subtask_deleted_on_its_own_follows_its_parent_when_the_parent_is_taken_off_its_project()
    {
        (long task, long child) = await SharedTaskWithDeletedChildAsync();

        await _mona.Homes.RemoveHomeAsync(new RemoveHomeForm { TaskId = task, ProjectId = _a }, Ct);

        Assert.Equal(_b, await OwnerOfAsync(child));
        await RestoreAsync(DeletedKind.Task, child);
        await _linaDeletion.DeleteProjectAsync(_a, Ct);
        Assert.Equal(_b, (await _mona.Tasks.GetTaskAsync(child, Ct)).ProjectId);
        await PurgeAsync(DeletedKind.Project, _a);
        Assert.True(await ExistsAsync(child));
    }

    [Fact]
    public async Task A_project_whose_task_was_taken_off_another_purges_with_a_subtask_deleted_on_its_own()
    {
        (long task, long child) = await SharedTaskWithDeletedChildAsync();
        await _mona.Homes.RemoveHomeAsync(new RemoveHomeForm { TaskId = task, ProjectId = _a }, Ct);

        await _linaDeletion.DeleteProjectAsync(_b, Ct);
        await PurgeAsync(DeletedKind.Project, _b);

        Assert.False(await ExistsAsync(task));
        Assert.False(await ExistsAsync(child));
    }

    [Fact]
    public async Task A_task_deleted_on_its_own_passes_to_the_project_that_still_lists_it_and_is_not_purged_with_its_old_project()
    {
        long task = await _mona.QuickAddAsync(_a, "Sketch");
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = _b }, Ct);
        await _monaDeletion.DeleteTaskAsync(task, Ct);

        await _linaDeletion.DeleteProjectAsync(_a, Ct);
        await PurgeAsync(DeletedKind.Project, _a);

        Assert.True(await ExistsAsync(task));
        Assert.Equal(_b, await OwnerOfAsync(task));
        await RestoreAsync(DeletedKind.Task, task);
        Assert.Equal(_b, (await _mona.Tasks.GetTaskAsync(task, Ct)).ProjectId);
    }

    [Fact]
    public async Task A_task_listed_in_two_deleted_projects_comes_back_with_the_first_one_restored_and_is_owned_by_the_project_that_owned_it()
    {
        long task = await SharedTaskAsync();
        await _linaDeletion.DeleteProjectAsync(_a, Ct);
        await _linaDeletion.DeleteProjectAsync(_b, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _mona.Tasks.GetTaskAsync(task, Ct));

        await RestoreAsync(DeletedKind.Project, _a);

        TaskDetail back = await _mona.Tasks.GetTaskAsync(task, Ct);
        Assert.Equal(_a, back.ProjectId);
        Assert.Equal([DeletedKind.Project], (await _adminDeletion.GetDeletedAsync(Ct)).Select(item => item.Kind));
        await PurgeAsync(DeletedKind.Project, _b);
        Assert.Equal(_a, (await _mona.Tasks.GetTaskAsync(task, Ct)).ProjectId);
    }

    [Fact]
    public async Task A_task_listed_in_two_deleted_projects_belongs_to_the_one_restored_first_until_the_one_that_owned_it_returns()
    {
        long task = await SharedTaskAsync();
        await _linaDeletion.DeleteProjectAsync(_a, Ct);
        await _linaDeletion.DeleteProjectAsync(_b, Ct);

        await RestoreAsync(DeletedKind.Project, _b);
        Assert.Equal(_b, (await _mona.Tasks.GetTaskAsync(task, Ct)).ProjectId);
        await RestoreAsync(DeletedKind.Project, _a);

        Assert.Equal(_a, (await _mona.Tasks.GetTaskAsync(task, Ct)).ProjectId);
    }

    [Fact]
    public async Task A_task_listed_in_three_projects_is_owned_by_the_first_after_two_deletions_and_both_restores_in_any_order()
    {
        long c = await _mona.CreateProjectAsync("Gamma", _art);
        long task = await SharedTaskAsync();
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = c }, Ct);
        await _linaDeletion.DeleteProjectAsync(_a, Ct);
        await _linaDeletion.DeleteProjectAsync(_b, Ct);
        Assert.Equal(c, (await _mona.Tasks.GetTaskAsync(task, Ct)).ProjectId);

        await RestoreAsync(DeletedKind.Project, _a);
        await RestoreAsync(DeletedKind.Project, _b);

        Assert.Equal(_a, (await _mona.Tasks.GetTaskAsync(task, Ct)).ProjectId);
    }

    [Fact]
    public async Task Purging_one_of_two_deleted_projects_leaves_the_task_to_the_other_until_it_is_purged_too()
    {
        long task = await SharedTaskAsync();
        long child = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = task, Name = "Pick" }, Ct);
        await _linaDeletion.DeleteProjectAsync(_a, Ct);
        await _linaDeletion.DeleteProjectAsync(_b, Ct);

        await PurgeAsync(DeletedKind.Project, _b);

        Assert.True(await ExistsAsync(task));
        Assert.Equal(_a, await OwnerOfAsync(child));
        Assert.Equal([DeletedKind.Project], (await _adminDeletion.GetDeletedAsync(Ct)).Select(item => item.Kind));
        await RestoreAsync(DeletedKind.Project, _a);
        Assert.Equal(["Pick"], (await _mona.Tasks.GetTaskAsync(task, Ct)).Subtasks.Select(row => row.Name));
        await _linaDeletion.DeleteProjectAsync(_a, Ct);
        await PurgeAsync(DeletedKind.Project, _a);
        Assert.False(await ExistsAsync(task));
        Assert.False(await ExistsAsync(child));
    }

    [Fact]
    public async Task Purging_the_project_that_owns_a_task_passes_it_to_another_deleted_project_that_lists_it()
    {
        long task = await SharedTaskAsync();
        await _linaDeletion.DeleteProjectAsync(_a, Ct);
        await _linaDeletion.DeleteProjectAsync(_b, Ct);

        await PurgeAsync(DeletedKind.Project, _b);
        await RestoreAsync(DeletedKind.Project, _a);

        Assert.Equal(_a, (await _mona.Tasks.GetTaskAsync(task, Ct)).ProjectId);
    }

    [Fact]
    public async Task A_task_owned_by_a_deleted_project_that_a_restored_project_lists_can_be_restored_there()
    {
        long task = await SharedTaskAsync();
        await _monaDeletion.DeleteTaskAsync(task, Ct);
        await _linaDeletion.DeleteProjectAsync(_b, Ct);
        await _linaDeletion.DeleteProjectAsync(_a, Ct);

        await RestoreAsync(DeletedKind.Project, _b);
        await RestoreAsync(DeletedKind.Task, task);

        Assert.Equal(_b, (await _mona.Tasks.GetTaskAsync(task, Ct)).ProjectId);
    }

    [Fact]
    public async Task A_subtask_restored_while_its_parent_is_deleted_is_never_left_standing_under_it()
    {
        for (int attempt = 0; attempt < 15; attempt++)
        {
            long task = await _mona.QuickAddAsync(_a, $"Parent {attempt}");
            long child = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = task, Name = "Racing" }, Ct);
            await _monaDeletion.DeleteTaskAsync(child, Ct);

            await Task.WhenAll(IgnoringRefusalAsync(() => _monaDeletion.DeleteTaskAsync(task, Ct)),
                IgnoringRefusalAsync(() => _adminDeletion.RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Task, Id = child }, Ct)));

            await using HasanaDbContext db = _workspace.OpenDatabase();
            Assert.False(await db.Tasks.AnyAsync(item => item.Id == child, Ct) && !await db.Tasks.AnyAsync(item => item.Id == task, Ct));
        }
    }

    [Fact]
    public async Task Two_projects_sharing_a_task_deleted_at_the_same_time_never_leave_a_live_task_owned_by_a_deleted_project()
    {
        for (int attempt = 0; attempt < 15; attempt++)
        {
            long first = await _mona.CreateProjectAsync($"First {attempt}", _art);
            long second = await _mona.CreateProjectAsync($"Second {attempt}", _art);
            long task = await _mona.QuickAddAsync(first, "Shared");
            await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = second }, Ct);

            await Task.WhenAll(IgnoringRefusalAsync(() => _linaDeletion.DeleteProjectAsync(first, Ct)),
                IgnoringRefusalAsync(() => _linaDeletion.DeleteProjectAsync(second, Ct)));

            await using HasanaDbContext db = _workspace.OpenDatabase();
            Assert.False(await db.Tasks.AnyAsync(item => item.Id == task, Ct));
            Assert.Equal(2, await db.Projects.IgnoreQueryFilters().CountAsync(project => (project.Id == first || project.Id == second) && project.DeletedAt != null, Ct));
        }
    }

    [Fact]
    public async Task A_task_restored_while_it_is_being_purged_is_never_purged()
    {
        long task = await _mona.QuickAddAsync(_a, "Sketch");
        await _monaDeletion.DeleteTaskAsync(task, Ct);

        await PurgeWhileRestoredAsync(new RestoreRace(new DeletedItemForm { Kind = DeletedKind.Task, Id = task }, db => db.Database.ExecuteSqlAsync($"SELECT 1 FROM tasks WHERE id = {task} FOR UPDATE", Ct),
            db => db.Database.ExecuteSqlAsync($"UPDATE tasks SET deleted_at = NULL, deleted_by_id = NULL WHERE id = {task}", Ct)));

        Assert.Equal("Sketch", (await _mona.Tasks.GetTaskAsync(task, Ct)).Name);
    }

    [Fact]
    public async Task A_project_restored_while_it_is_being_purged_is_never_purged()
    {
        long task = await _mona.QuickAddAsync(_a, "Sketch");
        await _linaDeletion.DeleteProjectAsync(_a, Ct);

        await PurgeWhileRestoredAsync(new RestoreRace(new DeletedItemForm { Kind = DeletedKind.Project, Id = _a }, db => db.Database.ExecuteSqlAsync($"SELECT 1 FROM projects WHERE id = {_a} FOR UPDATE", Ct),
            db => db.Database.ExecuteSqlAsync($"UPDATE projects SET deleted_at = NULL, deleted_by_id = NULL WHERE id = {_a}", Ct)));

        Assert.True(await ExistsAsync(task));
        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.True(await db.Projects.AnyAsync(project => project.Id == _a, Ct));
    }

    [Fact]
    public async Task A_comment_restored_while_it_is_being_purged_is_never_purged()
    {
        long task = await _mona.QuickAddAsync(_a, "Sketch");
        ICommentService comments = _workspace.Server.Api<ICommentService>(_mona.Browser);
        long comment = await comments.AddCommentAsync(new NewCommentForm { TaskId = task, Body = "Looks good" }, Ct);
        await comments.DeleteCommentAsync(comment, Ct);

        await PurgeWhileRestoredAsync(new RestoreRace(new DeletedItemForm { Kind = DeletedKind.Comment, Id = comment }, db => db.Database.ExecuteSqlAsync($"SELECT 1 FROM tasks WHERE id = {task} FOR UPDATE", Ct),
            db => db.Database.ExecuteSqlAsync($"UPDATE comments SET deleted_at = NULL, deleted_by_id = NULL WHERE id = {comment}", Ct)));

        Assert.Contains(await comments.GetCommentsAsync(task, Ct), view => view.Id == comment && !view.IsDeleted);
    }

    [Fact]
    public async Task An_attachment_restored_while_it_is_being_purged_is_never_purged()
    {
        long task = await _mona.QuickAddAsync(_a, "Sketch");
        IAttachmentService attachments = _workspace.Server.Api<IAttachmentService>(_mona.Browser);
        long attachment = await attachments.AddLinkAsync(new NewLinkForm { Place = new AttachmentPlace { TaskId = task }, Url = "https://drive.example/hero" }, Ct);
        await attachments.RemoveAsync(attachment, Ct);

        await PurgeWhileRestoredAsync(new RestoreRace(new DeletedItemForm { Kind = DeletedKind.Attachment, Id = attachment }, db => db.Database.ExecuteSqlAsync($"SELECT 1 FROM tasks WHERE id = {task} FOR UPDATE", Ct),
            db => db.Database.ExecuteSqlAsync($"UPDATE attachments SET deleted_at = NULL, deleted_by_id = NULL WHERE id = {attachment}", Ct)));

        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.True(await db.Attachments.AnyAsync(row => row.Id == attachment && row.DeletedAt == null, Ct));
    }

    [Fact]
    public async Task A_form_restored_while_it_is_being_purged_is_never_purged()
    {
        IFormService forms = _workspace.Server.Api<IFormService>(_lina.Browser);
        long form = await forms.CreateFormAsync(new NewFormForm { ProjectId = _a, Name = "Banner request" }, Ct);
        await forms.DeleteFormAsync(form, Ct);

        await PurgeWhileRestoredAsync(new RestoreRace(new DeletedItemForm { Kind = DeletedKind.Form, Id = form }, db => db.Database.ExecuteSqlAsync($"SELECT 1 FROM projects WHERE id = {_a} FOR UPDATE", Ct),
            db => db.Database.ExecuteSqlAsync($"UPDATE forms SET deleted_at = NULL, deleted_by_id = NULL WHERE id = {form}", Ct)));

        Assert.Equal(form, Assert.Single((await forms.GetFormsAsync(_a, Ct)).Forms).Id);
    }

    [Fact]
    public async Task A_project_template_restored_while_it_is_being_purged_is_never_purged()
    {
        IProjectTemplateService templates = _workspace.Server.Api<IProjectTemplateService>(_mona.Browser);
        long template = await templates.CreateTemplateAsync(new NewProjectTemplateForm { Name = "Campaign", TeamId = _art }, Ct);
        await templates.DeleteTemplateAsync(template, Ct);

        await PurgeWhileRestoredAsync(new RestoreRace(new DeletedItemForm { Kind = DeletedKind.ProjectTemplate, Id = template },
            db => db.Database.ExecuteSqlAsync($"SELECT 1 FROM project_templates WHERE id = {template} FOR UPDATE", Ct),
            db => db.Database.ExecuteSqlAsync($"UPDATE project_templates SET deleted_at = NULL, deleted_by_id = NULL WHERE id = {template}", Ct)));

        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.True(await db.ProjectTemplates.AnyAsync(item => item.Id == template, Ct));
    }

    [Fact]
    public async Task The_nightly_purge_skips_what_was_restored_while_it_ran()
    {
        long task = await _mona.QuickAddAsync(_a, "Sketch");
        await _monaDeletion.DeleteTaskAsync(task, Ct);
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(31));

        await using HasanaDbContext db = _workspace.OpenDatabase();
        await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(Ct);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM tasks WHERE id = {task} FOR UPDATE", Ct);
        Task purge = PurgeExpiredAsync();
        await WaitForBlockedStatementAsync();
        await db.Database.ExecuteSqlAsync($"UPDATE tasks SET deleted_at = NULL, deleted_by_id = NULL WHERE id = {task}", Ct);
        await transaction.CommitAsync(Ct);
        await purge;

        ITaskService tasks = _workspace.Server.Api<ITaskService>(_workspace.Server.CreateSessionBrowser(_mona.Id));
        Assert.Equal("Sketch", (await tasks.GetTaskAsync(task, Ct)).Name);
    }

    [Fact]
    public async Task One_item_the_nightly_purge_cannot_remove_does_not_stop_the_rest_and_is_logged_with_its_kind_and_id()
    {
        long poison = await _mona.QuickAddAsync(_a, "Poison");
        long fine = await _mona.QuickAddAsync(_a, "Fine");
        long project = await _mona.CreateProjectAsync("Gone", _art);
        await _monaDeletion.DeleteTaskAsync(poison, Ct);
        await _monaDeletion.DeleteTaskAsync(fine, Ct);
        await _linaDeletion.DeleteProjectAsync(project, Ct);
        await using (HasanaDbContext setup = _workspace.OpenDatabase())
        {
            await setup.Database.ExecuteSqlAsync($"CREATE FUNCTION refuse_poison() RETURNS trigger AS $$ BEGIN IF OLD.name = 'Poison' THEN RAISE EXCEPTION 'poisoned'; END IF; RETURN OLD; END $$ LANGUAGE plpgsql", Ct);
            await setup.Database.ExecuteSqlAsync($"CREATE TRIGGER refuse_poison BEFORE DELETE ON tasks FOR EACH ROW EXECUTE FUNCTION refuse_poison()", Ct);
        }

        ListLogger<PurgeWorker> logger = new();
        FakeTimeProvider clock = _workspace.Server.Clock;
        clock.Advance(TimeSpan.FromDays(31));
        PurgeWorker worker = new(_workspace.Server.Services.GetRequiredService<IServiceScopeFactory>(), clock, logger);
        await worker.StartAsync(Ct);
        try
        {
            await WaitUntilAsync(async () =>
            {
                await using HasanaDbContext db = _workspace.OpenDatabase();
                return !await db.Tasks.IgnoreQueryFilters().AnyAsync(item => item.Id == fine, Ct) && !await db.Projects.IgnoreQueryFilters().AnyAsync(item => item.Id == project, Ct)
                       && logger.Messages.Any(message => message.Contains(poison.ToString()));
            }, () => clock.Advance(TimeSpan.FromHours(24)));
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
            await using HasanaDbContext cleanup = _workspace.OpenDatabase();
            await cleanup.Database.ExecuteSqlAsync($"DROP TRIGGER refuse_poison ON tasks", CancellationToken.None);
        }

        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.True(await db.Tasks.IgnoreQueryFilters().AnyAsync(item => item.Id == poison, Ct));
        Assert.Contains(logger.Messages, message => message.Contains("Task") && message.Contains(poison.ToString()));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task A_subtask_listed_in_another_project_comes_back_with_its_parent_and_never_with_the_other_project(bool isParentDeletedFirst, bool isBetaRestoredFirst)
    {
        (long parent, long sub) = await SubtaskListedInBetaAsync();
        if (isParentDeletedFirst)
            await _monaDeletion.DeleteTaskAsync(parent, Ct);

        await _linaDeletion.DeleteProjectAsync(_a, Ct);
        await _linaDeletion.DeleteProjectAsync(_b, Ct);
        await RestoreAsync(DeletedKind.Project, isBetaRestoredFirst ? _b : _a);
        await AssertSubtasksFollowTheirParentsAsync();
        if (isBetaRestoredFirst)
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _mona.Tasks.GetTaskAsync(sub, Ct));

        await RestoreAsync(DeletedKind.Project, isBetaRestoredFirst ? _a : _b);
        if (isParentDeletedFirst)
            await RestoreAsync(DeletedKind.Task, parent);

        await AssertSubtasksFollowTheirParentsAsync();
        Assert.Equal(_a, (await _mona.Tasks.GetTaskAsync(sub, Ct)).ProjectId);
        Assert.Equal(_a, (await _mona.Tasks.GetTaskAsync(parent, Ct)).ProjectId);
        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.True(await db.TaskHomes.AnyAsync(home => home.TaskId == sub && home.ProjectId == _b, Ct));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_subtask_listed_in_another_project_does_not_stop_its_parents_project_from_being_purged(bool isNightly)
    {
        (long parent, long sub) = await SubtaskListedInBetaAsync();
        await _linaDeletion.DeleteProjectAsync(_a, Ct);
        await _linaDeletion.DeleteProjectAsync(_b, Ct);
        await RestoreAsync(DeletedKind.Project, _b);

        if (isNightly)
        {
            _workspace.Server.Clock.Advance(TimeSpan.FromDays(31));
            await PurgeExpiredAsync();
        }
        else
            await PurgeAsync(DeletedKind.Project, _a);

        Assert.False(await ExistsAsync(parent));
        Assert.False(await ExistsAsync(sub));
        await AssertSubtasksFollowTheirParentsAsync();
    }

    private async Task<(long Parent, long Sub)> SubtaskListedInBetaAsync()
    {
        long parent = await _mona.QuickAddAsync(_a, "Parent");
        long sub = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parent, Name = "Sub" }, Ct);
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = sub, ProjectId = _b }, Ct);
        return (parent, sub);
    }

    private async Task AssertSubtasksFollowTheirParentsAsync()
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.False(await db.Tasks.IgnoreQueryFilters().AnyAsync(task => task.Parent != null && task.Parent.ProjectId != task.ProjectId, Ct));
    }

    private async Task<long> SharedTaskAsync()
    {
        long task = await _mona.QuickAddAsync(_a, "Shared");
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = _b }, Ct);
        return task;
    }

    private async Task<(long Task, long Child)> SharedTaskWithDeletedChildAsync()
    {
        long task = await SharedTaskAsync();
        long child = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = task, Name = "Deleted child" }, Ct);
        await _monaDeletion.DeleteTaskAsync(child, Ct);
        return (task, child);
    }

    private Task RestoreAsync(DeletedKind kind, long id) => _adminDeletion.RestoreAsync(new DeletedItemForm { Kind = kind, Id = id }, Ct);

    private Task PurgeAsync(DeletedKind kind, long id) => _adminDeletion.PurgeAsync(new DeletedItemForm { Kind = kind, Id = id }, Ct);

    private async Task<long> OwnerOfAsync(long taskId)
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        return await db.Tasks.IgnoreQueryFilters().Where(task => task.Id == taskId).Select(task => task.ProjectId).SingleAsync(Ct);
    }

    private async Task<bool> ExistsAsync(long taskId)
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        return await db.Tasks.IgnoreQueryFilters().AnyAsync(task => task.Id == taskId, Ct);
    }

    private async Task PurgeWhileRestoredAsync(RestoreRace race)
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(Ct);
        await race.HoldRows(db);
        Task purge = IgnoringRefusalAsync(() => _adminDeletion.PurgeAsync(race.Form, Ct));
        await WaitForBlockedStatementAsync();
        await race.Restore(db);
        await transaction.CommitAsync(Ct);
        await purge;
    }

    private async Task PurgeExpiredAsync()
    {
        await using AsyncServiceScope scope = _workspace.Server.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IPurges>().PurgeExpiredAsync(Ct);
    }

    private async Task WaitForBlockedStatementAsync()
    {
        await WaitUntilAsync(async () =>
        {
            await using HasanaDbContext db = _workspace.OpenDatabase();
            return await db.Database.SqlQueryRaw<int>("SELECT count(*)::int AS \"Value\" FROM pg_stat_activity WHERE wait_event_type = 'Lock' AND datname = current_database()").SingleAsync(Ct) > 0;
        }, () => { });
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> isDone, Action poke)
    {
        for (int attempt = 0; !await isDone(); attempt++)
        {
            Assert.True(attempt < WAIT_ATTEMPTS, "Waited too long");
            poke();
            await Task.Delay(WAIT_STEP, TimeProvider.System, Ct);
        }
    }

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

    private sealed record RestoreRace(DeletedItemForm Form, Func<HasanaDbContext, Task> HoldRows, Func<HasanaDbContext, Task> Restore);
}
