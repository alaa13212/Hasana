using Hasana.Application.Decisions;
using Hasana.Domain.Agents;
using Hasana.Domain.Teams;
using Hasana.Server.Apis.Agents;
using Hasana.Server.Apis.Tests.Extensions;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Hasana.Server.Apis.Tests;

/// <summary>The tools an agent lists and records a project's Decisions with, driven through the MCP endpoint.</summary>
public sealed class AgentDecisionToolTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _omar = null!;
    private long _project;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres);
        long art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
        _project = await _mona.CreateProjectAsync("Spring release", art);
        _task = await _mona.QuickAddAsync(_project, "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task An_agent_records_a_decision_and_lists_it_as_its_person_could()
    {
        await using McpClient agent = await OpenAsync(_mona);

        CreatedItem created = await agent.ReadAsync<CreatedItem>("record_decision",
            new { decision = new { projectId = _project, what = "Ship in May", why = "Budget.", decidedOn = "2026-12-07", taskIds = new[] { _task } } });
        ProjectDecisions listed = await agent.ReadAsync<ProjectDecisions>("list_decisions", new { query = new { projectId = _project } });

        RecordedDecisionSummary recorded = Assert.Single(listed.Items).Recorded!;
        Assert.Equal((created.Id, "Ship in May", new DateOnly(2026, 12, 7)), (recorded.Id, recorded.What, recorded.DecidedOn));
        Assert.Equal("Mona Al-Saud[bot]", Assert.Single((await _workspace.Server.Api<IRecordedDecisionService>(_mona.Browser).GetAsync(created.Id, Ct)).History.Items).Actor.Name);
    }

    [Fact]
    public async Task An_agent_records_a_decision_that_supersedes_an_earlier_one_which_lists_it_as_superseded()
    {
        await using McpClient agent = await OpenAsync(_mona);
        CreatedItem earlier = await agent.ReadAsync<CreatedItem>("record_decision", new { decision = new { projectId = _project, what = "Ship in May", decidedOn = "2026-12-07" } });

        CreatedItem newer = await agent.ReadAsync<CreatedItem>("record_decision",
            new { decision = new { projectId = _project, what = "Ship in June", decidedOn = "2026-12-08", supersededDecisionIds = new[] { earlier.Id } } });
        ProjectDecisions listed = await agent.ReadAsync<ProjectDecisions>("list_decisions", new { query = new { projectId = _project } });

        Assert.Equal(newer.Id, Assert.Single(listed.Items).Recorded!.Id);
        RecordedDecisionSummary superseded = Assert.Single(listed.Superseded.Items).Recorded!;
        Assert.Equal((earlier.Id, new SupersedingDecisionView(newer.Id, "Ship in June")), (superseded.Id, superseded.SupersededBy));
    }

    [Fact]
    public async Task A_connection_that_may_only_read_lists_and_is_refused_recording_and_a_person_who_may_not_change_is_refused()
    {
        await using McpClient reader = await OpenAsync(_mona, AgentAccess.ReadOnly);
        await using McpClient outsider = await OpenAsync(_omar);
        object decision = new { decision = new { projectId = _project, what = "Ship in May", decidedOn = "2026-12-07" } };

        CallToolResult readOnly = await reader.CallToolAsync("record_decision", McpClientCalls.Args(decision), cancellationToken: Ct);
        CallToolResult notAllowed = await outsider.CallToolAsync("record_decision", McpClientCalls.Args(decision), cancellationToken: Ct);

        Assert.Equal(("Refused: AgentIsReadOnly.", "Refused: ProjectChangeNotAllowed."), (TextOf(readOnly), TextOf(notAllowed)));
        Assert.Empty((await reader.ReadAsync<ProjectDecisions>("list_decisions", new { query = new { projectId = _project } })).Items);
    }

    private async Task<McpClient> OpenAsync(TestWorkspace.Member person, AgentAccess access = AgentAccess.ReadAndChange) =>
        await _workspace.Server.Agents.OpenMcpAsync((await _workspace.Server.Agents.ConnectAsync(person.Browser, access)).AccessToken);

    private static string TextOf(CallToolResult result) => string.Concat(result.Content.OfType<TextContentBlock>().Select(block => block.Text));
}
