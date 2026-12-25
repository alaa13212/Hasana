using Hasana.Application.Tasks;
using Hasana.Domain.Teams;
using Hasana.Server.Apis.Tests.Extensions;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>How often an agent's change of the dependencies of a task reads the database.</summary>
public sealed class AgentDependencyQueryTests(PostgresContainer postgres) : QueryCountTestsBase(postgres)
{
    [Theory]
    [InlineData("BlockedBy")]
    [InlineData("Blocking")]
    public async Task Adding_and_removing_many_dependencies_read_as_often_as_one(string direction)
    {
        long art = await Workspace.CreateTeamAsync("Art");
        TestWorkspace.Member mona = await Workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        long project = await mona.CreateProjectAsync("Spring release", art);
        await using McpClient agent = await Workspace.Server.Agents.OpenMcpAsync((await Workspace.Server.Agents.ConnectAsync(mona.Browser)).AccessToken);
        await CountAsync(agent, 3);

        (int Added, int Removed) one = await CountAsync(agent, 1);
        (int Added, int Removed) many = await CountAsync(agent, 10);

        Assert.True(one is { Added: > 0, Removed: > 0 });
        Assert.Equal(one, many);

        async Task<(int Added, int Removed)> CountAsync(McpClient client, int count)
        {
            long taskId = await AddMineAsync("Ink the hero");
            List<object> links = [];
            for (int index = 0; index < count; index++)
                links.Add(new { otherTaskId = await AddMineAsync($"Step {index}"), direction });

            int added = await Queries.OfAsync(() => client.CallOkAsync("change_dependencies", new { change = new { taskId, add = links } }));
            Assert.Equal(count, await CountLinksAsync(taskId));
            int removed = await Queries.OfAsync(() => client.CallOkAsync("change_dependencies", new { change = new { taskId, remove = links } }));
            Assert.Equal(0, await CountLinksAsync(taskId));
            return (added, removed);
        }

        async Task<int> CountLinksAsync(long taskId)
        {
            TaskDependencies dependencies = (await mona.Tasks.GetTaskAsync(taskId, Ct)).Dependencies;
            return dependencies.BlockingTasks.Count + dependencies.BlockedTasks.Count;
        }

        async Task<long> AddMineAsync(string name)
        {
            long taskId = await mona.QuickAddAsync(project, name);
            await mona.AssignAsync(taskId, mona.Id);
            return taskId;
        }
    }
}
