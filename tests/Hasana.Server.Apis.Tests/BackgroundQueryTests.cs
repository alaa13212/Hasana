using Hasana.Application.Deletion;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Rules;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>What the background work on one task among many asks of the database.</summary>
public sealed class BackgroundQueryTests(PostgresContainer postgres) : QueryCountTestsBase(postgres)
{
    [Fact]
    public async Task Since_when_a_task_stands_for_its_Rules_is_read_from_its_own_history_and_that_of_the_tasks_above()
    {
        (TestWorkspace.Member mona, long project) = await StartAsync();
        long part = await AddPartAsync(mona, await mona.QuickAddAsync(project, "Sketch the hero"));
        await using AsyncServiceScope scope = Workspace.Server.Services.CreateAsyncScope();
        HasanaDbContext db = scope.ServiceProvider.GetRequiredService<HasanaDbContext>();
        TaskItem task = await db.Tasks.SingleAsync(item => item.Id == part, Ct);

        await Queries.OfAsync(() => RuleDayStanding.ReadAsync(db, task, Ct));

        Assert.Equal(1, Queries.OfText("task_activities AS "));
        Assert.Empty(await Queries.WholeReadsAsync(Workspace.Server.Database, "task_activities"));
    }

    [Fact]
    public async Task Deleting_a_task_forever_finds_its_subtasks_at_any_depth_without_going_through_every_task()
    {
        (TestWorkspace.Member mona, long project) = await StartAsync();
        long task = await mona.QuickAddAsync(project, "Sketch the hero");
        long part = await AddPartAsync(mona, await AddPartAsync(mona, task));
        long other = await mona.QuickAddAsync(project, "Ink the hero");
        IDeletionService deletion = Workspace.Server.Api<IDeletionService>(Workspace.Admin.Browser);
        await deletion.DeleteTaskAsync(task, Ct);

        await Queries.OfAsync(() => deletion.PurgeAsync(new DeletedItemForm { Kind = DeletedKind.Task, Id = task }, Ct));

        Assert.Empty(await Queries.WholeReadsAsync(Workspace.Server.Database, "task_ancestors"));
        Assert.Empty(await Queries.WholeReadsAsync(Workspace.Server.Database, "tasks"));
        await using HasanaDbContext db = Workspace.OpenDatabase();
        Assert.Equal([other], await db.Tasks.IgnoreQueryFilters().Where(item => item.Id == task || item.Id == part || item.Id == other).Select(item => item.Id).ToListAsync(Ct));
    }

    private static Task<long> AddPartAsync(TestWorkspace.Member member, long parentId) => member.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parentId, Name = "Part" }, Ct);

    /// <summary>Adds the team, its lead Mona and her project.</summary>
    private async Task<(TestWorkspace.Member Mona, long Project)> StartAsync()
    {
        long team = await Workspace.CreateTeamAsync("Art");
        TestWorkspace.Member mona = await Workspace.AddPersonToAsync("Mona Al-Saud", (team, TeamRole.Lead));
        return (mona, await mona.CreateProjectAsync("Spring release", team));
    }
}
