using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Inbox;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Apis.Tests;

public sealed class NewTaskTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtTeamCast _cast = null!;

    public async ValueTask InitializeAsync() => _cast = await ArtTeamCast.StartAsync(postgres, new DateOnly(2026, 12, 14));

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task A_task_made_as_ones_own_is_its_makers_with_no_dates_and_tells_nobody()
    {
        TaskDetail task = await CreateAsync(_cast.Mona, isOwn: true);

        Assert.Equal(("Sketch the hero", WorkStatus.ToDo, _cast.ProjectId, _cast.Mona.Id, _cast.ArtId, null), (task.Name, task.Status, task.ProjectId, task.Assignee?.Id, task.AssigneeTeam?.Id, task.DueDate));
        Assert.Equal(0, await _cast.Workspace.ToldAsync(_cast.Mona, NoticeKind.Assigned));
    }

    [Fact]
    public async Task A_task_not_made_as_ones_own_has_no_assignee() => Assert.Null((await CreateAsync(_cast.Mona, isOwn: false)).Assignee);

    [Fact]
    public async Task Whoever_may_not_assign_themselves_still_makes_the_task_and_nobody_has_it()
    {
        await _cast.Sami.Teams.ChangePoliciesAsync(new TeamPoliciesForm { TeamId = _cast.ArtId, IsLeadOnly = true, DispatcherIds = null }, Ct);

        TaskDetail task = await CreateAsync(_cast.Mona, isOwn: true);

        Assert.Null(task.Assignee);
        Assert.Null(task.AssigneeTeam);
    }

    [Fact]
    public async Task It_needs_a_name_a_project_and_the_right_to_work_on_it()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingTaskName, () => _cast.Mona.Tasks.CreateTaskAsync(new NewTaskForm { ProjectId = _cast.ProjectId, Name = " " }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingProject, () => _cast.Mona.Tasks.CreateTaskAsync(new NewTaskForm { Name = "Sketch" }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => CreateAsync(_cast.Omar, isOwn: false));
    }

    private async Task<TaskDetail> CreateAsync(TestWorkspace.Member maker, bool isOwn)
    {
        long id = await maker.Tasks.CreateTaskAsync(new NewTaskForm { ProjectId = _cast.ProjectId, Name = " Sketch the hero ", IsOwnWhereAllowed = isOwn }, Ct);
        return await maker.Tasks.GetTaskAsync(id, Ct);
    }
}
