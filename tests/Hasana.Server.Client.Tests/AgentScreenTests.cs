using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.Activity;
using Hasana.Application.Agents;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.Agents;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class AgentScreenTests : LocalisedContextBase
{
    private const string REQUEST = "?client_id=abc&redirect_uri=http%3A%2F%2F127.0.0.1%3A5000%2Fcallback&response_type=code&state=xyz";

    private static readonly SignedInPerson MEMBER = new(2, "Sara Al-Qahtani", false);

    private readonly StubSignInService _signIn = new();
    private readonly StubAgentConsentService _consent = new();
    private readonly StubAgentConnectionService _connections = new();
    private readonly StubTaskActivityService _activity = new();
    private readonly StubBrowserStorage _storage = new();

    private BunitNavigationManager Navigation => Services.GetRequiredService<BunitNavigationManager>();

    public AgentScreenTests()
    {
        Services.AddSingleton<ISignInService>(_signIn);
        Services.AddSingleton<IAgentConsentService>(_consent);
        Services.AddSingleton<IAgentConnectionService>(_connections);
        Services.AddSingleton<ITaskActivityService>(_activity);
        Services.AddSingleton<IBrowserStorage>(_storage);
    }

    [Theory]
    [InlineData("en", "Connect an agent", "Read only", "Read and change", "Allow", "Cancel")]
    [InlineData("ar", "ربط وكيل", "قراءة فقط", "قراءة وتغيير", "سماح", "إلغاء")]
    public void The_consent_page_speaks_its_language(string code, string title, string readOnly, string readAndChange, string allow, string cancel)
    {
        UseLanguage(code);

        IRenderedComponent<ConsentPage> page = OpenConsent();

        Assert.Equal(title, page.Find("h1").TextContent);
        Assert.Equal([readOnly, readAndChange], page.FindAll("fieldset .font-medium").Select(option => option.TextContent));
        Assert.Equal(allow, page.Find("#consent-allow").TextContent.Trim());
        Assert.Equal(cancel, page.Find("#consent-cancel").TextContent.Trim());
    }

    [Fact]
    public void The_consent_page_names_the_client_the_organisation_and_the_return_address_and_starts_at_read_only()
    {
        UseLanguage("en");
        _consent.View = _consent.View with { ClientName = "<b>Desk</b>", ClientHost = "desk.example" };

        IRenderedComponent<ConsentPage> page = OpenConsent();

        Assert.Equal("<b>Desk</b> asks to act for you in Al-Noor Studio.", page.Find("#consent-request").TextContent);
        Assert.Empty(page.FindAll("#consent-request b"));
        Assert.Equal("desk.example", page.Find("#consent-client-host").TextContent);
        Assert.Equal("http://127.0.0.1:5000/callback", page.Find("#consent-return-address").TextContent);
        Assert.NotEmpty(page.FindAll("#consent-local"));
        Assert.True(page.Find("#access-ReadOnly").HasAttribute("checked"));
        Assert.Equal(("abc", "xyz"), (_consent.Described[0].ClientId, _consent.Described[0].State));
    }

    [Fact]
    public void Allowing_sends_the_chosen_access_and_leaves_for_the_address_answered()
    {
        UseLanguage("en");
        IRenderedComponent<ConsentPage> page = OpenConsent();

        page.Find("#access-ReadAndChange").Change("on");
        page.Find("#consent-allow").Click();

        ApproveAgentForm approved = Assert.Single(_consent.Approved);
        Assert.Equal((AgentAccess.ReadAndChange, "abc"), (approved.Access, approved.Request.ClientId));
        Assert.Equal("http://127.0.0.1:5000/callback?code=the-code", Navigation.History.First().Uri);
        Assert.True(Navigation.History.First().Options.ForceLoad);
    }

    [Fact]
    public void Cancelling_tells_the_client()
    {
        UseLanguage("en");
        IRenderedComponent<ConsentPage> page = OpenConsent();

        page.Find("#consent-cancel").Click();

        Assert.Single(_consent.Denied);
        Assert.Equal("http://127.0.0.1:5000/callback?error=access_denied", Navigation.History.First().Uri);
    }

    [Theory]
    [InlineData("en", "Hasana does not know this client. Start connecting it again from the client itself.")]
    [InlineData("ar", "لا تعرف Hasana هذا العميل. ابدأ ربطه من جديد من العميل نفسه.")]
    public void A_request_that_cannot_be_trusted_offers_nothing_to_allow(string code, string refusal)
    {
        UseLanguage(code);
        _consent.Refusal = Refusal.UnknownAgentClient;

        IRenderedComponent<ConsentPage> page = OpenConsent();

        Assert.Equal(refusal, page.Find("[role=alert]").TextContent);
        Assert.Empty(page.FindAll("#consent-allow"));
        Assert.Single(Navigation.History);
    }

    [Fact]
    public void A_faulty_request_leaves_only_by_a_link_the_person_follows()
    {
        UseLanguage("en");
        _consent.View = _consent.View with { FaultyRequestAddress = "http://127.0.0.1:5000/callback?error=invalid_request" };

        IRenderedComponent<ConsentPage> page = OpenConsent();

        Assert.Equal("http://127.0.0.1:5000/callback?error=invalid_request", page.Find("#consent-tell-client").GetAttribute("href"));
        Assert.Empty(page.FindAll("#consent-allow"));
        Assert.Single(Navigation.History);
    }

    [Fact]
    public void A_person_not_signed_in_signs_in_first_and_is_brought_back_to_the_request()
    {
        UseLanguage("en");
        _signIn.State = new SignInState(true, null, false);

        OpenConsent();

        Assert.Equal(SignInPage.ROUTE, Navigation.History.First().Uri);
        Assert.Empty(_consent.Described);
        Navigation.NavigateTo(Home.ROUTE);
        Render<PendingAgentResume>();
        Assert.Equal(ConsentPage.ROUTE + REQUEST, Navigation.History.First().Uri);
    }

    [Fact]
    public void A_person_who_must_add_an_authenticator_code_adds_it_first()
    {
        UseLanguage("en");
        _signIn.State = new SignInState(true, StubSignInService.ADMIN, false, ShouldAddAuthenticatorCode: true);

        OpenConsent();

        Assert.Equal(AuthenticatorCodePage.ROUTE, Navigation.History.First().Uri);
        Assert.Empty(_consent.Described);
    }

    [Fact]
    public void A_request_kept_too_long_ago_or_already_taken_up_is_not_returned_to()
    {
        UseLanguage("en");
        _storage.Values["hasana.pending-agent"] = "0|" + REQUEST;

        Render<PendingAgentResume>();
        Render<PendingAgentResume>();

        Assert.Empty(Navigation.History);
    }

    [Fact]
    public void A_provider_sign_in_that_allowed_an_agent_goes_back_to_its_client()
    {
        UseLanguage("en");
        _signIn.AgentReturnAddress = "http://127.0.0.1:5000/callback?code=the-code";
        Navigation.NavigateTo(ProviderCallbackPage.ROUTE + "?code=a&state=b");

        Render<ProviderCallbackPage>();

        Assert.Equal(_signIn.AgentReturnAddress, Navigation.History.First().Uri);
        Assert.True(Navigation.History.First().Options.ForceLoad);
    }

    [Theory]
    [InlineData("en", "Connected agents", "MCP address", "Read only", "Revoke")]
    [InlineData("ar", "الوكلاء المرتبطون", "عنوان MCP", "قراءة فقط", "إلغاء الوصول")]
    public void The_connected_agents_page_lists_each_connection_in_its_language(string code, string title, string address, string access, string revoke)
    {
        UseLanguage(code);

        IRenderedComponent<ConnectedAgentsPage> page = Render<ConnectedAgentsPage>();

        Assert.Equal(title, page.Find("h1").TextContent);
        Assert.Equal(address, page.Find("label[for=mcp-address]").TextContent);
        Assert.Equal(StubAgentConnectionService.MCP_ADDRESS, page.Find("#mcp-address").GetAttribute("value"));
        string row = page.Find("#agent-connection-4").TextContent;
        Assert.Contains("Desk helper", row, StringComparison.Ordinal);
        Assert.Contains("https://desk.example/callback", row, StringComparison.Ordinal);
        Assert.Contains(access, row, StringComparison.Ordinal);
        Assert.Equal(2, page.FindAll("#agent-connection-4 time").Count);
        Assert.StartsWith("/connected-agents/activity?person=7&since=", page.Find("#agent-connection-4 a").GetAttribute("href"), StringComparison.Ordinal);
        Assert.Equal(revoke, page.Find("#revoke-4").TextContent.Trim());
    }

    [Fact]
    public void Revoking_takes_the_connection_off_the_list_at_once()
    {
        UseLanguage("en");
        IRenderedComponent<ConnectedAgentsPage> page = Render<ConnectedAgentsPage>();

        page.Find("#revoke-4").Click();

        Assert.Equal([4L], _connections.Revoked);
        Assert.Empty(page.FindAll("#agent-connection-4"));
        Assert.Contains("No agent is connected.", page.Markup, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "Agent connections", "Block client", "Blocked clients", "Unblock")]
    [InlineData("ar", "ارتباطات الوكلاء", "حظر العميل", "العملاء المحظورون", "رفع الحظر")]
    public void An_admin_blocks_and_unblocks_a_client_in_their_language(string code, string title, string block, string blocked, string unblock)
    {
        UseLanguage(code);
        IRenderedComponent<AgentConnectionsPage> page = RenderAdminPage(StubSignInService.ADMIN);
        Assert.Equal(title, page.Find("h1").TextContent);
        Assert.Contains("سارة", page.Find("#agent-connection-4").TextContent, StringComparison.Ordinal);
        Assert.Equal(blocked, page.Find("#blocked-clients h2").TextContent);

        page.Find("#block-4").Click();
        Assert.Empty(_connections.BlockedClients);
        Assert.Equal(block, page.Find("#block-4-confirm").TextContent);
        page.Find("#block-4-confirm").Click();

        Assert.Equal([9L], _connections.BlockedClients);
        Assert.Equal(unblock, page.Find("#unblock-9").TextContent.Trim());
        page.Find("#unblock-9").Click();
        Assert.Equal([9L], _connections.Unblocked);
        Assert.Empty(page.FindAll("#agent-client-9"));
    }

    [Theory]
    [InlineData("en", "Not connected now")]
    [InlineData("ar", "غير مرتبطين الآن")]
    public void An_admin_blocks_a_client_whose_connections_all_ended(string code, string heading)
    {
        UseLanguage(code);
        _connections.Former.Add(new AgentClientView(12, "Desk helper", ["https://desk.example/callback"]));
        IRenderedComponent<AgentConnectionsPage> page = RenderAdminPage(StubSignInService.ADMIN);
        Assert.Equal(heading, page.Find("#former-clients h2").TextContent);

        page.Find("#block-client-12-confirm").Click();

        Assert.Equal([12L], _connections.BlockedClients);
        Assert.Empty(page.FindAll("#former-clients"));
        Assert.NotEmpty(page.FindAll("#unblock-12"));
    }

    [Fact]
    public void A_member_is_told_the_admin_page_is_not_theirs()
    {
        UseLanguage("en");

        IRenderedComponent<AgentConnectionsPage> page = RenderAdminPage(MEMBER);

        Assert.Equal("Only a workspace admin can do this.", page.Find("p").TextContent);
        Assert.Empty(page.FindAll("li"));
    }

    [Theory]
    [InlineData("en", "Agent activity", "commented")]
    [InlineData("ar", "نشاط الوكلاء", "علّق")]
    public void The_activity_page_lists_what_agents_did_and_where(string code, string title, string commented)
    {
        UseLanguage(code);
        _activity.ByAgents.Add(new AgentActionView(21, "Set up the rig", 3, new PersonSummary(7, "Sara[bot]", "sara@alnoor.example"), StubAgentConnectionService.CONNECTED));
        Navigation.NavigateTo(AgentActivityPage.PathOf(7, StubAgentConnectionService.CONNECTED));

        IRenderedComponent<AgentActivityPage> page = Render<AgentActivityPage>();

        Assert.Equal(title, page.Find("h1").TextContent);
        Assert.Contains($"Sara[bot] {commented}", page.Find("#agent-activity li").TextContent, StringComparison.Ordinal);
        Assert.Equal("/projects/3?task=21", page.Find("#agent-activity a").GetAttribute("href"));
        Assert.Equal(new AgentActivityQuery { PersonId = 7, Since = StubAgentConnectionService.CONNECTED }, Assert.Single(_activity.AgentQueries));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void The_agent_screens_fit_a_phone(string code)
    {
        UseLanguage(code);

        AssertFitsAPhone(OpenConsent());
        AssertFitsAPhone(Render<ConnectedAgentsPage>());
        AssertFitsAPhone(RenderAdminPage(StubSignInService.ADMIN));
        AssertFitsAPhone(Render<AgentActivityPage>());
    }

    private IRenderedComponent<ConsentPage> OpenConsent()
    {
        Navigation.NavigateTo(ConsentPage.ROUTE + REQUEST);
        return Render<ConsentPage>();
    }

    private IRenderedComponent<AgentConnectionsPage> RenderAdminPage(SignedInPerson person) =>
        Render<AgentConnectionsPage>(parameters => parameters.AddCascadingValue(person));
}
