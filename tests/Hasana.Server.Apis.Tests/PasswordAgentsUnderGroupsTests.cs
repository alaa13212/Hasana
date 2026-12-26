using System.Net;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using static Hasana.Server.Apis.Tests.AgentClientCalls;

namespace Hasana.Server.Apis.Tests;

/// <summary>Agents allowed from a password session while the provider's groups are the Team source.</summary>
[Collection<OrganisationTests>]
public sealed class PasswordAgentsUnderGroupsTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;

    private HasanaSession Server => _workspace.Server;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres);
        await SignInProviderTests.ConnectAsync(Server, _workspace.Admin.Browser);
        await SetSourceAsync(TeamSource.ProviderGroups);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task An_agent_a_member_allowed_from_a_password_session_ends_at_its_next_refresh()
    {
        Connected agent = await ConnectBeforeSwitchAsync((await _workspace.AddPersonAsync("Mona Al-Saud")).Browser);
        Server.Provider.IsDown = true;

        Assert.Equal("invalid_grant", (await Server.Agents.PostTokenAsync(RefreshForm(agent))).Text("error"));
    }

    [Fact]
    public async Task An_agent_an_admin_allowed_from_a_password_session_goes_on_only_while_the_provider_fails()
    {
        Connected agent = await ConnectBeforeSwitchAsync(_workspace.Admin.Browser);
        Server.Provider.IsDown = true;
        Answer refreshed = await Server.Agents.PostTokenAsync(RefreshForm(agent));
        Assert.Equal(HttpStatusCode.OK, refreshed.Status);

        Server.Provider.IsDown = false;

        Connected next = new(agent.ClientId, refreshed.Text("access_token"), refreshed.Text("refresh_token"));
        Assert.Equal("invalid_grant", (await Server.Agents.PostTokenAsync(RefreshForm(next))).Text("error"));
    }

    [Fact]
    public async Task No_agent_code_of_an_admins_password_session_connects_while_the_provider_works()
    {
        Attempt attempt = NewAttempt(await Server.Agents.RegisterAsync());
        string code = await Server.Agents.ApproveAsync(_workspace.Admin.Browser, attempt);

        Assert.Equal("invalid_grant", (await Server.Agents.PostTokenAsync(CodeForm(attempt, code))).Text("error"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_provider_is_asked_about_an_agent_once_and_with_no_transaction_open(bool isRefresh)
    {
        Attempt attempt = NewAttempt(await Server.Agents.RegisterAsync());
        Dictionary<string, string> form = isRefresh ? RefreshForm(await ConnectBeforeSwitchAsync(_workspace.Admin.Browser)) : CodeForm(attempt, await Server.Agents.ApproveAsync(_workspace.Admin.Browser, attempt));
        int asked = 0;
        int held = 0;
        Server.Provider.AnswerTokens = _ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        Server.Provider.WhileConfigurationIsRead = async () =>
        {
            asked++;
            await using HasanaDbContext db = Server.OpenDatabase();
            held += await db.Database.SqlQueryRaw<int>(
                "SELECT count(*)::int AS \"Value\" FROM pg_stat_activity WHERE datname = current_database() AND state LIKE 'idle in transaction%'").SingleAsync(Ct);
        };

        Assert.Equal(HttpStatusCode.OK, (await Server.Agents.PostTokenAsync(form)).Status);

        Assert.Equal((1, 0), (asked, held));
    }

    [Fact]
    public async Task A_refused_client_shows_at_a_provider_that_also_refuses_the_callback_address()
    {
        Connected agent = await ConnectBeforeSwitchAsync(_workspace.Admin.Browser);
        Server.Provider.IsCallbackRefused = true;
        Server.Provider.IsClientRefused = true;
        Server.Provider.AnswerTokens = grant => grant == "client_credentials" ? FakeSignInProvider.Refusal(HttpStatusCode.BadRequest, "unsupported_grant_type") : null;

        Assert.Equal(HttpStatusCode.OK, (await Server.Agents.PostTokenAsync(RefreshForm(agent))).Status);
    }

    private async Task SetSourceAsync(TeamSource source)
    {
        await using HasanaDbContext db = Server.OpenDatabase();
        await db.Organisations.ExecuteUpdateAsync(setters => setters.SetProperty(organisation => organisation.TeamSource, source), Ct);
    }

    /// <summary>The agent the person in <paramref name="browser" /> allowed while teams were still managed in Hasana.</summary>
    private async Task<Connected> ConnectBeforeSwitchAsync(CookieContainer browser)
    {
        await SetSourceAsync(TeamSource.Hasana);
        Connected agent = await Server.Agents.ConnectAsync(browser);
        await SetSourceAsync(TeamSource.ProviderGroups);
        return agent;
    }
}
