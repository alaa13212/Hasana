using System.Net;
using Hasana.Application.Refusals;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Hasana.Server.Apis.Tests.AgentClientCalls;

namespace Hasana.Server.Apis.Tests;

/// <summary>How a completed password reset, and an authenticator code added or removed, end the person's agents.</summary>
public sealed class SecurityChangeEndsAgentsTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const string CODE_ADDED = "INSERT INTO agent_authorization_codes";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly BeforeQuery _codeAdded = new(CODE_ADDED);
    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _huda = null!;
    private TestWorkspace.Member _mona = null!;

    private HasanaSession Server => _workspace.Server;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres, builder =>
        {
            HasanaServer.WebOnly(builder);
            builder.ConfigureTestServices(services => services.ConfigureDbContext<HasanaDbContext>(options => options.AddInterceptors(_codeAdded)));
        });
        long art = await _workspace.CreateTeamAsync("Art");
        _huda = await _workspace.AddPersonToAsync("Huda Karim", (art, TeamRole.Member));
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Theory]
    [InlineData(SecurityChange.PasswordReset)]
    [InlineData(SecurityChange.CodeAdded)]
    [InlineData(SecurityChange.CodeRemoved)]
    public async Task Agent_connections_and_codes_no_agent_has_used_end_at_once(SecurityChange change)
    {
        AccountBrowsers browsers = new(_workspace, _huda);
        if (change == SecurityChange.CodeRemoved)
            await browsers.AddCodeAndWaitAsync(_huda.Browser);

        Connected agent = await Server.Agents.ConnectAsync(_huda.Browser);
        Connected monas = await Server.Agents.ConnectAsync(_mona.Browser);
        (Attempt attempt, string code) = await ApproveAsync();

        await (change switch
        {
            SecurityChange.PasswordReset => _workspace.ResetPasswordAsync(_huda, new CookieContainer()),
            SecurityChange.CodeAdded => browsers.AddCodeAsync(_huda.Browser),
            _ => browsers.RemoveCodeAsync(_huda.Browser),
        });

        Assert.Equal(HttpStatusCode.Unauthorized, await Server.Agents.CallMcpAsync(agent.AccessToken));
        Assert.Equal(HttpStatusCode.BadRequest, (await Server.Agents.PostTokenAsync(RefreshForm(agent))).Status);
        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.False(await db.AgentAuthorizationCodes.AnyAsync(candidate => candidate.PersonId == _huda.Id && candidate.ConnectionId == null, Ct));
        Assert.Equal(HttpStatusCode.BadRequest, (await Server.Agents.PostTokenAsync(CodeForm(attempt, code))).Status);
        Assert.Equal(HttpStatusCode.OK, await Server.Agents.CallMcpAsync(monas.AccessToken));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_agent_connecting_during_a_reset_is_left_with_no_connection(bool isResetFirst)
    {
        (Attempt attempt, string code) = await ApproveAsync();
        Answer? answer = null;
        await using HasanaDbContext db = _workspace.OpenDatabase();

        Func<Task> connect = async () => answer = await Server.Agents.PostTokenAsync(CodeForm(attempt, code));
        Func<Task> reset = await _workspace.PrepareResetAsync(_huda);
        await Server.InTurnAsync(
            isResetFirst ? $"SELECT 1 FROM people WHERE id = {_huda.Id} FOR NO KEY UPDATE" : (FormattableString)$"SELECT 1 FROM agent_authorization_codes FOR UPDATE",
            isResetFirst ? (reset, connect) : (connect, reset));

        Assert.Equal(isResetFirst ? HttpStatusCode.BadRequest : HttpStatusCode.OK, answer!.Status);
        Assert.False(await db.AgentConnections.AnyAsync(connection => connection.PersonId == _huda.Id && connection.EndedAt == null, Ct));
    }

    [Fact]
    public async Task A_code_an_old_session_gets_as_the_reset_completes_connects_no_agent()
    {
        _codeAdded.Run(await _workspace.PrepareResetAsync(_huda));

        (Attempt attempt, string code) = await ApproveAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await Server.Agents.PostTokenAsync(CodeForm(attempt, code))).Status);
    }

    [Fact]
    public async Task A_session_from_before_the_reset_allows_no_agent_while_it_waits_for_its_re_check()
    {
        CookieContainer here = new();
        await _workspace.ResetPasswordAsync(_huda, here);

        await TestWorkspace.AssertRefusedAsync(Refusal.SessionEndedBySecurityChange, ApproveAsync);

        Connected agent = await Server.Agents.ConnectAsync(here);
        Assert.Equal(HttpStatusCode.OK, (await Server.Agents.PostTokenAsync(RefreshForm(agent))).Status);
    }

    /// <summary>Huda allows an agent in the session she had from the start; the code its client gets.</summary>
    private async Task<(Attempt Attempt, string Code)> ApproveAsync()
    {
        Attempt attempt = NewAttempt(await Server.Agents.RegisterAsync());
        string code = await Server.Agents.ApproveAsync(_huda.Browser, attempt);
        Assert.NotEmpty(code);
        return (attempt, code);
    }

    /// <summary>What a person changed about how they sign in.</summary>
    public enum SecurityChange
    {
        PasswordReset,
        CodeAdded,
        CodeRemoved,
    }
}
