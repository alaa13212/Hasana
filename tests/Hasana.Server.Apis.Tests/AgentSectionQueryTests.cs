using Hasana.Application.Agents;
using Hasana.Domain.Agents;
using Hasana.Domain.Teams;
using Hasana.Server.Apis.Tests.Extensions;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>How often an agent's change of the sections of a project reads them.</summary>
public sealed class AgentSectionQueryTests(PostgresContainer postgres) : QueryCountTestsBase(postgres)
{
    [Fact]
    public async Task Sections_are_read_once_however_many_are_renamed_added_and_moved()
    {
        long art = await Workspace.CreateTeamAsync("Art");
        TestWorkspace.Member mona = await Workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        long projectId = await mona.CreateProjectAsync("Spring release", art);
        await using McpClient agent = await Workspace.Server.Agents.OpenMcpAsync((await Workspace.Server.Agents.ConnectAsync(mona.Browser, AgentAccess.ReadAndChange)).AccessToken);
        IReadOnlyList<AgentNamed> sections = await ChangeAsync(agent, new { projectId, add = Enumerable.Range(1, 10).Select(number => $"Section {number}") });

        IReadOnlyList<AgentNamed> changed = [];
        await Queries.OfAsync(async () => changed = await ChangeAsync(agent, new
        {
            projectId,
            rename = sections.Select(section => new { sectionId = section.Id, name = $"{section.Name} again" }),
            add = Enumerable.Range(11, 10).Select(number => $"Section {number}"),
            move = sections.Select(section => new { sectionId = section.Id, place = new { isAtStart = true } }),
        }));

        Assert.Equal(1, Queries.OfTable("sections"));
        Assert.Equal([.. Enumerable.Range(1, 10).Reverse().Select(number => $"Section {number} again"), .. Enumerable.Range(11, 10).Select(number => $"Section {number}")], changed.Select(section => section.Name));
    }

    private static async Task<IReadOnlyList<AgentNamed>> ChangeAsync(McpClient agent, object change) => (await agent.ReadAsync<AgentPage<AgentNamed>>("change_sections", new { change })).Items;
}
