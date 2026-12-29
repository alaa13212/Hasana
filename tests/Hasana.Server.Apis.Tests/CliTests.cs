using System.Net;
using System.Text.Json;
using Hasana.Application.Agents;
using Hasana.Application.Agents.Tools;
using Hasana.Application.Reviews;
using Hasana.Cli;
using Hasana.Domain.Agents;
using Hasana.Domain.Reviews;
using Hasana.Domain.Teams;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using static Hasana.Server.Apis.Tests.AgentClientCalls;
using static Hasana.Server.Apis.Tests.TestWorkspace;

namespace Hasana.Server.Apis.Tests;

/// <summary>What a person does with the CLI against a server: signing in through their browser, calling tools and signing out.</summary>
public sealed class CliTests(PostgresContainer postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_mcp_server_has_the_tools_the_cli_has_commands_for_and_no_other()
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        Connected agent = await workspace.Server.Agents.ConnectAsync(workspace.Admin.Browser, AgentAccess.ReadChangeAndReview);
        await using McpClient client = await workspace.Server.Agents.OpenMcpAsync(agent.AccessToken);

        IList<McpClientTool> tools = await client.ListToolsAsync(cancellationToken: Ct);

        Assert.Equal(AgentTool.All.Select(tool => tool.Name).Order(), tools.Select(tool => tool.Name).Order());
    }

    [Fact]
    public async Task A_person_signs_in_through_the_browser_and_works_as_themselves()
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        long team = await workspace.CreateTeamAsync("Design");
        Member sara = await workspace.AddPersonToAsync("Sara Qahtani", (team, TeamRole.Lead));
        using TerminalOfPerson terminal = new(workspace.Server, sara.Browser);

        Assert.Equal(0, await terminal.RunAsync("login", MCP_ADDRESS));
        WhoamiResult whoami = await terminal.ReadAsync<WhoamiResult>("whoami");
        AgentMadeProject project = await terminal.ReadAsync<AgentMadeProject>("create-project", team.ToString(), "حديقة", "--sections", "Now", "--sections", "Later");
        string answer = await terminal.AnswerAsync("get-project", project.Id.ToString());

        Assert.Equal(("Sara Qahtani", "read-write"), (whoami.Person.Name, whoami.Access));
        Assert.Contains("\"name\": \"حديقة\"", answer);
        Assert.Contains("Later", answer);
    }

    [Fact]
    public async Task A_person_tidies_their_Inbox_and_triages_from_the_terminal()
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        long team = await workspace.CreateTeamAsync("Design");
        Member sara = await workspace.AddPersonToAsync("Sara Qahtani", (team, TeamRole.Lead));
        Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (team, TeamRole.Member));
        long task = await mona.QuickAddAsync(await mona.CreateProjectAsync("Garden", team), "Water");
        await mona.AssignTeamAsync(task, team);
        using TerminalOfPerson terminal = new(workspace.Server, sara.Browser);
        await terminal.RunAsync("login", ROOT);

        AgentInboxRow row = Assert.Single((await terminal.ReadAsync<AgentInboxList>("list-inbox", "TeamIntake")).Rows.Items);
        AgentIntakeList intake = await terminal.ReadAsync<AgentIntakeList>("list-intake", team.ToString());
        await terminal.AnswerAsync("update-task", "--task-id", task.ToString(), "--assignee-id", mona.Id.ToString(), "--due-date", "2026-12-21");
        await terminal.AnswerAsync("archive-inbox", "--rows", $$"""{"itemId":{{row.ItemId}},"isGroup":false}""");

        Assert.Equal(task, Assert.Single(intake.Teams[0].Tasks).TaskId);
        Assert.Equal((mona.Id, new DateOnly(2026, 12, 21)), ((await sara.Tasks.GetTaskAsync(task, Ct)).Assignee!.Id, (await sara.Tasks.GetTaskAsync(task, Ct)).DueDate));
        Assert.Equal(row.ItemId, Assert.Single((await terminal.ReadAsync<AgentInboxList>("list-inbox", "Archived")).Rows.Items).ItemId);
    }

    [Fact]
    public async Task A_sign_in_that_may_only_read_changes_nothing()
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        using TerminalOfPerson terminal = new(workspace.Server, workspace.Admin.Browser) { Access = AgentAccess.ReadOnly };
        await terminal.RunAsync("login", ROOT);

        int exitCode = await terminal.RunAsync("create-project", "1", "Garden");

        Assert.Equal(CliException.FAILED, exitCode);
        Assert.Contains("AgentIsReadOnly", terminal.Errors);
        Assert.Equal(string.Empty, terminal.Output);
    }

    [Fact]
    public async Task A_sign_in_that_may_review_gives_the_persons_verdict()
    {
        await using ArtTeamCast cast = await ArtTeamCast.StartAsync(postgres);
        long task = await cast.Mona.QuickAddAsync(cast.ProjectId, "Sketch the hero");
        await cast.Mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = task, Deliverables = [new DeliverableForm { ReviewerIds = [cast.Sami.Id] }] }, Ct);
        long deliverable = await cast.Mona.FirstDeliverableIdAsync(task);
        using TerminalOfPerson terminal = new(cast.Workspace.Server, cast.Sami.Browser) { Access = AgentAccess.ReadChangeAndReview };

        Assert.Contains("to read, to read and change, or to read, change and review, as you.", (await terminal.AnswerAsync("help", "login")).ReplaceLineEndings(" "));
        Assert.Equal(0, await terminal.RunAsync("login", ROOT));
        await terminal.AnswerAsync("give-verdict", "--task-id", $"{task}", "--deliverable-id", $"{deliverable}", "--round", "1", "--revision", "0", "--verdict", "Reject", "--comment", "Start over");

        Assert.Contains("The CLI may read, change and review as you.", terminal.Errors);
        VerdictView given = Assert.Single((await cast.Mona.Tasks.GetTaskAsync(task, Ct)).Review!.Deliverables[0].Rounds[^1].Verdicts);
        Assert.Equal((Verdict.Reject, "Sami Nasser[bot]"), (given.Verdict, given.GivenBy.Name));
    }

    [Fact]
    public async Task Commands_run_together_after_the_token_ran_out_renew_it_once_and_all_succeed()
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        using TerminalOfPerson terminal = new(workspace.Server, workspace.Admin.Browser);
        await terminal.RunAsync("login", ROOT);
        workspace.Server.Clock.Advance(TimeSpan.FromMinutes(31));

        int[] exitCodes = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => terminal.RunAsync("whoami")));

        Assert.True(exitCodes.All(exitCode => exitCode == 0), terminal.Errors);
    }

    [Fact]
    public async Task A_connection_the_person_revoked_asks_them_to_sign_in_again()
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        using TerminalOfPerson terminal = new(workspace.Server, workspace.Admin.Browser);
        await terminal.RunAsync("login", ROOT);
        IAgentConnectionService connections = workspace.Server.Api<IAgentConnectionService>(workspace.Admin.Browser);
        AgentConnectionView connection = Assert.Single((await connections.GetOwnAsync(Ct)).Connections);
        await connections.RevokeAsync(connection.Id, Ct);

        Assert.Equal(CliException.FAILED, await terminal.RunAsync("whoami"));
        Assert.Contains($"Your sign-in has ended. Sign in again with: hasana login {ROOT}", terminal.Errors);
    }

    [Fact]
    public async Task Signing_out_or_in_again_ends_the_connection_in_Hasana()
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        using TerminalOfPerson terminal = new(workspace.Server, workspace.Admin.Browser);
        IAgentConnectionService connections = workspace.Server.Api<IAgentConnectionService>(workspace.Admin.Browser);

        await terminal.RunAsync("login", ROOT);
        long first = Assert.Single((await connections.GetOwnAsync(Ct)).Connections).Id;
        await terminal.RunAsync("login", ROOT);
        long second = Assert.Single((await connections.GetOwnAsync(Ct)).Connections).Id;
        int signedOut = await terminal.RunAsync("logout");

        Assert.NotEqual(first, second);
        Assert.Equal(0, signedOut);
        Assert.Empty((await connections.GetOwnAsync(Ct)).Connections);
        Assert.Equal(CliException.FAILED, await terminal.RunAsync("whoami"));
    }

    [Fact]
    public async Task A_client_ends_only_its_own_connection_and_an_unknown_token_is_no_fault()
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        Connected agent = await workspace.Server.Agents.ConnectAsync(workspace.Admin.Browser);
        string stranger = await workspace.Server.Agents.RegisterAsync();

        HttpStatusCode[] answers =
        [
            await RevokeAsync(workspace, new TokenRevocation(agent.RefreshToken, stranger)),
            await RevokeAsync(workspace, new TokenRevocation("nothing", agent.ClientId)),
            await RevokeAsync(workspace, new TokenRevocation(agent.RefreshToken, null)),
        ];
        HttpStatusCode before = await workspace.Server.Agents.CallMcpAsync(agent.AccessToken);
        HttpStatusCode byAccessToken = await RevokeAsync(workspace, new TokenRevocation(agent.AccessToken, agent.ClientId));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.BadRequest], answers);
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (before, byAccessToken));
        Assert.Equal(HttpStatusCode.Unauthorized, await workspace.Server.Agents.CallMcpAsync(agent.AccessToken));
    }

    private static async Task<HttpStatusCode> RevokeAsync(TestWorkspace workspace, TokenRevocation revocation)
    {
        Dictionary<string, string> fields = new() { ["token"] = revocation.Token! };
        if (revocation.ClientId is { } clientId)
            fields["client_id"] = clientId;

        using FormUrlEncodedContent form = new(fields);
        return (await workspace.Server.CreateClient().PostAsync("/oauth/revoke", form, Ct)).StatusCode;
    }

    /// <summary>The server's time of day, while waits pass as they do.</summary>
    private sealed class ServerDay(TimeProvider server) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => server.GetUtcNow();
    }

    /// <summary>Sends requests of the CLI to the test's server.</summary>
    private sealed class ServerHandler(HttpClient server) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            using HttpRequestMessage copy = new(request.Method, request.RequestUri);
            foreach ((string name, IEnumerable<string> values) in request.Headers)
                copy.Headers.TryAddWithoutValidation(name, values);

            if (request.Content is { } content)
            {
                copy.Content = new ByteArrayContent(await content.ReadAsByteArrayAsync(cancellationToken));
                foreach ((string name, IEnumerable<string> values) in content.Headers)
                    copy.Content.Headers.TryAddWithoutValidation(name, values);
            }

            return await server.SendAsync(copy, cancellationToken);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                server.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>A terminal of the person signed in to <paramref name="browser" />, who allows the CLI whatever it asks.</summary>
    private sealed class TerminalOfPerson(HasanaSession server, CookieContainer browser) : IDisposable
    {
        private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("hasana-cli-");
        private readonly StringWriter _output = new();
        private readonly StringWriter _errors = new();

        public AgentAccess Access { get; init; } = AgentAccess.ReadAndChange;

        public string Output => _output.ToString();

        public string Errors => _errors.ToString();

        public void Dispose() => _directory.Delete(recursive: true);

        public Task<int> RunAsync(params string[] args) => new CliApp(new CliHost
        {
            Output = TextWriter.Synchronized(_output),
            Errors = TextWriter.Synchronized(_errors),
            Input = TextReader.Null,
            Directory = _directory.FullName,
            NewHandler = () => new ServerHandler(server.CreateClient()),
            OpenBrowser = address => _ = Task.Run(() => AllowAsync(address), Ct),
            Clock = new ServerDay(server.Clock),
        }).RunAsync(args, Ct);

        /// <summary>What the command, which must succeed, prints.</summary>
        public async Task<string> AnswerAsync(params string[] args)
        {
            _output.GetStringBuilder().Clear();
            Assert.True(await RunAsync(args) == 0, Errors);
            return Output;
        }

        public async Task<T> ReadAsync<T>(params string[] args) => JsonSerializer.Deserialize<T>(await AnswerAsync(args), McpJsonUtilities.DefaultOptions)!;

        private async Task AllowAsync(string address)
        {
            AuthorizationQuery query = new()
            {
                ClientId = ParameterOf(address, "client_id"),
                RedirectUri = ParameterOf(address, "redirect_uri"),
                ResponseType = ParameterOf(address, "response_type"),
                CodeChallenge = ParameterOf(address, "code_challenge"),
                CodeChallengeMethod = ParameterOf(address, "code_challenge_method"),
                State = ParameterOf(address, "state"),
                Resource = ParameterOf(address, "resource"),
            };
            string back = await server.Agents.Consent(browser).ApproveAsync(new ApproveAgentForm { Request = query, Access = Access, HasanaAddress = HasanaServer.BROWSER_ADDRESS }, Ct);
            using HttpClient http = new();
            (await http.GetAsync(back, Ct)).EnsureSuccessStatusCode();
        }
    }
}
