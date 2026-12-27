using System.Net;
using Hasana.Application.Agents;
using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Application.SignIn;
using static Hasana.Server.Apis.Tests.AgentClientCalls;
using static Hasana.Server.Apis.Tests.TestWorkspace;

namespace Hasana.Server.Apis.Tests;

/// <summary>What the person's way of signing in asks of an agent connection.</summary>
public sealed class AgentSignInTests(PostgresContainer postgres)
{
    private static readonly ProviderAccount HUDA = new("huda-at-provider", "huda@alnoor.example", Name: "Huda at the provider");
    private static readonly ProviderAccount SARA = new("sara-at-provider", "sara@alnoor.example", Name: "Sara Al-Qahtani");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_person_signed_in_through_the_provider_signs_in_there_again_and_the_agent_is_re_checked_on_its_own()
    {
        await using TestWorkspace workspace = await StartAloneAsync(postgres);
        CookieContainer browser = await SignInThroughProviderAsync(workspace, HUDA);
        Attempt attempt = NewAttempt(await workspace.Server.Agents.RegisterAsync());

        Answer tokens = await workspace.Server.Agents.PostTokenAsync(CodeForm(attempt, await ApproveThroughProviderAsync(new Approval(workspace, browser, attempt), HUDA)));
        int checkedAtConnecting = workspace.Server.Provider.RefreshCount;
        workspace.Server.Clock.Advance(TimeSpan.FromMinutes(31));
        Connected agent = new(attempt.Query.ClientId!, tokens.Text("access_token"), tokens.Text("refresh_token"));
        Answer refreshed = await workspace.Server.Agents.PostTokenAsync(RefreshForm(agent));
        SignInState browserState = await workspace.Server.Api<ISignInService>(browser).GetStateAsync(Ct);

        Assert.Equal(HttpStatusCode.OK, tokens.Status);
        Assert.Equal(HttpStatusCode.OK, refreshed.Status);
        Assert.NotNull(browserState.Person);
        Assert.Equal(checkedAtConnecting + 2, workspace.Server.Provider.RefreshCount);
    }

    [Fact]
    public async Task Removing_the_persons_access_at_the_provider_ends_their_agent_at_its_next_refresh()
    {
        await using TestWorkspace workspace = await StartAloneAsync(postgres);
        CookieContainer browser = await SignInThroughProviderAsync(workspace, HUDA);
        Attempt attempt = NewAttempt(await workspace.Server.Agents.RegisterAsync());
        Answer tokens = await workspace.Server.Agents.PostTokenAsync(CodeForm(attempt, await ApproveThroughProviderAsync(new Approval(workspace, browser, attempt), HUDA)));
        Connected agent = new(attempt.Query.ClientId!, tokens.Text("access_token"), tokens.Text("refresh_token"));

        workspace.Server.Provider.Revoke(HUDA.Subject);
        Answer refused = await workspace.Server.Agents.PostTokenAsync(RefreshForm(agent));

        Assert.Equal("invalid_grant", refused.Text("error"));
        Assert.Equal(HttpStatusCode.Unauthorized, await workspace.Server.Agents.CallMcpAsync(agent.AccessToken));
    }

    [Fact]
    public async Task Connecting_another_provider_ends_an_agent_at_its_next_refresh_and_sends_that_provider_nothing()
    {
        await using TestWorkspace workspace = await StartAloneAsync(postgres);
        CookieContainer browser = await SignInThroughProviderAsync(workspace, HUDA);
        Attempt attempt = NewAttempt(await workspace.Server.Agents.RegisterAsync());
        Answer tokens = await workspace.Server.Agents.PostTokenAsync(CodeForm(attempt, await ApproveThroughProviderAsync(new Approval(workspace, browser, attempt), HUDA)));
        Connected agent = new(attempt.Query.ClientId!, tokens.Text("access_token"), tokens.Text("refresh_token"));
        await ProviderRefreshTokenTests.ReplaceWithGoogleAsync(workspace.Server, workspace.Admin.Browser);
        int requestCount = workspace.Server.Provider.RequestCount;

        Answer refused = await workspace.Server.Agents.PostTokenAsync(RefreshForm(agent));

        Assert.Equal("invalid_grant", refused.Text("error"));
        Assert.Equal(HttpStatusCode.Unauthorized, await workspace.Server.Agents.CallMcpAsync(agent.AccessToken));
        Assert.Equal(requestCount, workspace.Server.Provider.RequestCount);
    }

