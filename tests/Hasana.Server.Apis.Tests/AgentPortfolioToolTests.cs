using Hasana.Application.Agents;
using Hasana.Application.Portfolios;
using Hasana.Domain.Agents;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Hasana.Server.Apis.Tests;

/// <summary>The tools an agent reads portfolios and changes what they list with, driven through the MCP endpoint.</summary>
public sealed class AgentPortfolioToolTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _omar = null!;
    private long _art;
    private long _project;
    private long _portfolio;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
        _project = await _mona.CreateProjectAsync("Spring release", _art);
        _portfolio = await _workspace.Server.Api<IPortfolioService>(_lina.Browser).CreatePortfolioAsync(new NewPortfolioForm { Name = "Launches", TeamId = _art }, Ct);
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
    public async Task An_agent_nests_a_portfolio_and_reads_its_row_with_its_rollup_and_the_count_of_hidden_items()
    {
        IPortfolioService portfolios = _workspace.Server.Api<IPortfolioService>(_lina.Browser);
        long programme = await portfolios.CreatePortfolioAsync(new NewPortfolioForm { Name = "Programme", TeamId = _art }, Ct);
        long hidden = await portfolios.CreatePortfolioAsync(new NewPortfolioForm { Name = "Board only", TeamId = _art, Visibility = ItemVisibility.Private }, Ct);
        await portfolios.ChangeItemsAsync(new PortfolioItemsForm { PortfolioId = _portfolio, AddedProjectIds = [_project] }, Ct);
        await using McpClient member = await OpenAsync(_mona);
        await using McpClient outsider = await OpenAsync(_omar);

        await member.CallOkAsync("update_portfolio", new { change = new { portfolioId = programme, addedPortfolioIds = new[] { _portfolio, hidden } } });
        PortfolioDetail read = await outsider.ReadAsync<PortfolioDetail>("get_portfolio", new { portfolioId = programme });

        NestedPortfolioRow row = Assert.Single(read.Portfolios);
        Assert.Equal(("Launches", new PortfolioRollup(0, 0, 0, null), 1), (row.Name, row.Rollup, read.HiddenItemCount));
    }

    [Fact]
    public async Task A_read_only_connection_and_a_person_who_may_not_change_the_portfolio_are_refused_and_no_tool_sets_one_up_or_asks_for_or_grants_access()
    {
        await using McpClient reader = await OpenAsync(_mona, AgentAccess.ReadOnly);
        await using McpClient outsider = await OpenAsync(_omar);
        Dictionary<string, object?> change = McpClientCalls.Args(new { change = new { portfolioId = _portfolio, addedProjectIds = new[] { _project } } });

        CallToolResult readOnly = await reader.CallToolAsync("update_portfolio", change, cancellationToken: Ct);
        CallToolResult notAllowed = await outsider.CallToolAsync("update_portfolio", change, cancellationToken: Ct);

        Assert.Equal(("Refused: AgentIsReadOnly.", "Refused: PortfolioChangeNotAllowed."), (TextOf(readOnly), TextOf(notAllowed)));
        IList<McpClientTool> tools = await outsider.ListToolsAsync(cancellationToken: Ct);
        Assert.Equal(["get_portfolio", "list_portfolios", "update_portfolio"], tools.Select(tool => tool.Name).Where(name => name.Contains("portfolio")).Order());
        Assert.DoesNotContain(tools, tool => tool.Name.Contains("access") || tool.Name.Contains("grant"));
    }

    [Fact]
    public async Task Get_project_names_the_portfolios_listing_it_that_the_agents_person_may_read()
    {
        IPortfolioService portfolios = _workspace.Server.Api<IPortfolioService>(_lina.Browser);
        long hidden = await portfolios.CreatePortfolioAsync(new NewPortfolioForm { Name = "Board only", TeamId = _art, Visibility = ItemVisibility.Private }, Ct);
        await portfolios.ChangeItemsAsync(new PortfolioItemsForm { PortfolioId = _portfolio, AddedProjectIds = [_project] }, Ct);
        await portfolios.ChangeItemsAsync(new PortfolioItemsForm { PortfolioId = hidden, AddedProjectIds = [_project] }, Ct);
        await using McpClient outsider = await OpenAsync(_omar);
        await using McpClient member = await OpenAsync(_mona);

        AgentProject seenByOutsider = await outsider.ReadAsync<AgentProject>("get_project", new { projectId = _project });
        AgentProject seenByMember = await member.ReadAsync<AgentProject>("get_project", new { projectId = _project });

        Assert.Equal([new AgentNamed(_portfolio, "Launches")], seenByOutsider.Portfolios);
        Assert.Equal(["Board only", "Launches"], seenByMember.Portfolios.Select(portfolio => portfolio.Name));
    }

    private async Task<McpClient> OpenAsync(TestWorkspace.Member person, AgentAccess access = AgentAccess.ReadAndChange) =>
        await _workspace.Server.Agents.OpenMcpAsync((await _workspace.Server.Agents.ConnectAsync(person.Browser, access)).AccessToken);

    private static string TextOf(CallToolResult result) => string.Concat(result.Content.OfType<TextContentBlock>().Select(block => block.Text));
}
