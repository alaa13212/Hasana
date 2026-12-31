using System.Net;
using System.Text;
using System.Text.Json;
using Hasana.Application.Agents;
using Hasana.Application.Refusals;
using Hasana.Domain.Agents;
using Hasana.Infrastructure.Database;
using Hasana.RemoteService;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.EntityFrameworkCore;
using static Hasana.Server.Apis.Tests.AgentClientCalls;
using static Hasana.Server.Apis.Tests.TestWorkspace;

namespace Hasana.Server.Apis.Tests;

/// <summary>How a client discovers Hasana, registers, gets a person's consent and trades it for tokens.</summary>
public sealed class AgentAuthorizationTests(PostgresContainer postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_client_without_a_token_is_told_where_to_learn_how_to_get_one()
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        HttpClient client = workspace.Server.CreateClient();

        HttpResponseMessage refused = await workspace.Server.Agents.SendMcpAsync(null);
        JsonElement resource = await ReadJsonAsync(client, "/.well-known/oauth-protected-resource/mcp");
        JsonElement server = await ReadJsonAsync(client, "/.well-known/oauth-authorization-server");

        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        Assert.Equal($"Bearer resource_metadata=\"{ROOT}/.well-known/oauth-protected-resource/mcp\"", refused.Headers.WwwAuthenticate.ToString());
        Assert.Equal(MCP_ADDRESS, resource.GetProperty("resource").GetString());
        Assert.Equal(ROOT, resource.GetProperty("authorization_servers")[0].GetString());
        Assert.Equal(ROOT, server.GetProperty("issuer").GetString());
        Assert.Equal($"{ROOT}/oauth/authorize", server.GetProperty("authorization_endpoint").GetString());
        Assert.Equal($"{ROOT}/oauth/token", server.GetProperty("token_endpoint").GetString());
        Assert.Equal($"{ROOT}/oauth/register", server.GetProperty("registration_endpoint").GetString());
        Assert.Equal("S256", Assert.Single(server.GetProperty("code_challenge_methods_supported").EnumerateArray()).GetString());
        Assert.True(server.GetProperty("client_id_metadata_document_supported").GetBoolean());
        Assert.True(server.GetProperty("authorization_response_iss_parameter_supported").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/.well-known/openid-configuration", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await client.GetAsync("/mcp", Ct)).StatusCode);
    }

    [Theory]
    [InlineData("http://desk.example/callback")]
    [InlineData("desk:callback")]
    [InlineData("ldap://desk.example/callback")]
    [InlineData("data:/text/html,hello")]
    [InlineData("file:///callback")]
    [InlineData("JavaScript://desk/%0aalert(1)")]
    [InlineData("urn:ietf:wg:oauth:2.0:oob")]
    [InlineData("desk://someone@callback")]
    [InlineData("desk://callback#part")]
    [InlineData("https://desk.example/callback#part")]
    [InlineData("https://someone@desk.example/callback")]
    [InlineData("javascript:alert(1)")]
    [InlineData("/callback")]
    public async Task A_client_cannot_register_an_address_that_is_neither_https_nor_a_program_on_this_computer(string address)
    {
        await using TestWorkspace workspace = await StartAsync(postgres);

        Answer answer = await workspace.Server.Agents.PostRegistrationAsync(new { client_name = "Desk helper", redirect_uris = new[] { address } });

        Assert.Equal(HttpStatusCode.BadRequest, answer.Status);
        Assert.Equal("invalid_redirect_uri", answer.Text("error"));
    }

    [Fact]
    public async Task A_registration_without_addresses_or_beyond_its_size_is_refused()
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        string[] six = Enumerable.Range(1, 6).Select(number => $"https://desk.example/{number}").ToArray();

        Answer homeless = await workspace.Server.Agents.PostRegistrationAsync(new { client_name = "Desk helper" });
        Answer crowded = await workspace.Server.Agents.PostRegistrationAsync(new { client_name = "Desk helper", redirect_uris = six });
        Answer huge = await workspace.Server.Agents.PostRegistrationAsync(new { client_name = new string('a', 20_000), redirect_uris = new[] { RETURN_ADDRESS } });

        Assert.Equal("invalid_client_metadata", homeless.Text("error"));
        Assert.Equal("invalid_redirect_uri", crowded.Text("error"));
        Assert.Equal(HttpStatusCode.BadRequest, huge.Status);
    }

    [Fact]
    public async Task A_client_that_gives_no_name_is_named_by_where_it_returns_to()
    {
        await using TestWorkspace workspace = await StartAsync(postgres);

        Answer nameless = await workspace.Server.Agents.PostRegistrationAsync(new { redirect_uris = new[] { "https://desk.example/callback" } });

        Assert.Equal((HttpStatusCode.Created, "desk.example"), (nameless.Status, nameless.Text("client_name")));
    }

    [Theory]
    [InlineData("cursor://anysphere.cursor-mcp/oauth/callback", "cursor://")]
    [InlineData("com.example.desk:/callback", "com.example.desk://")]
    public async Task A_client_that_returns_to_its_own_address_scheme_connects_and_is_named_by_it(string address, string name)
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        Answer registered = await workspace.Server.Agents.PostRegistrationAsync(new { redirect_uris = new[] { address, "https://www.cursor.com/agents/mcp/oauth/callback", "http://localhost:8787/callback" } });
        Assert.Equal((HttpStatusCode.Created, name), (registered.Status, registered.Text("client_name")));
        Attempt attempt = NewAttempt(registered.Text("client_id"), address);

        ConsentView view = await workspace.Server.Agents.Consent(workspace.Admin.Browser).DescribeAsync(attempt.Query, Ct);
        await workspace.Server.Agents.ConnectClientAsync(workspace.Admin.Browser, attempt);

        Assert.Equal((address, true), (view.ReturnAddress, view.IsReturnToThisComputer));
        AgentConnectionView connection = Assert.Single((await workspace.Server.Api<IAgentConnectionService>(workspace.Admin.Browser).GetOwnAsync(Ct)).Connections);
        Assert.Equal((name, address), (connection.ClientName, connection.ReturnAddress));
    }

    [Theory]
    [InlineData("desk://app/callback/more")]
    [InlineData("desk://app:5000/callback")]
    [InlineData("DESK://app/callback")]
    [InlineData("other://app/callback")]
    public async Task An_address_with_a_clients_own_scheme_is_matched_character_for_character(string address)
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        Attempt attempt = NewAttempt(await workspace.Server.Agents.RegisterAsync("Desk helper", "desk://app/callback"), address);

        await AssertRefusedAsync(Refusal.UnregisteredReturnAddress, () => workspace.Server.Agents.Consent(workspace.Admin.Browser).DescribeAsync(attempt.Query, Ct));
    }

    [Fact]
    public async Task Registrations_nobody_connected_are_forgotten_beyond_five_hundred_and_connected_ones_are_kept()
    {
        await using TestWorkspace workspace = await StartAloneAsync(postgres);
        Connected connected = await workspace.Server.Agents.ConnectAsync(workspace.Admin.Browser);
        string first = await workspace.Server.Agents.RegisterAsync("The first of many");

        for (int number = 0; number < 500; number++)
        {
            workspace.Server.Clock.Advance(TimeSpan.FromSeconds(1));
            await workspace.Server.Agents.RegisterAsync($"Client {number}");
        }

        await using HasanaDbContext db = workspace.OpenDatabase();
        Assert.Equal(501, await db.AgentClients.CountAsync(Ct));
        Assert.False(await db.AgentClients.AnyAsync(client => client.ClientId == first, Ct));
        Assert.True(await db.AgentClients.AnyAsync(client => client.ClientId == connected.ClientId, Ct));
    }

    [Fact]
    public async Task The_consent_page_is_told_who_asks_and_where_the_person_goes_back_to()
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        Attempt attempt = NewAttempt(await workspace.Server.Agents.RegisterAsync());

        ConsentView view = await workspace.Server.Agents.Consent(workspace.Admin.Browser).DescribeAsync(attempt.Query, Ct);

        Assert.Equal(new ConsentView("Desk helper", null, RETURN_ADDRESS, true, "Al-Noor Studio", workspace.Admin.Id, "Huda Al-Harbi"), view);
    }

    [Fact]
    public async Task Only_a_signed_in_person_can_see_or_allow_a_request()
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        Attempt attempt = NewAttempt(await workspace.Server.Agents.RegisterAsync());
        IAgentConsentService stranger = workspace.Server.Agents.Consent(new CookieContainer());

        await Assert.ThrowsAsync<RemoteServiceException>(() => stranger.DescribeAsync(attempt.Query, Ct));
        await Assert.ThrowsAsync<RemoteServiceException>(() => stranger.ApproveAsync(new ApproveAgentForm { Request = attempt.Query }, Ct));
    }

    [Fact]
    public async Task Allowing_connects_nobody_but_the_person_the_page_named()
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        Member sara = await workspace.AddPersonAsync("Sara Qahtani");
        Attempt attempt = NewAttempt(await workspace.Server.Agents.RegisterAsync());
        IAgentConsentService sarasNow = workspace.Server.Agents.Consent(sara.Browser);
        ApproveAgentForm form = new() { Request = attempt.Query, PersonId = workspace.Admin.Id };

        await AssertRefusedAsync(Refusal.AgentPersonChanged, () => sarasNow.ApproveAsync(form, Ct));

        await using HasanaDbContext db = workspace.OpenDatabase();
        Assert.False(await db.AgentAuthorizationCodes.AnyAsync(code => code.AgentClient.ClientId == attempt.Query.ClientId, Ct));
        ConsentView again = await sarasNow.DescribeAsync(attempt.Query, Ct);
        Assert.Equal((sara.Id, "Sara Qahtani"), (again.PersonId, again.PersonName));
        Assert.NotEmpty(ParameterOf(await sarasNow.ApproveAsync(form with { PersonId = again.PersonId }, Ct), "code"));
    }

    [Theory]
    [InlineData("text/plain")]
    [InlineData("application/x-www-form-urlencoded")]
    [InlineData("multipart/form-data")]
    public async Task A_form_posted_from_another_site_allows_nothing(string formType)
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        Attempt attempt = NewAttempt(await workspace.Server.Agents.RegisterAsync());
        string approval = JsonSerializer.Serialize(new[] { await workspace.Server.Agents.FormAsync(workspace.Admin.Browser, attempt) }, RemoteJson.OPTIONS);
        string address = $"/{RemoteRoutes.PREFIX}/{RemoteRoutes.RouteOf(nameof(IAgentConsentService), nameof(IAgentConsentService.ApproveAsync))}";
        using HttpClient browser = workspace.Server.CreateDefaultClient(new CookieContainerHandler(workspace.Admin.Browser));
        using StringContent form = new(approval, Encoding.UTF8, formType);

        using HttpResponseMessage refused = await browser.PostAsync(address, form, Ct);

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, refused.StatusCode);
        await using HasanaDbContext db = workspace.OpenDatabase();
        Assert.False(await db.AgentAuthorizationCodes.AnyAsync(code => code.AgentClient.ClientId == attempt.Query.ClientId, Ct));

        using StringContent call = new(approval, Encoding.UTF8, "application/json");
        using HttpResponseMessage allowed = await browser.PostAsync(address, call, Ct);
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        Assert.True(await db.AgentAuthorizationCodes.AnyAsync(code => code.AgentClient.ClientId == attempt.Query.ClientId, Ct));
    }

    [Fact]
    public async Task A_request_naming_a_client_or_address_Hasana_does_not_know_sends_nobody_anywhere()
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        IAgentConsentService consent = workspace.Server.Agents.Consent(workspace.Admin.Browser);
        string clientId = await workspace.Server.Agents.RegisterAsync("Desk helper", "https://desk.example/callback");

        await AssertRefusedAsync(Refusal.UnknownAgentClient, () => consent.DescribeAsync(NewAttempt("nobody").Query, Ct));
        foreach (string address in new[] { "https://desk.example/callback/more", "https://desk.example:8443/callback", "https://DESK.example/callback", "https://other.example/callback" })
        {
            Attempt attempt = NewAttempt(clientId, address);
            await AssertRefusedAsync(Refusal.UnregisteredReturnAddress, () => consent.DescribeAsync(attempt.Query, Ct));
            await AssertRefusedAsync(Refusal.UnregisteredReturnAddress, () => consent.DenyAsync(attempt.Query, Ct));
            await AssertRefusedAsync(Refusal.UnregisteredReturnAddress, () => consent.ApproveAsync(new ApproveAgentForm { Request = attempt.Query }, Ct));
        }
    }

    [Theory]
    [InlineData("http://127.0.0.1:49152/callback", true)]
    [InlineData("http://localhost:5000/callback", false)]
    [InlineData("http://127.0.0.1:5000/other", false)]
    public async Task A_program_on_this_computer_may_come_back_on_any_port_of_the_address_it_registered(string address, bool isAllowed)
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        Attempt attempt = NewAttempt(await workspace.Server.Agents.RegisterAsync(), address);
        IAgentConsentService consent = workspace.Server.Agents.Consent(workspace.Admin.Browser);

        if (isAllowed)
            Assert.Equal(address, (await consent.DescribeAsync(attempt.Query, Ct)).ReturnAddress);
        else
            await AssertRefusedAsync(Refusal.UnregisteredReturnAddress, () => consent.DescribeAsync(attempt.Query, Ct));
    }

    [Theory]
    [InlineData("response_type", "unsupported_response_type")]
    [InlineData("code_challenge", "invalid_request")]
    [InlineData("code_challenge_method", "invalid_request")]
    [InlineData("resource", "invalid_target")]
    public async Task A_faulty_request_is_answered_to_the_client_with_its_state_and_the_issuer_and_no_code(string fault, string error)
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        Attempt attempt = NewAttempt(await workspace.Server.Agents.RegisterAsync());
        AuthorizationQuery query = fault switch
        {
            "response_type" => attempt.Query with { ResponseType = "token" },
            "code_challenge" => attempt.Query with { CodeChallenge = null },
            "code_challenge_method" => attempt.Query with { CodeChallengeMethod = "plain" },
            _ => attempt.Query with { Resource = "https://other.example/mcp" },
        };
        IAgentConsentService consent = workspace.Server.Agents.Consent(workspace.Admin.Browser);

        ConsentView view = await consent.DescribeAsync(query, Ct);
        string approved = await consent.ApproveAsync(new ApproveAgentForm { Request = query }, Ct);

        Assert.Equal(view.FaultyRequestAddress, approved);
        Assert.StartsWith(RETURN_ADDRESS + "?", approved, StringComparison.Ordinal);
        Assert.Equal(error, ParameterOf(approved, "error"));
        Assert.Equal(query.State, ParameterOf(approved, "state"));
        Assert.Equal(ROOT, ParameterOf(approved, "iss"));
        Assert.Equal(string.Empty, ParameterOf(approved, "code"));
    }

    [Fact]
    public async Task Allowing_sends_the_person_back_with_a_code_their_state_and_the_issuer_and_cancelling_with_a_refusal()
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        Attempt attempt = NewAttempt(await workspace.Server.Agents.RegisterAsync());
        IAgentConsentService consent = workspace.Server.Agents.Consent(workspace.Admin.Browser);

        string allowed = await consent.ApproveAsync(new ApproveAgentForm { Request = attempt.Query, PersonId = workspace.Admin.Id }, Ct);
        string cancelled = await consent.DenyAsync(attempt.Query, Ct);

        Assert.StartsWith(RETURN_ADDRESS + "?", allowed, StringComparison.Ordinal);
        Assert.NotEmpty(ParameterOf(allowed, "code"));
        Assert.Equal(attempt.Query.State, ParameterOf(allowed, "state"));
        Assert.Equal(ROOT, ParameterOf(allowed, "iss"));
        Assert.Equal("access_denied", ParameterOf(cancelled, "error"));
        Assert.Equal(ROOT, ParameterOf(cancelled, "iss"));
        Assert.Equal(string.Empty, ParameterOf(cancelled, "code"));
    }

    [Fact]
    public async Task A_code_buys_tokens_that_last_thirty_minutes_with_the_access_the_person_chose_and_only_hashes_are_stored()
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        Attempt attempt = NewAttempt(await workspace.Server.Agents.RegisterAsync()) with { Access = AgentAccess.ReadOnly };
        string code = await workspace.Server.Agents.ApproveAsync(workspace.Admin.Browser, attempt);

        Answer answer = await workspace.Server.Agents.PostTokenAsync(CodeForm(attempt, code));

        Assert.Equal(HttpStatusCode.OK, answer.Status);
        Assert.Equal("Bearer", answer.Text("token_type"));
        Assert.Equal(1800, answer.Body.GetProperty("expires_in").GetInt32());
        Assert.Equal("read", answer.Text("scope"));
        await using HasanaDbContext db = workspace.OpenDatabase();
        string stored = JsonSerializer.Serialize(new
        {
            codes = await db.AgentAuthorizationCodes.Where(row => row.AgentClient.ClientId == attempt.Query.ClientId).Select(row => new { row.Hash }).ToListAsync(Ct),
            connections = await db.AgentConnections.Where(row => row.AgentClient.ClientId == attempt.Query.ClientId).Select(row => new { row.AccessTokenHash, row.RefreshFamilyHash, row.RefreshSecretHash }).ToListAsync(Ct),
        });
        Assert.DoesNotContain(code, stored, StringComparison.Ordinal);
        Assert.DoesNotContain(answer.Text("access_token"), stored, StringComparison.Ordinal);
        Assert.All(answer.Text("refresh_token").Split('.'), part => Assert.DoesNotContain(part, stored, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("code_verifier", "invalid_grant")]
    [InlineData("client_id", "invalid_grant")]
    [InlineData("redirect_uri", "invalid_grant")]
    [InlineData("code", "invalid_grant")]
    [InlineData("resource", "invalid_target")]
    [InlineData("grant_type", "unsupported_grant_type")]
    public async Task A_code_is_bound_to_its_client_return_address_challenge_and_resource(string field, string error)
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        Attempt attempt = NewAttempt(await workspace.Server.Agents.RegisterAsync());
        Dictionary<string, string> right = CodeForm(attempt, await workspace.Server.Agents.ApproveAsync(workspace.Admin.Browser, attempt));
        Dictionary<string, string> wrong = new(right)
        {
            [field] = field switch
            {
                "code_verifier" => new string('v', 43),
                "client_id" => await workspace.Server.Agents.RegisterAsync("Another"),
                "redirect_uri" => "http://127.0.0.1:5001/callback",
                "resource" => "https://other.example/mcp",
                _ => "something else",
            },
        };

        Answer refused = await workspace.Server.Agents.PostTokenAsync(wrong);

        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Equal(error, refused.Text("error"));
        Assert.Equal(HttpStatusCode.OK, (await workspace.Server.Agents.PostTokenAsync(right)).Status);
    }

    [Fact]
    public async Task A_code_lasts_a_minute()
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        Attempt attempt = NewAttempt(await workspace.Server.Agents.RegisterAsync());
        string code = await workspace.Server.Agents.ApproveAsync(workspace.Admin.Browser, attempt);

        workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        Answer answer = await workspace.Server.Agents.PostTokenAsync(CodeForm(attempt, code));

        Assert.Equal("invalid_grant", answer.Text("error"));
    }

    [Fact]
    public async Task A_code_used_twice_ends_the_connection_it_made()
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        Attempt attempt = NewAttempt(await workspace.Server.Agents.RegisterAsync());
        Dictionary<string, string> form = CodeForm(attempt, await workspace.Server.Agents.ApproveAsync(workspace.Admin.Browser, attempt));
        Answer first = await workspace.Server.Agents.PostTokenAsync(form);

        Answer second = await workspace.Server.Agents.PostTokenAsync(form);

        Assert.Equal("invalid_grant", second.Text("error"));
        Assert.Equal(HttpStatusCode.Unauthorized, await workspace.Server.Agents.CallMcpAsync(first.Text("access_token")));
    }

    [Fact]
    public async Task Two_trades_of_one_code_at_the_same_time_make_at_most_one_connection_and_leave_none_standing()
    {
        await using TestWorkspace workspace = await StartAsync(postgres);
        Attempt attempt = NewAttempt(await workspace.Server.Agents.RegisterAsync());
        Dictionary<string, string> form = CodeForm(attempt, await workspace.Server.Agents.ApproveAsync(workspace.Admin.Browser, attempt));

        Answer[] answers = await Task.WhenAll(workspace.Server.Agents.PostTokenAsync(form), workspace.Server.Agents.PostTokenAsync(form));

        Assert.Single(answers, answer => answer.Status == HttpStatusCode.OK);
        await using HasanaDbContext db = workspace.OpenDatabase();
        Assert.NotNull((await db.AgentConnections.SingleAsync(row => row.AgentClient.ClientId == attempt.Query.ClientId, Ct)).EndedAt);
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpClient client, string address) =>
        JsonSerializer.Deserialize<JsonElement>(await client.GetStringAsync(address, Ct));
}