    [Fact]
    public async Task Connecting_another_provider_refuses_a_code_allowed_through_the_one_before_and_sends_the_new_one_nothing()
    {
        await using TestWorkspace workspace = await StartAloneAsync(postgres);
        CookieContainer browser = await SignInThroughProviderAsync(workspace, HUDA);
        Attempt attempt = NewAttempt(await workspace.Server.Agents.RegisterAsync());
        string code = await ApproveThroughProviderAsync(new Approval(workspace, browser, attempt), HUDA);
        await ProviderRefreshTokenTests.ReplaceWithGoogleAsync(workspace.Server, workspace.Admin.Browser);
        int requestCount = workspace.Server.Provider.RequestCount;

        Answer refused = await workspace.Server.Agents.PostTokenAsync(CodeForm(attempt, code));

        Assert.Equal("invalid_grant", refused.Text("error"));
        Assert.Equal(requestCount, workspace.Server.Provider.RequestCount);
    }

    [Fact]
    public async Task Turning_password_sign_in_off_ends_an_agent_allowed_from_a_password_session_at_its_next_refresh()
    {
        await using TestWorkspace workspace = await StartAloneAsync(postgres);
        Member omar = await workspace.AddPersonAsync("Omar Haddad");
        Connected agent = await workspace.Server.Agents.ConnectAsync(omar.Browser);
        await SignInProviderTests.ConnectAsync(workspace.Server, workspace.Admin.Browser);
        Answer refreshed = await workspace.Server.Agents.PostTokenAsync(RefreshForm(agent));
        Connected next = new(agent.ClientId, refreshed.Text("access_token"), refreshed.Text("refresh_token"));

        await SignInProviderTests.TurnPasswordSignInOffAsync(workspace.Server, workspace.Admin.Browser);
        Answer refused = await workspace.Server.Agents.PostTokenAsync(RefreshForm(next));

        Assert.Equal("invalid_grant", refused.Text("error"));
        Assert.Equal(HttpStatusCode.Unauthorized, await workspace.Server.Agents.CallMcpAsync(next.AccessToken));
    }

    [Fact]
    public async Task Turning_password_sign_in_off_refuses_a_code_a_password_session_allowed()
    {
        await using TestWorkspace workspace = await StartAloneAsync(postgres);
        Member omar = await workspace.AddPersonAsync("Omar Haddad");
        await SignInProviderTests.ConnectAsync(workspace.Server, workspace.Admin.Browser);
        Attempt attempt = NewAttempt(await workspace.Server.Agents.RegisterAsync());
        string code = await workspace.Server.Agents.ApproveAsync(omar.Browser, attempt);

        await SignInProviderTests.TurnPasswordSignInOffAsync(workspace.Server, workspace.Admin.Browser);
        Answer refused = await workspace.Server.Agents.PostTokenAsync(CodeForm(attempt, code));

        Assert.Equal("invalid_grant", refused.Text("error"));
    }

