using Hasana.Application.Deletion;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Deletion;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>Deleting, restoring and purging tasks that several projects list, subtasks deleted on their own, and the races between them.</summary>
public sealed class DeletionSharingTests(PostgresContainer postgres) : IAsyncLifetime
{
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
        _workspace = await TestWorkspace.StartAloneAsync(postgres);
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

    private async Task PurgeExpiredAsync()
    {
        await using AsyncServiceScope scope = _workspace.Server.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IPurges>().PurgeExpiredAsync(Ct);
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
}
