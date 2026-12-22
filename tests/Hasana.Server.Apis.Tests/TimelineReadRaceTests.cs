using Hasana.Application.Projects;
using Hasana.Application.Tasks;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

public sealed class TimelineReadRaceTests(PostgresContainer postgres) : IAsyncLifetime
{
    /// <summary>The column only the read of the subtasks asks for, once the project's own tasks were read.</summary>
    private const string EXPANDED = "is_expanded";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly BeforeQuery _subtasksRead = new(EXPANDED);

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private long _artId;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres, builder =>
        {
            HasanaServer.WebOnly(builder);
            builder.ConfigureTestServices(services => services.ConfigureDbContext<HasanaDbContext>(options => options.AddInterceptors(_subtasksRead)));
        });
        _artId = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_artId, TeamRole.Member));
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_subtask_taken_off_the_project_while_its_Timeline_is_read_comes_back_once()
    {
        long owner = await _mona.CreateProjectAsync("Spring release", _artId);
        long project = await _mona.CreateProjectAsync("Winter release", _artId);
        long hero = await _mona.QuickAddAsync(owner, "Hero");
        long sketch = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = hero, Name = "Sketch" }, Ct);
        long ink = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = hero, Name = "Ink" }, Ct);
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = sketch, ProjectId = project }, Ct);
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = hero, ProjectId = project }, Ct);
        await _mona.Projects.ExpandSubtasksAsync(new ExpandSubtasksForm { ProjectId = project, TaskId = hero, IsExpanded = true }, Ct);
        _subtasksRead.Run(() => _mona.Homes.RemoveHomeAsync(new RemoveHomeForm { TaskId = sketch, ProjectId = project }, Ct));

        ProjectDetail timeline = await _mona.Projects.GetProjectAsync(
            new ProjectQuery { ProjectId = project, Filter = TaskFilter.All, ShouldReadDateRights = true, ShouldReadDependencies = true, ShouldReadSubtasks = true }, Ct);

        ParentTask parent = Assert.Single(timeline.Parents);
        Assert.Equal((1, true), (parent.SubtaskCount, parent.IsExpanded));
        Assert.Equal([sketch, hero, ink], timeline.Sections.SelectMany(section => section.Tasks).Concat(parent.Subtasks).Select(task => task.Id));
    }
}