    [Fact]
    public async Task While_password_sign_in_is_off_agents_from_provider_sessions_without_refresh_tokens_and_from_admin_links_go_on()
    {
        await using TestWorkspace workspace = await StartAloneAsync(postgres);
        workspace.Server.Provider.HasRefreshTokens = false;
        CookieContainer sara = await SignInThroughProviderAsync(workspace, SARA);
        await SignInProviderTests.TurnPasswordSignInOffAsync(workspace.Server, workspace.Admin.Browser);
        (_, string token) = await AdminSignInLinkTests.IssueAsync(workspace.Server);
        CookieContainer admin = new();
        await workspace.Server.Api<ISignInService>(admin).SignInWithAdminSignInLinkAsync(new OpenedAdminSignInLink { Token = token }, Ct);

        Connected sarasAgent = await workspace.Server.Agents.ConnectAsync(sara);
        Connected adminsAgent = await workspace.Server.Agents.ConnectAsync(admin);

        Assert.Equal(HttpStatusCode.OK, (await workspace.Server.Agents.PostTokenAsync(RefreshForm(sarasAgent))).Status);
        Assert.Equal(HttpStatusCode.OK, (await workspace.Server.Agents.PostTokenAsync(RefreshForm(adminsAgent))).Status);
    }

    [Fact]
    public async Task Signing_in_at_the_provider_as_someone_else_allows_nothing()
    {
        await using TestWorkspace workspace = await StartAloneAsync(postgres);
        CookieContainer browser = await SignInThroughProviderAsync(workspace, HUDA);
        Attempt attempt = NewAttempt(await workspace.Server.Agents.RegisterAsync());

        await AssertRefusedAsync(Refusal.AgentSignInMismatch, () => ApproveThroughProviderAsync(new Approval(workspace, browser, attempt), SARA));
    }

    [Fact]
    public async Task A_person_who_must_still_add_an_authenticator_code_can_allow_nothing_and_their_agent_stops()
    {
        await using TestWorkspace workspace = await StartAloneAsync(postgres);
        Member sara = await workspace.AddPersonAsync("Sara Qahtani");
        Connected agent = await workspace.Server.Agents.ConnectAsync(sara.Browser);
        IOrganisationSettingsService settings = workspace.Server.Api<IOrganisationSettingsService>(workspace.Admin.Browser);
        OrganisationSettingsForm form = (await settings.GetAsync(Ct)).ToForm();
        form.IsAuthenticatorCodeRequired = true;
        await settings.ChangeAsync(form, Ct);
        Attempt attempt = NewAttempt(agent.ClientId);

        await Assert.ThrowsAnyAsync<Exception>(() => workspace.Server.Agents.Consent(sara.Browser)
            .ApproveAsync(new ApproveAgentForm { Request = attempt.Query }, Ct));
        Assert.Equal(HttpStatusCode.Forbidden, await workspace.Server.Agents.CallMcpAsync(agent.AccessToken));
    }

    /// <summary>Connects the provider and signs <paramref name="account" /> in through it, in a browser of their own.</summary>
    private static async Task<CookieContainer> SignInThroughProviderAsync(TestWorkspace workspace, ProviderAccount account)
    {
        await SignInProviderTests.ConnectAsync(workspace.Server, workspace.Admin.Browser);
        CookieContainer browser = new();
        await workspace.Server.SignInThroughProviderAsync(browser, account);
        return browser;
    }

    /// <summary>Allows the request of <paramref name="approval" />, signing <paramref name="account" /> in at the provider when sent there; the code.</summary>
    internal static async Task<string> ApproveThroughProviderAsync(Approval approval, ProviderAccount account)
    {
        (TestWorkspace workspace, CookieContainer browser, Attempt attempt) = approval;
        ApproveAgentForm form = new() { Request = attempt.Query, HasanaAddress = HasanaServer.BROWSER_ADDRESS };
        string atProvider = await workspace.Server.Agents.Consent(browser).ApproveAsync(form, Ct);
        FinishedProviderSignIn finished = await workspace.Server.Api<ISignInService>(browser).FinishProviderSignInAsync(workspace.Server.Provider.SignIn(atProvider, account), Ct);
        return ParameterOf(finished.AgentReturnAddress!, "code");
    }

    internal sealed record Approval(TestWorkspace Workspace, CookieContainer Browser, Attempt Attempt);
}
