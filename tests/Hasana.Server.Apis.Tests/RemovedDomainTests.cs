using System.Net;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.TeamSources;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using static Hasana.Server.Apis.Tests.AgentClientCalls;

namespace Hasana.Server.Apis.Tests;

/// <summary>What an admin who removes an allowed email domain ends, and whom it leaves alone.</summary>
public sealed class RemovedDomainTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const string KEPT = "alnoor.example";
    private const string BOTH = "alnoor.example, partner.example";
    private const string ONLY_PARTNER = "partner.example";

    private static readonly TimeSpan RECHECK = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan SECOND = TimeSpan.FromSeconds(1);

    private static readonly ProviderAccount HUDA = new("huda-at-provider", "huda@alnoor.example", Name: "Huda Al-Harbi");
    private static readonly ProviderAccount AT_PARTNER = new("sara-at-provider", "sara@partner.example", Name: "Sara Al-Qahtani");
    private static readonly ProviderAccount AT_KEPT = AT_PARTNER with { Email = "sara@alnoor.example" };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;

    private HasanaSession Server => _workspace.Server;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAloneAsync(postgres);
        await AllowAsync(BOTH);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_provider_session_on_a_removed_domain_ends_at_its_re_check_and_its_person_returns_with_the_domain(bool hasRefreshTokens)
    {
        Server.Provider.HasRefreshTokens = hasRefreshTokens;
        CookieContainer sara = new();
        long id = (await Server.SignInThroughProviderAsync(sara, AT_PARTNER))!.Id;
        CookieContainer omar = await SignInAsync(new ProviderAccount("omar-at-provider", "omar@alnoor.example"));

        await AllowAsync(KEPT);
        Server.Clock.Advance(RECHECK - SECOND);
        Assert.True(await IsLiveAsync(sara));
        Server.Clock.Advance(SECOND);

        Assert.False(await IsLiveAsync(sara));
        Assert.True(await IsLiveAsync(omar));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProviderEmailNotAllowed, () => SignInAsync(AT_PARTNER));
        await AllowAsync(BOTH);
        Assert.Equal(id, (await Server.SignInThroughProviderAsync(sara, AT_PARTNER))?.Id);
        Server.Clock.Advance(RECHECK);
        Assert.True(await IsLiveAsync(sara));
    }

    [Fact]
    public async Task An_open_page_on_a_removed_domain_cannot_reconnect_its_live_updates()
    {
        CookieContainer sara = await SignInAsync(AT_PARTNER);
        await AllowAsync(KEPT);
        Server.Clock.Advance(RECHECK);
        await using HubConnection connection = Server.Connect(sara);

        HttpRequestException refused = await Assert.ThrowsAsync<HttpRequestException>(() => connection.StartAsync(Ct));

        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_agent_from_a_provider_session_on_a_removed_domain_ends_for_good(bool hasRefreshTokens)
    {
        Server.Provider.HasRefreshTokens = hasRefreshTokens;
        CookieContainer sara = await SignInAsync(AT_PARTNER);
        Connected agent = hasRefreshTokens ? await ConnectThroughProviderAsync(sara) : await Server.Agents.ConnectAsync(sara);

        await AllowAsync(KEPT);
        Answer refused = await Server.Agents.PostTokenAsync(RefreshForm(agent));

        Assert.Equal("invalid_grant", refused.Text("error"));
        Assert.Equal(HttpStatusCode.Unauthorized, await Server.Agents.CallMcpAsync(agent.AccessToken));
        await AllowAsync(BOTH);
        Assert.Equal("invalid_grant", (await Server.Agents.PostTokenAsync(RefreshForm(agent))).Text("error"));
    }

    [Fact]
    public async Task Password_and_admin_link_sessions_of_people_on_a_removed_domain_go_on()
    {
        (_, string token) = await AdminSignInLinkTests.IssueAsync(Server);
        CookieContainer linked = new();
        await Server.Api<ISignInService>(linked).SignInWithAdminSignInLinkAsync(new OpenedAdminSignInLink { Token = token }, Ct);

        await AllowAsync(ONLY_PARTNER);
        Server.Clock.Advance(RECHECK);

        Assert.True(await IsLiveAsync(_workspace.Admin.Browser));
        Assert.True(await IsLiveAsync(linked));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_email_of_the_last_provider_sign_in_decides_and_not_the_one_the_person_joined_with(bool isMovedToKept)
    {
        Server.Provider.HasRefreshTokens = false;
        (ProviderAccount joined, ProviderAccount moved) = isMovedToKept ? (AT_PARTNER, AT_KEPT) : (AT_KEPT, AT_PARTNER);
        await SignInAsync(joined);
        CookieContainer sara = await SignInAsync(moved);
        Connected agent = await Server.Agents.ConnectAsync(sara);

        await AllowAsync(KEPT);
        Server.Clock.Advance(RECHECK);

        Assert.Equal(isMovedToKept, await IsLiveAsync(sara));
        Assert.Equal(isMovedToKept ? HttpStatusCode.OK : HttpStatusCode.BadRequest, (await Server.Agents.PostTokenAsync(RefreshForm(agent))).Status);
    }

    [Theory]
    [InlineData(TeamSource.Hasana, true)]
    [InlineData(TeamSource.Hasana, false)]
    [InlineData(TeamSource.ProviderGroups, true)]
    [InlineData(TeamSource.ProviderGroups, false)]
    public async Task The_email_a_re_check_brings_decides_for_every_request_that_shares_it(TeamSource source, bool isMovedToKept)
    {
        ITeamSourceService teams = Server.Api<ITeamSourceService>(_workspace.Admin.Browser);
        await teams.MapGroupAsync(new GroupMappingForm { Group = "admins", IsWorkspaceAdmin = true }, Ct);
        await Server.SignInThroughProviderAsync(_workspace.Admin.Browser, new ProviderAccount("huda-at-provider", _workspace.Admin.Email, Groups: ["admins"]));
        await teams.SwitchAsync(new TeamSourceSwitch { Source = source }, Ct);
        await AdminSignInLinkTests.SignInAsync(Server, _workspace.Admin.Browser);
        (ProviderAccount joined, ProviderAccount moved) = isMovedToKept ? (AT_PARTNER, AT_KEPT) : (AT_KEPT, AT_PARTNER);
        CookieContainer sara = await SignInAsync(joined with { Groups = [] });
        CookieContainer saraAgain = new();
        saraAgain.Add(sara.GetAllCookies());
        Server.Provider.RefreshedAccount = moved with { Groups = [] };

        await AllowAsync(KEPT);
        Server.Clock.Advance(RECHECK);

        Assert.Equal(isMovedToKept, await IsLiveAsync(sara));
        Assert.Equal(isMovedToKept, await IsLiveAsync(saraAgain));
        Assert.Equal(1, Server.Provider.RefreshCount);
    }

    [Fact]
    public async Task A_re_check_that_brings_an_email_the_provider_has_not_verified_ends_the_session()
    {
        CookieContainer sara = await SignInAsync(AT_KEPT);
        Server.Provider.RefreshedAccount = AT_KEPT with { IsEmailVerified = false };

        Server.Clock.Advance(RECHECK);

        Assert.False(await IsLiveAsync(sara));
    }

    [Fact]
    public async Task A_re_check_that_does_not_say_whether_the_email_is_verified_goes_on_by_the_last_verified_one()
    {
        CookieContainer sara = await SignInAsync(AT_KEPT);
        await AllowAsync(KEPT);
        Server.Provider.RefreshedAccount = AT_PARTNER;
        Server.Provider.ChangeRefreshedIdToken = token => token.Claims.Remove("email_verified");

        Server.Clock.Advance(RECHECK);

        Assert.True(await IsLiveAsync(sara));
    }

    [Fact]
    public async Task A_code_an_agent_got_before_the_domain_was_removed_connects_nothing()
    {
        CookieContainer sara = await SignInAsync(AT_PARTNER);
        Attempt attempt = NewAttempt(await Server.Agents.RegisterAsync());
        string code = await AgentSignInTests.ApproveThroughProviderAsync(new AgentSignInTests.Approval(_workspace, sara, attempt), AT_PARTNER);

        await AllowAsync(KEPT);

        Assert.Equal("invalid_grant", (await Server.Agents.PostTokenAsync(CodeForm(attempt, code))).Text("error"));
    }

    [Fact]
    public async Task A_sign_in_refused_for_its_domain_ends_the_persons_other_provider_sessions_too()
    {
        Server.Provider.HasRefreshTokens = false;
        CookieContainer sara = await SignInAsync(AT_KEPT);
        await AllowAsync(KEPT);

        await TestWorkspace.AssertRefusedAsync(Refusal.ProviderEmailNotAllowed, () => SignInAsync(AT_PARTNER));
        Server.Clock.Advance(RECHECK);

        Assert.False(await IsLiveAsync(sara));
    }

    [Fact]
    public async Task A_domain_list_that_would_let_no_workspace_admin_sign_in_is_refused()
    {
        await SignInProviderTests.TurnPasswordSignInOffAsync(Server, _workspace.Admin.Browser);

        await TestWorkspace.AssertRefusedAsync(Refusal.NoAdminCouldSignIn, () => AllowAsync(ONLY_PARTNER));

        Assert.Equal([KEPT, ONLY_PARTNER], (await Settings().GetSettingsAsync(Ct)).Provider!.AllowedDomains);
    }

    [Fact]
    public async Task A_workspace_admins_password_does_not_count_as_a_way_in_while_teams_come_from_the_providers_groups()
    {
        await using HasanaDbContext db = Server.OpenDatabase();
        await db.Organisations.ExecuteUpdateAsync(setters => setters.SetProperty(organisation => organisation.TeamSource, TeamSource.ProviderGroups), Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.NoAdminCouldSignIn, () => AllowAsync(ONLY_PARTNER));
    }

    [Fact]
    public async Task Another_provider_judges_people_by_their_own_email_and_not_the_one_the_old_provider_gave()
    {
        await SignInProviderTests.TurnPasswordSignInOffAsync(Server, _workspace.Admin.Browser);
        await SignInAsync(new ProviderAccount("noor-at-provider", "huda@partner.example"));
        await SignInAsync(HUDA with { Email = "huda@partner.example" });
        await using HasanaDbContext db = Server.OpenDatabase();
        await db.SignInProviders.ExecuteUpdateAsync(setters => setters.SetProperty(provider => provider.Issuer, "https://old.example"), Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.NoAdminCouldSignIn, () => AllowAsync(ONLY_PARTNER));
        await AllowAsync(KEPT);

        Assert.False(await db.People.AnyAsync(person => person.ProviderEmail != null, Ct));
        await Server.SignInThroughProviderAsync(_workspace.Admin.Browser, HUDA);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Password_sign_in_turned_off_while_the_admins_domain_is_removed_never_locks_every_admin_out(bool isSwitchFirst)
    {
        await Server.SignInThroughProviderAsync(_workspace.Admin.Browser, HUDA);
        Func<Task> remove = () => AllowAsync(ONLY_PARTNER);
        Func<Task> turnOff = () => Settings().SwitchPasswordSignInAsync(new PasswordSignInSwitch { IsOn = false }, Ct);

        (Refusal? first, Refusal? second) = await Server.InTurnAsync($"SELECT 1 FROM sign_in_providers FOR UPDATE", isSwitchFirst ? (turnOff, remove) : (remove, turnOff));

        Assert.Equal((null, Refusal.NoAdminCouldSignIn), (first, second));
    }

    [Fact]
    public async Task Password_sign_in_stays_on_while_the_allowed_domains_let_no_workspace_admin_in()
    {
        await Server.SignInThroughProviderAsync(_workspace.Admin.Browser, HUDA);
        await AllowAsync(ONLY_PARTNER);

        await TestWorkspace.AssertRefusedAsync(Refusal.NoAdminCouldSignIn, () => Settings().SwitchPasswordSignInAsync(new PasswordSignInSwitch { IsOn = false }, Ct));

        Assert.True((await Settings().GetSettingsAsync(Ct)).IsPasswordSignInOn);
    }

    [Fact]
    public async Task Password_sign_in_turns_on_again_though_no_workspace_admin_could_use_it()
    {
        await SignInProviderTests.TurnPasswordSignInOffAsync(Server, _workspace.Admin.Browser);
        await using (HasanaDbContext db = Server.OpenDatabase())
        {
            await db.People.ExecuteUpdateAsync(setters => setters.SetProperty(person => person.PasswordHash, (string?)null)
                .SetProperty(person => person.ProviderEmail, "huda@elsewhere.example"), Ct);
        }

        Assert.True((await Settings().SwitchPasswordSignInAsync(new PasswordSignInSwitch { IsOn = true }, Ct)).IsPasswordSignInOn);
    }

    private ISignInProviderService Settings() => Server.Api<ISignInProviderService>(_workspace.Admin.Browser);

    /// <summary>Saves the same provider with <paramref name="domains" /> as its allowed email domains.</summary>
    private Task AllowAsync(string domains) => Settings().ConnectAsync(SignInProviderTests.Form(form => form.AllowedDomains = domains), Ct);

    private async Task<CookieContainer> SignInAsync(ProviderAccount account)
    {
        CookieContainer browser = new();
        await Server.SignInThroughProviderAsync(browser, account);
        return browser;
    }

    private async Task<bool> IsLiveAsync(CookieContainer browser) => (await Server.Api<ISignInService>(browser).GetStateAsync(Ct)).Person is not null;

    /// <summary>Connects an agent Sara allows in <paramref name="browser" />, signing in at the provider again.</summary>
    private async Task<Connected> ConnectThroughProviderAsync(CookieContainer browser)
    {
        Attempt attempt = NewAttempt(await Server.Agents.RegisterAsync());
        string code = await AgentSignInTests.ApproveThroughProviderAsync(new AgentSignInTests.Approval(_workspace, browser, attempt), AT_PARTNER);
        Answer tokens = await Server.Agents.PostTokenAsync(CodeForm(attempt, code));
        return new Connected(attempt.Query.ClientId!, tokens.Text("access_token"), tokens.Text("refresh_token"));
    }
}
