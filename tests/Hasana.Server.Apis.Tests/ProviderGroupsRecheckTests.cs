using System.Net;
using System.Security.Cryptography;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.TeamSources;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using static Hasana.Server.Apis.Tests.AgentClientCalls;

namespace Hasana.Server.Apis.Tests;

/// <summary>How the sessions and agents of people from the provider follow its groups at their re-checks.</summary>
public sealed class ProviderGroupsRecheckTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const string GROUPS_READ_AT_ITEM = "hasana.groups-read-at";
    private const string MEMBERSHIP_ADDED = "INSERT INTO team_memberships";

    private static readonly TimeSpan RECHECK = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan DAY = TimeSpan.FromHours(24);
    private static readonly TimeSpan SECOND = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan TIMEOUT = TimeSpan.FromSeconds(30);

    /// <summary>Sara as she signs in: a workspace admin and a member of Art.</summary>
    private static readonly ProviderAccount SARA = new("sara-at-provider", "sara@alnoor.example", Name: "Sara Al-Qahtani", Groups: ["admins", "artists"]);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly BeforeQuery _membershipAdded = new(MEMBERSHIP_ADDED);
    private TestWorkspace _workspace = null!;
    private long _art;

    private HasanaSession Server => _workspace.Server;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAloneAsync(postgres);
        _workspace.Server.Intercept(_membershipAdded);
        _art = await _workspace.CreateTeamAsync("Art");
        await SignInProviderTests.ConnectAsync(Server, _workspace.Admin.Browser);
        ITeamSourceService source = Server.Api<ITeamSourceService>(_workspace.Admin.Browser);
        await source.MapGroupAsync(new GroupMappingForm { Group = "admins", IsWorkspaceAdmin = true }, Ct);
        await source.MapGroupAsync(new GroupMappingForm { Group = "artists", TeamId = _art, Role = TeamRole.Member }, Ct);
        await Server.SignInThroughProviderAsync(_workspace.Admin.Browser, new ProviderAccount("huda-at-provider", _workspace.Admin.Email, Groups: ["admins"]));
        await SetSourceAsync(TeamSource.ProviderGroups);
        await AdminSignInLinkTests.SignInAsync(Server, _workspace.Admin.Browser);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Roles_the_provider_took_away_are_gone_in_the_very_request_that_re_checks()
    {
        CookieContainer sara = await SignInAsync(SARA);
        Server.Provider.RefreshedAccount = SARA with { Groups = ["interns"] };
        Server.Clock.Advance(RECHECK - SECOND);
        Assert.NotEmpty(await Server.Api<IPersonService>(sara).ListAsync(Ct));

        Server.Clock.Advance(SECOND);

        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => Server.Api<ITeamSourceService>(sara).GetAsync(Ct));
        Assert.Empty(await MembersOfArtAsync());
        Assert.True(await IsLiveAsync(sara));
    }

    [Fact]
    public async Task Roles_the_provider_added_arrive_at_the_re_check()
    {
        CookieContainer sara = await SignInAsync(SARA with { Groups = [] });
        Server.Provider.RefreshedAccount = SARA;

        Server.Clock.Advance(RECHECK);

        Assert.True((await StateAsync(sara)).Person?.IsWorkspaceAdmin);
        Assert.Equal(["Sara Al-Qahtani"], await MembersOfArtAsync());
    }

    [Fact]
    public async Task An_empty_list_of_groups_takes_every_role_away_and_counts_as_read()
    {
        CookieContainer sara = await SignInAsync(SARA);
        Server.Provider.RefreshedAccount = SARA with { Groups = [] };

        Server.Clock.Advance(DAY - RECHECK);
        Assert.False((await StateAsync(sara)).Person?.IsWorkspaceAdmin);
        Assert.Empty(await MembersOfArtAsync());

        Server.Clock.Advance(DAY);
        Assert.True(await IsLiveAsync(sara));
    }

    [Theory]
    [InlineData(BadToken.Issuer)]
    [InlineData(BadToken.Audience)]
    [InlineData(BadToken.Signature)]
    [InlineData(BadToken.Time)]
    [InlineData(BadToken.Subject)]
    [InlineData(BadToken.TimeOfIssue)]
    public async Task An_ID_token_that_fails_a_check_of_the_sign_in_ends_the_session_and_changes_no_role(BadToken fault)
    {
        CookieContainer sara = await SignInAsync(SARA);
        Server.Provider.RefreshedAccount = SARA with { Groups = [], Subject = fault == BadToken.Subject ? "huda-at-provider" : SARA.Subject };
        Server.Provider.ChangeRefreshedIdToken = token => Spoil(token, fault);

        Server.Clock.Advance(RECHECK);

        Assert.False(await IsLiveAsync(sara));
        Assert.Equal(["Sara Al-Qahtani"], await MembersOfArtAsync());
    }

    [Theory]
    [InlineData(Silence.NoIdToken)]
    [InlineData(Silence.NoGroupsClaim)]
    [InlineData(Silence.NoRefreshToken)]
    public async Task A_session_whose_groups_are_not_sent_again_ends_24_hours_after_they_were_last_read(Silence silence)
    {
        Server.Provider.HasRefreshTokens = silence != Silence.NoRefreshToken;
        CookieContainer sara = await SignInAsync(SARA);
        Server.Provider.RefreshedAccount = silence == Silence.NoGroupsClaim ? SARA with { Groups = null } : null;

        for (int hour = 1; hour < 24; hour++)
        {
            Server.Clock.Advance(TimeSpan.FromHours(1));
            Assert.True(await IsLiveAsync(sara));
        }

        Server.Clock.Advance(TimeSpan.FromMinutes(45));
        Assert.True(await IsLiveAsync(sara));
        Server.Clock.Advance(TimeSpan.FromMinutes(15) - SECOND);
        Assert.True(await IsLiveAsync(sara));
        Server.Clock.Advance(SECOND);

        Assert.False(await IsLiveAsync(sara));
        Assert.True(await IsLiveAsync(_workspace.Admin.Browser));
    }

    [Fact]
    public async Task Groups_sent_again_give_the_session_another_24_hours()
    {
        CookieContainer sara = await SignInAsync(SARA);
        Server.Provider.RefreshedAccount = SARA;
        Server.Clock.Advance(TimeSpan.FromHours(10));
        Assert.True(await IsLiveAsync(sara));
        Server.Provider.RefreshedAccount = null;

        Server.Clock.Advance(DAY - SECOND);
        Assert.True(await IsLiveAsync(sara));

        Server.Clock.Advance(SECOND);
        Assert.False(await IsLiveAsync(sara));
    }

    [Fact]
    public async Task An_old_ID_token_sent_again_gives_no_more_time_than_its_own_24_hours()
    {
        DateTime signedInAt = Server.Clock.GetUtcNow().UtcDateTime;
        CookieContainer sara = await SignInAsync(SARA);
        Server.Provider.RefreshedAccount = SARA;
        Server.Provider.ChangeRefreshedIdToken = token =>
        {
            token.IssuedAt = signedInAt;
            token.NotBefore = signedInAt;
        };
        Server.Clock.Advance(TimeSpan.FromHours(10));
        Assert.True(await IsLiveAsync(sara));

        Server.Clock.Advance(TimeSpan.FromHours(14) - SECOND);
        Assert.True(await IsLiveAsync(sara));
        Server.Clock.Advance(SECOND);

        Assert.False(await IsLiveAsync(sara));
    }

    [Fact]
    public async Task An_ID_token_from_a_provider_whose_clock_is_ahead_counts_from_when_Hasana_asked()
    {
        CookieContainer sara = await SignInAsync(SARA);
        Server.Provider.RefreshedAccount = SARA;
        Server.Provider.ChangeRefreshedIdToken = token => token.IssuedAt += TimeSpan.FromMinutes(4);
        Server.Clock.Advance(RECHECK);
        Assert.True(await IsLiveAsync(sara));
        Server.Provider.RefreshedAccount = null;

        Server.Clock.Advance(DAY);

        Assert.False(await IsLiveAsync(sara));
    }

    [Fact]
    public async Task Two_requests_that_re_check_at_once_share_one_reading_of_the_groups()
    {
        CookieContainer sara = await SignInAsync(SARA);
        CookieContainer saraAgain = new();
        saraAgain.Add(sara.GetAllCookies());
        Server.Provider.RefreshedAccount = SARA with { Groups = ["artists"] };
        Server.Clock.Advance(RECHECK);
        Task<SignInState>? second = null;
        Server.Provider.WhileConfigurationIsRead = async () =>
        {
            Server.Provider.WhileConfigurationIsRead = null;
            second = StateAsync(saraAgain);
            await Server.WaitForBlockedAsync(1);
        };

        SignInState first = await StateAsync(sara);

        Assert.False(first.Person?.IsWorkspaceAdmin);
        Assert.False((await second!).Person?.IsWorkspaceAdmin);
        Assert.Equal(1, Server.Provider.RefreshCount);
        Assert.Equal(["Sara Al-Qahtani"], await MembersOfArtAsync());
        Server.Provider.RefreshedAccount = null;
        Server.Clock.Advance(DAY - SECOND);
        Assert.True(await IsLiveAsync(sara));
        Assert.True(await IsLiveAsync(saraAgain));
    }

    [Fact]
    public async Task Two_sessions_of_one_person_that_re_check_at_once_both_follow_the_groups()
    {
        CookieContainer desk = await SignInAsync(SARA with { Groups = [] });
        CookieContainer phone = await SignInAsync(SARA with { Groups = [] });
        long id = (await StateAsync(desk)).Person!.Id;
        Server.Provider.RefreshedAccount = SARA;
        Server.Clock.Advance(RECHECK);
        RivalChange holding = new($"SELECT 1 FROM people WHERE id = {id} FOR NO KEY UPDATE", _ => Server.WaitForBlockedAsync(2));

        await holding.GoFirstAsync(Server, async () => Assert.All(await Task.WhenAll(StateAsync(desk), StateAsync(phone)), state => Assert.True(state.Person?.IsWorkspaceAdmin)));

        Assert.Equal(["Sara Al-Qahtani"], await MembersOfArtAsync());
        Assert.Equal(2, Server.Provider.RefreshCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Groups_that_take_an_owners_team_away_do_not_hold_them_while_they_wait_for_the_project(bool isSigningIn)
    {
        CookieContainer sara = await SignInAsync(SARA);
        long id = (await StateAsync(sara)).Person!.Id;
        long owned = await Server.Api<IProjectService>(sara).CreateProjectAsync(new NewProjectForm { Name = "Atlas", TeamId = _art }, Ct);
        ProviderAccount moved = SARA with { Email = "sara.q@alnoor.example", Groups = [] };
        Server.Provider.RefreshedAccount = moved;
        Server.Clock.Advance(RECHECK);
        RivalChange adding = new($"SELECT 1 FROM projects WHERE id = {owned} FOR NO KEY UPDATE",
            db => db.Database.ExecuteSqlAsync($"SELECT 1 FROM people WHERE id = {id} FOR SHARE NOWAIT", Ct));

        await adding.GoFirstAsync(Server, isSigningIn ? () => SignInAsync(moved) : async () => Assert.True(await IsLiveAsync(sara)));

        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.Null((await db.Projects.SingleAsync(project => project.Id == owned, Ct)).OwnerId);
    }

    [Fact]
    public async Task A_re_check_holds_the_groups_it_has_seen_in_the_order_of_their_names()
    {
        CookieContainer sara = await SignInAsync(SARA with { Groups = ["zebras", "artists"] });
        Server.Provider.RefreshedAccount = SARA with { Groups = ["zebras", "artists"] };
        Server.Clock.Advance(RECHECK);
        RivalChange other = new($"SELECT 1 FROM seen_groups WHERE name = 'artists' FOR UPDATE",
            db => db.Database.ExecuteSqlAsync($"SELECT 1 FROM seen_groups WHERE name = 'zebras' FOR UPDATE NOWAIT", Ct));

        await other.GoFirstAsync(Server, async () => Assert.True(await IsLiveAsync(sara)));
    }

    [Theory]
    [InlineData(TeamSource.Hasana)]
    [InlineData(TeamSource.ProviderGroups)]
    public async Task A_re_check_follows_the_Team_source_as_it_is_once_the_provider_has_answered(TeamSource switchedTo)
    {
        await SetSourceAsync(TeamSource.ProviderGroups);
        CookieContainer sara = await SignInAsync(SARA);
        await SetSourceAsync(switchedTo == TeamSource.Hasana ? TeamSource.ProviderGroups : TeamSource.Hasana);
        Server.Provider.RefreshedAccount = SARA with { Groups = [] };
        Server.Clock.Advance(RECHECK);
        Server.Provider.WhileTokensAreSent = () =>
        {
            Server.Provider.WhileTokensAreSent = null;
            return SetSourceAsync(switchedTo);
        };

        SignInState state = await StateAsync(sara);

        Assert.Equal(switchedTo == TeamSource.Hasana, state.Person?.IsWorkspaceAdmin);
        Assert.Equal(switchedTo == TeamSource.Hasana ? ["Sara Al-Qahtani"] : [], await MembersOfArtAsync());
    }

    [Theory]
    [InlineData(TeamSource.Hasana)]
    [InlineData(TeamSource.ProviderGroups)]
    public async Task A_person_deactivated_while_the_provider_answers_loses_the_session_and_gets_no_role(TeamSource source)
    {
        CookieContainer sara = await SignInAsync(SARA with { Groups = [] });
        long id = (await StateAsync(sara)).Person!.Id;
        await SetSourceAsync(source);
        Server.Provider.RefreshedAccount = SARA;
        Server.Clock.Advance(RECHECK);
        Server.Provider.WhileTokensAreSent = () => DeactivateDirectlyAsync(id);

        Assert.False(await IsLiveAsync(sara));

        await AssertNoRoleAsync(id);
    }

    [Fact]
    public async Task A_person_deactivated_while_the_re_check_waits_for_them_gets_no_role()
    {
        CookieContainer sara = await SignInAsync(SARA with { Groups = [] });
        long id = (await StateAsync(sara)).Person!.Id;
        Server.Provider.RefreshedAccount = SARA;
        Server.Clock.Advance(RECHECK);
        RivalChange deactivating = new($"SELECT 1 FROM people WHERE id = {id} FOR NO KEY UPDATE", db => DeactivateAsync(db, id));

        await deactivating.GoFirstAsync(Server, async () => Assert.False(await IsLiveAsync(sara)));

        await AssertNoRoleAsync(id);
    }

    [Theory]
    [InlineData(TeamSource.Hasana)]
    [InlineData(TeamSource.ProviderGroups)]
    public async Task An_agent_whose_person_is_deactivated_while_the_provider_answers_ends(TeamSource source)
    {
        CookieContainer sara = await SignInAsync(SARA);
        long id = (await StateAsync(sara)).Person!.Id;
        Connected agent = await ConnectThroughProviderAsync(sara);
        await SetSourceAsync(source);
        Server.Provider.RefreshedAccount = SARA with { Groups = [] };
        Server.Provider.WhileTokensAreSent = () => DeactivateDirectlyAsync(id);

        Assert.Equal("invalid_grant", (await Server.Agents.PostTokenAsync(RefreshForm(agent))).Text("error"));

        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.NotNull((await db.AgentConnections.SingleAsync(Ct)).EndedAt);
        Assert.True(await db.TeamMemberships.AnyAsync(membership => membership.PersonId == id, Ct));
    }

    [Theory]
    [InlineData(TeamSource.Hasana)]
    [InlineData(TeamSource.ProviderGroups)]
    public async Task An_admin_who_deactivates_a_person_while_their_agent_refreshes_ends_the_agent(TeamSource source)
    {
        CookieContainer sara = await SignInAsync(SARA);
        long id = (await StateAsync(sara)).Person!.Id;
        Connected agent = await ConnectThroughProviderAsync(sara);
        await SetSourceAsync(source);
        Server.Provider.RefreshedAccount = SARA;
        Task? deactivating = null;
        Server.Provider.WhileTokensAreSent = async () =>
        {
            Server.Provider.WhileTokensAreSent = null;
            deactivating = Server.Api<IPersonService>(_workspace.Admin.Browser).DeactivateAsync(id, Ct);
            await Server.WaitForBlockedAsync(1);
        };

        Answer refreshed = await Server.Agents.PostTokenAsync(RefreshForm(agent));
        await deactivating!;

        Assert.Contains(refreshed.Status, new[] { HttpStatusCode.OK, HttpStatusCode.BadRequest });
        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.NotNull((await db.AgentConnections.SingleAsync(Ct)).EndedAt);
        Assert.NotNull((await db.People.SingleAsync(person => person.Id == id, Ct)).DeactivatedAt);
        if (refreshed.Status == HttpStatusCode.OK)
            Assert.Equal(HttpStatusCode.Unauthorized, await Server.Agents.CallMcpAsync(refreshed.Text("access_token")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Two_requests_that_share_a_trade_share_when_its_groups_were_read(bool isSentAgain)
    {
        CookieContainer sara = await SignInAsync(SARA);
        CookieContainer saraAgain = new();
        saraAgain.Add(sara.GetAllCookies());
        Server.Provider.RefreshedAccount = isSentAgain ? SARA with { Groups = ["artists"] } : null;
        Server.Clock.Advance(RECHECK);
        Assert.True(await IsLiveAsync(sara));
        Server.Clock.Advance(TimeSpan.FromSeconds(30));
        Assert.Equal(!isSentAgain, (await StateAsync(saraAgain)).Person?.IsWorkspaceAdmin);
        Assert.Equal(1, Server.Provider.RefreshCount);
        Server.Provider.RefreshedAccount = null;

        Server.Clock.Advance((isSentAgain ? DAY : DAY - RECHECK) - TimeSpan.FromSeconds(31));
        Assert.True(await IsLiveAsync(sara));
        Assert.True(await IsLiveAsync(saraAgain));

        Server.Clock.Advance(SECOND);
        Assert.False(await IsLiveAsync(sara));
        Assert.False(await IsLiveAsync(saraAgain));
    }

    [Fact]
    public async Task Following_the_groups_again_after_a_lost_race_asks_the_provider_only_once()
    {
        CookieContainer sara = await SignInAsync(SARA with { Groups = [] });
        long id = (await StateAsync(sara)).Person!.Id;
        Server.Provider.RefreshedAccount = SARA;
        _membershipAdded.Run(async () =>
        {
            await using HasanaDbContext db = _workspace.OpenDatabase();
            db.TeamMemberships.Add(new TeamMembership { TeamId = _art, PersonId = id, Role = TeamRole.Guest });
            await db.SaveChangesAsync(Ct);
        });

        Server.Clock.Advance(RECHECK);

        Assert.True(await IsLiveAsync(sara));
        Assert.Equal(TeamRole.Member, Assert.Single(await _workspace.Admin.Teams.GetMembersAsync(_art, Ct)).Role);
        Server.Clock.Advance(RECHECK);
        Assert.True(await IsLiveAsync(sara));
        Assert.Equal(2, Server.Provider.RefreshCount);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_session_with_no_record_of_its_groups_goes_on_only_when_the_re_check_reads_them(bool isSentAgain)
    {
        CookieContainer sara = await SignInAsync(SARA);
        SessionRecheckTests.Forget(GROUPS_READ_AT_ITEM, (Server, sara));
        Server.Provider.RefreshedAccount = isSentAgain ? SARA : null;

        Server.Clock.Advance(RECHECK);

        Assert.Equal(isSentAgain, await IsLiveAsync(sara));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_session_open_as_the_Team_source_switches_to_the_groups_goes_on_only_when_the_re_check_reads_them(bool isSentAgain)
    {
        await SetSourceAsync(TeamSource.Hasana);
        CookieContainer sara = await SignInAsync(SARA);
        await SetSourceAsync(TeamSource.ProviderGroups);
        Server.Provider.RefreshedAccount = isSentAgain ? SARA : null;

        Server.Clock.Advance(RECHECK);

        Assert.Equal(isSentAgain, await IsLiveAsync(sara));
        Assert.Equal(isSentAgain ? ["Sara Al-Qahtani"] : [], await MembersOfArtAsync());
    }

    [Fact]
    public async Task While_Hasana_is_the_Team_source_re_checks_read_no_groups_and_end_no_session()
    {
        CookieContainer sara = await SignInAsync(SARA);
        await SetSourceAsync(TeamSource.Hasana);
        Server.Provider.RefreshedAccount = SARA with { Groups = [] };
        Server.Provider.ChangeRefreshedIdToken = token => Spoil(token, BadToken.Audience);

        Server.Clock.Advance(RECHECK);
        Assert.True((await StateAsync(sara)).Person?.IsWorkspaceAdmin);
        Server.Clock.Advance(DAY);

        Assert.True((await StateAsync(sara)).Person?.IsWorkspaceAdmin);
        Assert.Equal(["Sara Al-Qahtani"], await MembersOfArtAsync());
    }

    [Fact]
    public async Task An_open_page_is_told_when_its_groups_are_24_hours_old_and_cannot_return()
    {
        CookieContainer sara = await SignInAsync(SARA);
        Server.Clock.Advance(DAY - TimeSpan.FromMinutes(3));
        TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using HubConnection connection = Server.Connect(sara);
        connection.Closed += CloseAsync;
        await connection.StartAsync(Ct);

        Server.Clock.Advance(TimeSpan.FromMinutes(3) - SECOND);
        Assert.False(closed.Task.IsCompleted);
        Server.Clock.Advance(SECOND);

        await closed.Task.WaitAsync(TIMEOUT, Ct);
        HttpRequestException refused = await Assert.ThrowsAsync<HttpRequestException>(() => connection.StartAsync(Ct));
        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        return;

        Task CloseAsync(Exception? exception)
        {
            closed.TrySetResult();
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task An_agents_refresh_sets_its_persons_roles_from_the_groups_sent_again()
    {
        Connected agent = await ConnectThroughProviderAsync(await SignInAsync(SARA));
        Server.Provider.RefreshedAccount = SARA with { Groups = [] };

        Answer refreshed = await Server.Agents.PostTokenAsync(RefreshForm(agent));

        Assert.Equal(HttpStatusCode.OK, refreshed.Status);
        Assert.Empty(await MembersOfArtAsync());
    }

    [Fact]
    public async Task An_agents_refresh_with_a_bad_ID_token_ends_the_connection()
    {
        Connected agent = await ConnectThroughProviderAsync(await SignInAsync(SARA));
        Server.Provider.RefreshedAccount = SARA;
        Server.Provider.ChangeRefreshedIdToken = token => Spoil(token, BadToken.Signature);

        Answer refused = await Server.Agents.PostTokenAsync(RefreshForm(agent));

        Assert.Equal("invalid_grant", refused.Text("error"));
        Assert.Equal(HttpStatusCode.Unauthorized, await Server.Agents.CallMcpAsync(agent.AccessToken));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_agent_ends_24_hours_after_the_groups_of_its_session_were_last_read(bool hasRefreshTokens)
    {
        Server.Provider.HasRefreshTokens = hasRefreshTokens;
        CookieContainer sara = await SignInAsync(SARA);
        Connected agent = hasRefreshTokens ? await ConnectThroughProviderAsync(sara) : await Server.Agents.ConnectAsync(sara);
        Server.Clock.Advance(DAY - TimeSpan.FromMinutes(10));

        Answer refreshed = await Server.Agents.PostTokenAsync(RefreshForm(agent));

        Assert.Equal(600, refreshed.Body.GetProperty("expires_in").GetInt32());
        Connected next = new(agent.ClientId, refreshed.Text("access_token"), refreshed.Text("refresh_token"));
        Server.Clock.Advance(TimeSpan.FromMinutes(10) - SECOND);
        Assert.NotEqual(HttpStatusCode.Unauthorized, await Server.Agents.CallMcpAsync(next.AccessToken));
        Server.Clock.Advance(SECOND);
        Assert.Equal(HttpStatusCode.Unauthorized, await Server.Agents.CallMcpAsync(next.AccessToken));
        Assert.Equal("invalid_grant", (await Server.Agents.PostTokenAsync(RefreshForm(next))).Text("error"));
    }

    [Fact]
    public async Task An_agent_allowed_before_the_Team_source_switched_to_the_groups_ends_at_its_next_refresh_when_they_are_not_sent()
    {
        await SetSourceAsync(TeamSource.Hasana);
        Connected agent = await ConnectThroughProviderAsync(await SignInAsync(SARA));
        await SetSourceAsync(TeamSource.ProviderGroups);

        Assert.Equal("invalid_grant", (await Server.Agents.PostTokenAsync(RefreshForm(agent))).Text("error"));
    }

    private static void Spoil(SecurityTokenDescriptor token, BadToken fault)
    {
        switch (fault)
        {
            case BadToken.Issuer:
                token.Issuer = "https://login.other.example";
                break;
            case BadToken.Audience:
                token.Audience = "another-client";
                break;
            case BadToken.Signature:
                token.SigningCredentials = new SigningCredentials(new RsaSecurityKey(RSA.Create(2048)) { KeyId = "fake-key" }, SecurityAlgorithms.RsaSha256);
                break;
            case BadToken.TimeOfIssue:
                token.IssuedAt = null;
                break;
            case BadToken.Time:
                token.NotBefore -= TimeSpan.FromHours(1);
                token.Expires -= TimeSpan.FromHours(1);
                break;
        }
    }

    private async Task<CookieContainer> SignInAsync(ProviderAccount account)
    {
        CookieContainer browser = new();
        await Server.SignInThroughProviderAsync(browser, account);
        return browser;
    }

    private Task<SignInState> StateAsync(CookieContainer browser) => Server.Api<ISignInService>(browser).GetStateAsync(Ct);

    private async Task<bool> IsLiveAsync(CookieContainer browser) => (await StateAsync(browser)).Person is not null;

    private async Task<string[]> MembersOfArtAsync() =>
        (await _workspace.Admin.Teams.GetMembersAsync(_art, Ct)).Select(member => member.Name).ToArray();

    private static Task DeactivateAsync(HasanaDbContext db, long personId) => db.People.Where(person => person.Id == personId)
        .ExecuteUpdateAsync(setters => setters.SetProperty(person => person.DeactivatedAt, HasanaServer.START), Ct);

    private async Task DeactivateDirectlyAsync(long personId)
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await DeactivateAsync(db, personId);
    }

    /// <summary>Fails when the person with <paramref name="personId" /> is in a team or a workspace admin.</summary>
    private async Task AssertNoRoleAsync(long personId)
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.False(await db.TeamMemberships.AnyAsync(membership => membership.PersonId == personId, Ct));
        Assert.False((await db.People.SingleAsync(person => person.Id == personId, Ct)).IsWorkspaceAdmin);
    }

    private Task SetSourceAsync(TeamSource source) =>
        Server.Api<ITeamSourceService>(_workspace.Admin.Browser).SwitchAsync(new TeamSourceSwitch { Source = source }, Ct);

    /// <summary>Connects an agent Sara allows in <paramref name="browser" />, signing in at the provider again.</summary>
    private async Task<Connected> ConnectThroughProviderAsync(CookieContainer browser)
    {
        Attempt attempt = NewAttempt(await Server.Agents.RegisterAsync());
        string code = await AgentSignInTests.ApproveThroughProviderAsync(new AgentSignInTests.Approval(_workspace, browser, attempt), SARA);
        Answer tokens = await Server.Agents.PostTokenAsync(CodeForm(attempt, code));
        return new Connected(attempt.Query.ClientId!, tokens.Text("access_token"), tokens.Text("refresh_token"));
    }

    /// <summary>What is wrong with an ID token.</summary>
    public enum BadToken
    {
        Issuer,
        Audience,
        Signature,
        Time,
        TimeOfIssue,
        Subject,
    }

    /// <summary>Why a re-check reads no groups.</summary>
    public enum Silence
    {
        NoIdToken,
        NoGroupsClaim,
        NoRefreshToken,
    }
}
