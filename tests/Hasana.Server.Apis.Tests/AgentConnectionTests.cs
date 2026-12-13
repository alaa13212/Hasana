using System.Net;
using System.Text.Json;
using Hasana.Application.Activity;
using Hasana.Application.Agents;
using Hasana.Application.Attachments;
using Hasana.Application.Comments;
using Hasana.Application.Inbox;
using Hasana.Application.Localisation;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Domain.Agents;
using Hasana.Domain.Inbox;
using Hasana.Domain.Localisation;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Server.Apis.Agents;
using ModelContextProtocol;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using static Hasana.Server.Apis.Tests.AgentClientCalls;
using static Hasana.Server.Apis.Tests.TestWorkspace;

namespace Hasana.Server.Apis.Tests;

/// <summary>What a connected agent may do, who is told of it, and how a connection ends.</summary>
public sealed class AgentConnectionTests(PostgresContainer postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Whoami_answers_with_the_person_their_teams_and_the_access_of_the_connection()
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        long design = await workspace.CreateTeamAsync("Design");
        Member sara = await workspace.AddPersonToAsync("Sara Qahtani", (design, TeamRole.Lead));
        Connected agent = await workspace.Server.Agents.ConnectAsync(sara.Browser, AgentAccess.ReadOnly);
        await using McpClient client = await workspace.Server.Agents.OpenMcpAsync(agent.AccessToken);

        McpClientTool tool = Assert.Single(await client.ListToolsAsync(cancellationToken: Ct));
        CallToolResult answer = await client.CallToolAsync("whoami", cancellationToken: Ct);

        Assert.Equal("whoami", tool.Name);
        Assert.NotEqual(true, answer.IsError);
        WhoamiResult whoami = answer.StructuredContent!.Value.Deserialize<WhoamiResult>(McpJsonUtilities.DefaultOptions)!;
        Assert.Equal("read", whoami.Access);
        AgentProfile person = whoami.Person;
        Assert.Equal(("Sara Qahtani", "sara.qahtani@alnoor.example", "Al-Noor Studio", false), (person.Name, person.Email, person.Organisation, person.IsWorkspaceAdmin));
        AgentProfileTeam team = Assert.Single(person.Teams);
        Assert.Equal((design, "Design", TeamRole.Lead), (team.Id, team.Name, team.Role));
    }

    [Fact]
    public async Task A_connection_that_may_only_read_is_refused_every_tool_that_is_not_marked_read_only()
    {
        await using TestWorkspace workspace = await StartAsync(postgres, AgentTestTools.Configure);
        long task = await CreateTaskAsync(workspace);
        Connected reader = await workspace.Server.Agents.ConnectAsync(workspace.Admin.Browser, AgentAccess.ReadOnly);
        await using McpClient client = await workspace.Server.Agents.OpenMcpAsync(reader.AccessToken);

        CallToolResult unmarked = await client.CallToolAsync("test_assign",
            new Dictionary<string, object?> { ["taskId"] = task, ["personId"] = workspace.Admin.Id }, cancellationToken: Ct);
        CallToolResult writing = await client.CallToolAsync("test_comment", Comment(task, "Done."), cancellationToken: Ct);
        CallToolResult reading = await client.CallToolAsync("whoami", cancellationToken: Ct);

        foreach (CallToolResult refused in new[] { unmarked, writing })
        {
            Assert.True(refused.IsError);
            Assert.Equal("Refused: AgentIsReadOnly.", TextOf(refused));
        }

        Assert.NotEqual(true, reading.IsError);
        Assert.Empty(await Comments(workspace, workspace.Admin).GetCommentsAsync(task, Ct));
    }

    [Fact]
    public async Task A_refusal_reaches_the_agent_as_its_reason()
    {
        await using TestWorkspace workspace = await StartAsync(postgres, AgentTestTools.Configure);
        Connected agent = await workspace.Server.Agents.ConnectAsync(workspace.Admin.Browser);
        await using McpClient client = await workspace.Server.Agents.OpenMcpAsync(agent.AccessToken);

        CallToolResult answer = await client.CallToolAsync("test_comment", Comment(404, "Hello"), cancellationToken: Ct);

        Assert.True(answer.IsError);
        Assert.Equal("Refused: UnknownTask.", TextOf(answer));
    }

    [Fact]
    public async Task What_an_agent_does_shows_as_its_persons_bot_wherever_their_name_is_shown()
    {
        await using TestWorkspace workspace = await StartAsync(postgres, AgentTestTools.Configure);
        long task = await CreateTaskAsync(workspace);
        Member sara = await AddDesignerAsync(workspace);
        Connected agent = await workspace.Server.Agents.ConnectAsync(workspace.Admin.Browser);
        await using McpClient client = await workspace.Server.Agents.OpenMcpAsync(agent.AccessToken);

        await client.CallToolAsync("test_assign", new Dictionary<string, object?> { ["taskId"] = task, ["personId"] = sara.Id }, cancellationToken: Ct);
        await client.CallToolAsync("test_comment", Comment(task, "Over to you."), cancellationToken: Ct);
        await Comments(workspace, workspace.Admin).AddCommentAsync(new NewCommentForm { TaskId = task, Body = "That was me." }, Ct);

        IReadOnlyList<CommentView> comments = await Comments(workspace, sara).GetCommentsAsync(task, Ct);
        Assert.Equal(["Huda Al-Harbi[bot]", "Huda Al-Harbi"], comments.Select(comment => comment.Author.Name));
        IReadOnlyList<ActivityView> activity = await Activity(workspace, sara).GetActivityAsync(task, Ct);
        Assert.Equal("Huda Al-Harbi[bot]", Assert.Single(activity, entry => entry.Kind == Domain.Activity.ActivityKind.Assigned).Actor.Name);
        Assert.Equal("Huda Al-Harbi", Assert.Single(activity, entry => entry.Kind == Domain.Activity.ActivityKind.Created).Actor.Name);
        IInboxService inbox = workspace.Server.Api<IInboxService>(sara.Browser);
        List<InboxItemView> items = new();
        foreach (InboxQueueSummary queue in await inbox.GetQueuesAsync(Ct))
            items.AddRange(await inbox.GetItemsAsync(queue.Queue, Ct));

        InboxItemView assigned = Assert.Single(items, item => item.Kind == NoticeKind.Assigned);
        Assert.Equal("Huda Al-Harbi[bot]", assigned.Actor.Name);
        Assert.Contains("Huda Al-Harbi[bot]", assigned.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_activity_of_a_persons_agents_lists_only_what_agents_did_for_them()
    {
        await using TestWorkspace workspace = await StartAsync(postgres, AgentTestTools.Configure);
        long task = await CreateTaskAsync(workspace);
        Member sara = await AddDesignerAsync(workspace);
        Connected agent = await workspace.Server.Agents.ConnectAsync(workspace.Admin.Browser);
        await using McpClient client = await workspace.Server.Agents.OpenMcpAsync(agent.AccessToken);
        await client.CallToolAsync("test_assign", new Dictionary<string, object?> { ["taskId"] = task, ["personId"] = sara.Id }, cancellationToken: Ct);
        await client.CallToolAsync("test_comment", Comment(task, "Over to you."), cancellationToken: Ct);

        IReadOnlyList<AgentActionView> own = await Activity(workspace, workspace.Admin).GetByAgentsAsync(new AgentActivityQuery(), Ct);
        IReadOnlyList<AgentActionView> later = await Activity(workspace, workspace.Admin)
            .GetByAgentsAsync(new AgentActivityQuery { Since = workspace.Server.Clock.GetUtcNow().AddMinutes(1) }, Ct);
        IReadOnlyList<AgentActionView> others = await Activity(workspace, sara).GetByAgentsAsync(new AgentActivityQuery(), Ct);

        Assert.Equal(2, own.Count);
        Assert.All(own, action => Assert.Equal((task, "Huda Al-Harbi[bot]"), (action.TaskId, action.Actor.Name)));
        Assert.Single(own, action => action.Change?.Kind == Domain.Activity.ActivityKind.Assigned);
        Assert.Single(own, action => action.Change is null);
        Assert.Empty(later);
        Assert.Empty(others);
        await AssertRefusedAsync(Refusal.NotWorkspaceAdmin,
            () => Activity(workspace, sara).GetByAgentsAsync(new AgentActivityQuery { PersonId = workspace.Admin.Id }, Ct));
    }

    [Fact]
    public async Task Every_new_connection_tells_its_person_in_the_Inbox_in_their_language()
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        await workspace.Server.Agents.ConnectAsync(workspace.Admin.Browser);
        await workspace.Server.Agents.ConnectAsync(workspace.Admin.Browser);
        IInboxService inbox = workspace.Server.Api<IInboxService>(workspace.Admin.Browser);

        IReadOnlyList<InboxItemView> arabic = await inbox.GetItemsAsync(InboxQueue.Activity, Ct);
        await workspace.Server.Api<IPersonLanguageService>(workspace.Admin.Browser).SaveAsync(Language.ENGLISH, Ct);
        IReadOnlyList<InboxItemView> items = await inbox.GetItemsAsync(InboxQueue.Activity, Ct);

        Assert.All(arabic, item => Assert.Equal("تم ربط \u2068Desk helper\u2069 بحسابك", item.Text));
        Assert.Equal(2, items.Count);
        Assert.All(items, item =>
        {
            Assert.Equal((NoticeKind.AgentConnected, null), (item.Kind, item.TaskId));
            Assert.Equal("⁨Desk helper⁩ was connected to your account", item.Text);
        });
        await inbox.MarkSeenAsync(items[0].Id, Ct);
        await inbox.ArchiveAsync(items[0].Id, Ct);
        Assert.Single(await inbox.GetItemsAsync(InboxQueue.Activity, Ct));
    }

    [Fact]
    public async Task A_person_sees_their_connections_and_an_admin_sees_everyones()
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        Member sara = await workspace.AddPersonAsync("Sara Qahtani");
        await workspace.Server.Agents.ConnectAsync(sara.Browser, AgentAccess.ReadOnly);

        OwnAgentConnections own = await Connections(workspace, sara).GetOwnAsync(Ct);
        OwnAgentConnections admins = await Connections(workspace, workspace.Admin).GetOwnAsync(Ct);
        AllAgentConnections all = await Connections(workspace, workspace.Admin).GetAllAsync(Ct);

        Assert.Equal(MCP_ADDRESS, own.McpAddress);
        AgentConnectionView connection = Assert.Single(own.Connections);
        Assert.Equal(new AgentConnectionView(connection.Id, connection.ClientId, "Desk helper", RETURN_ADDRESS, HasanaServer.START, HasanaServer.START, AgentAccess.ReadOnly,
            new PersonSummary(sara.Id, "Sara Qahtani", "sara.qahtani@alnoor.example")), connection);
        Assert.Empty(admins.Connections);
        Assert.Equal(connection, Assert.Single(all.Connections));
        await AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => Connections(workspace, sara).GetAllAsync(Ct));
    }

    [Fact]
    public async Task Revoking_ends_the_connection_at_once_and_only_its_person_or_an_admin_may()
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        Member sara = await workspace.AddPersonAsync("Sara Qahtani");
        Member omar = await workspace.AddPersonAsync("Omar Haddad");
        Connected first = await workspace.Server.Agents.ConnectAsync(sara.Browser);
        Connected second = await workspace.Server.Agents.ConnectAsync(sara.Browser);
        long[] ids = (await Connections(workspace, sara).GetOwnAsync(Ct)).Connections.Select(connection => connection.Id).Order().ToArray();

        await AssertRefusedAsync(Refusal.UnknownAgentConnection, () => Connections(workspace, omar).RevokeAsync(ids[0], Ct));
        await Connections(workspace, sara).RevokeAsync(ids[0], Ct);
        await Connections(workspace, workspace.Admin).RevokeAsync(ids[1], Ct);
        await Connections(workspace, sara).RevokeAsync(ids[0], Ct);

        foreach (Connected ended in new[] { first, second })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, await workspace.Server.Agents.CallMcpAsync(ended.AccessToken));
            Assert.Equal("invalid_grant", (await workspace.Server.Agents.PostTokenAsync(RefreshForm(ended))).Text("error"));
        }

        Assert.Empty((await Connections(workspace, sara).GetOwnAsync(Ct)).Connections);
    }

    [Fact]
    public async Task Blocking_a_client_ends_everyones_connections_to_it_and_no_new_one_can_be_made_until_unblocked()
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        Member sara = await workspace.AddPersonAsync("Sara Qahtani");
        Connected sarasAgent = await workspace.Server.Agents.ConnectAsync(sara.Browser);
        Attempt again = NewAttempt(await workspace.Server.Agents.RegisterAsync("DESK  helper."));
        Connected sameAgainBefore = await workspace.Server.Agents.ConnectClientAsync(sara.Browser, again);
        string other = await workspace.Server.Agents.RegisterAsync("Calendar");
        Connected unrelated = await workspace.Server.Agents.ConnectClientAsync(sara.Browser, NewAttempt(other));
        long blocked = (await Connections(workspace, sara).GetOwnAsync(Ct)).Connections.Single(connection => connection.ClientName == "Desk helper").ClientId;
        await AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => Connections(workspace, sara).BlockClientAsync(blocked, Ct));

        await Connections(workspace, workspace.Admin).BlockClientAsync(blocked, Ct);

        foreach (Connected ended in new[] { sarasAgent, sameAgainBefore })
            Assert.Equal(HttpStatusCode.Unauthorized, await workspace.Server.Agents.CallMcpAsync(ended.AccessToken));
        Assert.Equal(HttpStatusCode.OK, await workspace.Server.Agents.CallMcpAsync(unrelated.AccessToken));
        await AssertRefusedAsync(Refusal.BlockedAgentClient, () => workspace.Server.Agents.Consent(sara.Browser).DescribeAsync(again.Query, Ct));
        Answer renamed = await workspace.Server.Agents.PostRegistrationAsync(new { client_name = "desk-helper", redirect_uris = new[] { RETURN_ADDRESS } });
        Assert.Equal("invalid_client_metadata", renamed.Text("error"));

        AgentClientView entry = Assert.Single((await Connections(workspace, workspace.Admin).GetAllAsync(Ct)).Blocked);
        Assert.Equal("Desk helper", entry.Name);
        await AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => Connections(workspace, sara).UnblockClientAsync(entry.Id, Ct));
        await Connections(workspace, workspace.Admin).UnblockClientAsync(entry.Id, Ct);
        Assert.Equal("DESK  helper.", (await workspace.Server.Agents.Consent(sara.Browser).DescribeAsync(again.Query, Ct)).ClientName);
        Assert.Equal(HttpStatusCode.Unauthorized, await workspace.Server.Agents.CallMcpAsync(sarasAgent.AccessToken));
    }

    [Fact]
    public async Task A_client_returning_to_a_blocked_clients_website_is_blocked_under_any_name()
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        string clientId = await workspace.Server.Agents.RegisterAsync("Desk helper", "https://desk.example/callback");
        Attempt attempt = NewAttempt(clientId, "https://desk.example/callback");
        await workspace.Server.Agents.ConnectClientAsync(workspace.Admin.Browser, attempt);
        long connection = Assert.Single((await Connections(workspace, workspace.Admin).GetOwnAsync(Ct)).Connections).ClientId;

        await Connections(workspace, workspace.Admin).BlockClientAsync(connection, Ct);
        Answer renamed = await workspace.Server.Agents.PostRegistrationAsync(new { client_name = "Another", redirect_uris = new[] { "https://desk.example:8443/elsewhere" } });

        Assert.Equal("invalid_client_metadata", renamed.Text("error"));
    }

    [Fact]
    public async Task A_website_a_blocked_client_only_named_stays_open_to_others()
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        Connected honest = await workspace.Server.Agents.ConnectClientAsync(workspace.Admin.Browser,
            NewAttempt(await workspace.Server.Agents.RegisterAsync("Desk helper", "https://desk.example/callback"), "https://desk.example/callback"));
        await workspace.Server.Agents.ConnectClientAsync(workspace.Admin.Browser,
            NewAttempt(await workspace.Server.Agents.RegisterAsync("Impostor", RETURN_ADDRESS, "https://desk.example/callback")));
        long impostor = (await Connections(workspace, workspace.Admin).GetAllAsync(Ct)).Connections.Single(connection => connection.ClientName == "Impostor").ClientId;

        await Connections(workspace, workspace.Admin).BlockClientAsync(impostor, Ct);

        Assert.Equal(HttpStatusCode.OK, await workspace.Server.Agents.CallMcpAsync(honest.AccessToken));
        await workspace.Server.Agents.RegisterAsync("Desk helper two", "https://desk.example/callback");
    }

    [Fact]
    public async Task A_client_whose_connections_all_ended_can_still_be_blocked()
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        await workspace.Server.Agents.ConnectAsync(workspace.Admin.Browser);
        IAgentConnectionService connections = Connections(workspace, workspace.Admin);
        Assert.Empty((await connections.GetAllAsync(Ct)).Former);
        await connections.RevokeAsync(Assert.Single((await connections.GetAllAsync(Ct)).Connections).Id, Ct);

        await connections.BlockClientAsync(Assert.Single((await connections.GetAllAsync(Ct)).Former).Id, Ct);

        AllAgentConnections all = await connections.GetAllAsync(Ct);
        Assert.Empty(all.Former);
        Assert.Single(all.Blocked);
        await AssertRefusedAsync(Refusal.UnknownAgentClient, () => connections.BlockClientAsync(all.Blocked[0].Id + 1000, Ct));
    }

    [Fact]
    public async Task A_refresh_gives_new_tokens_and_the_old_refresh_token_used_again_ends_the_connection()
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        Connected agent = await workspace.Server.Agents.ConnectAsync(workspace.Admin.Browser);

        Answer refreshed = await workspace.Server.Agents.PostTokenAsync(RefreshForm(agent));
        HttpStatusCode withOld = await workspace.Server.Agents.CallMcpAsync(agent.AccessToken);
        HttpStatusCode withNew = await workspace.Server.Agents.CallMcpAsync(refreshed.Text("access_token"));
        Answer reused = await workspace.Server.Agents.PostTokenAsync(RefreshForm(agent));

        Assert.Equal(HttpStatusCode.OK, refreshed.Status);
        Assert.NotEqual(agent.RefreshToken, refreshed.Text("refresh_token"));
        Assert.Equal((HttpStatusCode.Unauthorized, HttpStatusCode.OK), (withOld, withNew));
        Assert.Equal("invalid_grant", reused.Text("error"));
        Assert.Equal(HttpStatusCode.Unauthorized, await workspace.Server.Agents.CallMcpAsync(refreshed.Text("access_token")));
        Connected next = agent with { RefreshToken = refreshed.Text("refresh_token") };
        Assert.Equal("invalid_grant", (await workspace.Server.Agents.PostTokenAsync(RefreshForm(next))).Text("error"));
    }

    [Fact]
    public async Task A_refresh_token_of_another_client_or_for_another_resource_is_refused_and_ends_nothing()
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        Connected agent = await workspace.Server.Agents.ConnectAsync(workspace.Admin.Browser);
        string other = await workspace.Server.Agents.RegisterAsync("Another");

        Answer stolen = await workspace.Server.Agents.PostTokenAsync(RefreshForm(agent with { ClientId = other }));
        Dictionary<string, string> elsewhere = RefreshForm(agent);
        elsewhere["resource"] = "https://other.example/mcp";
        Answer redirected = await workspace.Server.Agents.PostTokenAsync(elsewhere);

        Assert.Equal("invalid_grant", stolen.Text("error"));
        Assert.Equal("invalid_target", redirected.Text("error"));
        Assert.Equal(HttpStatusCode.OK, (await workspace.Server.Agents.PostTokenAsync(RefreshForm(agent))).Status);
    }

    [Fact]
    public async Task Two_refreshes_with_one_token_at_the_same_time_give_one_pair_and_end_the_connection()
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        Connected agent = await workspace.Server.Agents.ConnectAsync(workspace.Admin.Browser);

        Answer[] answers = await Task.WhenAll(
            workspace.Server.Agents.PostTokenAsync(RefreshForm(agent)), workspace.Server.Agents.PostTokenAsync(RefreshForm(agent)));

        Answer winner = Assert.Single(answers, answer => answer.Status == HttpStatusCode.OK);
        Assert.Equal(HttpStatusCode.Unauthorized, await workspace.Server.Agents.CallMcpAsync(winner.Text("access_token")));
    }

    [Fact]
    public async Task A_revoke_during_a_refresh_leaves_no_working_token()
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        for (int round = 0; round < 5; round++)
        {
            Connected agent = await workspace.Server.Agents.ConnectAsync(workspace.Admin.Browser);
            long id = Assert.Single((await Connections(workspace, workspace.Admin).GetOwnAsync(Ct)).Connections).Id;

            Task<Answer> refresh = workspace.Server.Agents.PostTokenAsync(RefreshForm(agent));
            await Task.WhenAll(refresh, Connections(workspace, workspace.Admin).RevokeAsync(id, Ct));

            Answer answer = await refresh;
            if (answer.Status == HttpStatusCode.OK)
                Assert.Equal(HttpStatusCode.Unauthorized, await workspace.Server.Agents.CallMcpAsync(answer.Text("access_token")));
            Assert.Empty((await Connections(workspace, workspace.Admin).GetOwnAsync(Ct)).Connections);
        }
    }

    [Fact]
    public async Task An_access_token_lasts_thirty_minutes()
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        Connected agent = await workspace.Server.Agents.ConnectAsync(workspace.Admin.Browser);

        workspace.Server.Clock.Advance(TimeSpan.FromMinutes(29));
        HttpStatusCode before = await workspace.Server.Agents.CallMcpAsync(agent.AccessToken);
        workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));

        Assert.Equal(HttpStatusCode.OK, before);
        Assert.Equal(HttpStatusCode.Unauthorized, await workspace.Server.Agents.CallMcpAsync(agent.AccessToken));
    }

    [Fact]
    public async Task Deactivating_a_person_ends_their_agents_at_once_and_for_good()
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        Member sara = await workspace.AddPersonAsync("Sara Qahtani");
        Connected agent = await workspace.Server.Agents.ConnectAsync(sara.Browser);
        Attempt attempt = NewAttempt(await workspace.Server.Agents.RegisterAsync());
        string code = await workspace.Server.Agents.ApproveAsync(sara.Browser, attempt);

        await workspace.Server.Api<IPersonService>(workspace.Admin.Browser).DeactivateAsync(sara.Id, Ct);

        Assert.Equal("invalid_grant", (await workspace.Server.Agents.PostTokenAsync(CodeForm(attempt, code))).Text("error"));
        Assert.Equal("invalid_grant", (await workspace.Server.Agents.PostTokenAsync(RefreshForm(agent))).Text("error"));
        Assert.Equal(HttpStatusCode.Unauthorized, await workspace.Server.Agents.CallMcpAsync(agent.AccessToken));
        await using (HasanaDbContext db = workspace.OpenDatabase())
            Assert.All(await db.AgentConnections.AsNoTracking().ToListAsync(Ct), connection => Assert.NotNull(connection.EndedAt));
        Assert.Empty((await Connections(workspace, workspace.Admin).GetAllAsync(Ct)).Connections);
    }

    [Fact]
    public async Task A_connection_nothing_used_for_thirty_days_ends_and_a_refresh_is_not_use()
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        Connected used = await workspace.Server.Agents.ConnectAsync(workspace.Admin.Browser);
        Connected idle = await workspace.Server.Agents.ConnectAsync(workspace.Admin.Browser);

        workspace.Server.Clock.Advance(TimeSpan.FromDays(29));
        Answer usedTokens = await workspace.Server.Agents.PostTokenAsync(RefreshForm(used));
        Answer idleTokens = await workspace.Server.Agents.PostTokenAsync(RefreshForm(idle));
        Assert.Equal(HttpStatusCode.OK, await workspace.Server.Agents.CallMcpAsync(usedTokens.Text("access_token")));
        workspace.Server.Clock.Advance(TimeSpan.FromDays(1));

        Assert.Equal(HttpStatusCode.OK,
            (await workspace.Server.Agents.PostTokenAsync(RefreshForm(used with { RefreshToken = usedTokens.Text("refresh_token") }))).Status);
        Assert.Equal("invalid_grant",
            (await workspace.Server.Agents.PostTokenAsync(RefreshForm(idle with { RefreshToken = idleTokens.Text("refresh_token") }))).Text("error"));
    }

    [Fact]
    public async Task A_web_session_opens_no_MCP_endpoint_and_an_access_token_opens_no_web_API()
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        Connected agent = await workspace.Server.Agents.ConnectAsync(workspace.Admin.Browser);
        HttpClient browser = workspace.Server.CreateDefaultClient(new CookieContainerHandler(workspace.Admin.Browser));
        HttpClient bearer = workspace.Server.CreateClient();
        bearer.DefaultRequestHeaders.Authorization = new("Bearer", agent.AccessToken);

        using StringContent list = new("""{"jsonrpc":"2.0","id":1,"method":"tools/list"}""", System.Text.Encoding.UTF8, "application/json");
        list.Headers.ContentType!.CharSet = null;
        HttpResponseMessage withCookie = await browser.PostAsync("/mcp", list, Ct);

        HttpResponseMessage api = await bearer.PostAsJsonAsync("/api/v1/AgentConnectionService/GetOwn", new { }, Ct);
        HttpResponseMessage attachment = await bearer.GetAsync($"/{AttachmentRoutes.PREFIX}/1", Ct);

        Assert.Equal((HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized),
            (withCookie.StatusCode, api.StatusCode, attachment.StatusCode));
    }

    [Fact]
    public async Task A_call_from_another_websites_page_is_refused()
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        Connected agent = await workspace.Server.Agents.ConnectAsync(workspace.Admin.Browser);

        HttpResponseMessage foreign = await workspace.Server.Agents.SendMcpAsync(agent.AccessToken, request => request.Headers.Add("Origin", "https://evil.example"));
        HttpResponseMessage own = await workspace.Server.Agents.SendMcpAsync(agent.AccessToken, request => request.Headers.Add("Origin", ROOT));

        Assert.Equal(HttpStatusCode.Forbidden, foreign.StatusCode);
        Assert.Equal(HttpStatusCode.OK, own.StatusCode);
    }

    [Fact]
    public async Task No_page_of_Hasana_can_be_framed()
    {
        await using TestWorkspace workspace = await StartAsync(postgres);

        HttpResponseMessage page = await workspace.Server.CreateClient().GetAsync("/oauth/authorize?client_id=x", Ct);

        Assert.Equal("frame-ancestors 'none'", Assert.Single(page.Headers.GetValues("Content-Security-Policy")));
        Assert.Equal("DENY", Assert.Single(page.Headers.GetValues("X-Frame-Options")));
    }

    private static Dictionary<string, object?> Comment(long taskId, string body) => new() { ["taskId"] = taskId, ["body"] = body };

    private static string TextOf(CallToolResult result) => string.Concat(result.Content.OfType<TextContentBlock>().Select(block => block.Text));

    private static async Task<long> CreateTaskAsync(TestWorkspace workspace)
    {
        long team = await workspace.CreateTeamAsync("Design");
        await workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = team, PersonId = workspace.Admin.Id, Role = TeamRole.Lead }, Ct);
        long project = await workspace.Admin.CreateProjectAsync("Brand", team);
        return await workspace.Admin.QuickAddAsync(project, "Draw the logo");
    }

    private static async Task<Member> AddDesignerAsync(TestWorkspace workspace)
    {
        Member sara = await workspace.AddPersonAsync("Sara Qahtani");
        long team = Assert.Single((await workspace.Admin.Teams.GetTeamsAsync(Ct)).Teams).Id;
        await workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = team, PersonId = sara.Id, Role = TeamRole.Member }, Ct);
        return sara;
    }

    private static ICommentService Comments(TestWorkspace workspace, Member member) => workspace.Server.Api<ICommentService>(member.Browser);

    private static ITaskActivityService Activity(TestWorkspace workspace, Member member) => workspace.Server.Api<ITaskActivityService>(member.Browser);

    private static IAgentConnectionService Connections(TestWorkspace workspace, Member member) =>
        workspace.Server.Api<IAgentConnectionService>(member.Browser);
}
