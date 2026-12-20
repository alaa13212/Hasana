using Hasana.Application.Agents;
using Hasana.Application.Portfolios;
using Hasana.Domain.Agents;
using Hasana.Domain.Teams;
using Hasana.Server.Apis.Tests.Extensions;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Hasana.Server.Apis.Tests;

/// <summary>The tools an agent reads portfolios and changes what they list with, driven through the MCP endpoint.</summary>
public sealed class AgentPortfolioToolTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _omar = null!;
    private long _project;
    private long _portfolio;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres);
        long art = await _workspace.CreateTeamAsync("Art");
        TestWorkspace.Member lina = await _workspace.AddPersonToAsync("Lina Haddad", (art, TeamRole.Lead));
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
        _project = await _mona.CreateProjectAsync("Spring release", art);
        _portfolio = await _workspace.Server.Api<IPortfolioService>(lina.Browser).CreatePortfolioAsync(new NewPortfolioForm { Name = "Launches", TeamId = art }, Ct);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task An_agent_lists_a_project_in_a_portfolio_and_reads_it_back_as_its_person_could()
    {
        await using McpClient agent = await OpenAsync(_mona);

        await agent.CallOkAsync("update_portfolio", new { change = new { portfolioId = _portfolio, addedProjectIds = new[] { _project } } });
        AgentPage<PortfolioSummary> listed = await agent.ReadAsync<AgentPage<PortfolioSummary>>("list_portfolios", new { });
        PortfolioDetail read = await agent.ReadAsync<PortfolioDetail>("get_portfolio", new { portfolioId = _portfolio });

        Assert.Equal(["Launches"], listed.Items.Select(item => item.Name));
        Assert.Equal(("Spring release", 0), (Assert.Single(read.Projects).Name, read.Projects[0].Headline.TaskCount));
    }

    [Fact]
    public async Task A_read_only_connection_and_a_person_who_may_not_change_the_portfolio_are_refused_and_no_tool_creates_or_sets_one_up()
    {
        await using McpClient reader = await OpenAsync(_mona, AgentAccess.ReadOnly);
        await using McpClient outsider = await OpenAsync(_omar);
        Dictionary<string, object?> change = McpClientCalls.Args(new { change = new { portfolioId = _portfolio, addedProjectIds = new[] { _project } } });

        CallToolResult readOnly = await reader.CallToolAsync("update_portfolio", change, cancellationToken: Ct);
        CallToolResult notAllowed = await outsider.CallToolAsync("update_portfolio", change, cancellationToken: Ct);

        Assert.Equal(("Refused: AgentIsReadOnly.", "Refused: PortfolioChangeNotAllowed."), (TextOf(readOnly), TextOf(notAllowed)));
        IList<McpClientTool> tools = await outsider.ListToolsAsync(cancellationToken: Ct);
        Assert.Equal(["get_portfolio", "list_portfolios", "update_portfolio"], tools.Select(tool => tool.Name).Where(name => name.Contains("portfolio")).Order());
    }

    private async Task<McpClient> OpenAsync(TestWorkspace.Member person, AgentAccess access = AgentAccess.ReadAndChange) =>
        await _workspace.Server.Agents.OpenMcpAsync((await _workspace.Server.Agents.ConnectAsync(person.Browser, access)).AccessToken);

    private static string TextOf(CallToolResult result) => string.Concat(result.Content.OfType<TextContentBlock>().Select(block => block.Text));
}
