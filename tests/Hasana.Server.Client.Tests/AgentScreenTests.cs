using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.Activity;
using Hasana.Application.Agents;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.Agents;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.DependencyInjection;
using Hasana.Server.Client.Tests.Extensions;

namespace Hasana.Server.Client.Tests;

public sealed class AgentScreenTests : LocalisedContextBase
{
    private const string REQUEST = "?client_id=abc&redirect_uri=http%3A%2F%2F127.0.0.1%3A5000%2Fcallback&response_type=code&state=xyz";

    private static readonly SignedInPerson MEMBER = new(2, "Sara Al-Qahtani", false, HasLetterShortcuts: true);

    private static readonly AgentActionView AGENT_ACTION = new(AgentActionKind.Comment, 4, new AgentActionPlace(21, "Set up the rig", 3, "Brand"),
        new PersonSummary(7, "Sara[bot]", "sara@alnoor.example").AsActor(), DefaultServerAnswers.CONNECTED);

    private readonly StubBrowserStorage _storage = new();

    private BunitNavigationManager Navigation => Services.GetRequiredService<BunitNavigationManager>();

    public AgentScreenTests() => Services.AddSingleton<IBrowserStorage>(_storage);

    [Theory]
    [InlineData("en", "Connect an agent", "Read only", "Read and change", "Read, change and review", "give your verdicts on reviews", "Allow", "Cancel")]
    [InlineData("ar", "ربط وكيل", "قراءة فقط", "قراءة وتغيير", "قراءة وتغيير ومراجعة", "يقدّم قرارك في المراجعات", "سماح", "إلغاء")]
    public void The_consent_page_speaks_its_language(string code, string title, string readOnly, string readAndChange, string review, string reviewRights, string allow, string cancel)
    {
        UseLanguage(code);

        IRenderedComponent<ConsentPage> page = OpenConsent();

        Assert.Equal(title, page.Find("h1").TextContent);
        Assert.Equal([readOnly, readAndChange, review], page.FindAll("fieldset .font-medium").Select(option => option.TextContent));
        Assert.Contains(reviewRights, page.Find("fieldset").TextContent, StringComparison.Ordinal);
        Assert.Equal(allow, page.Find("#consent-allow").TextContent.Trim());
        Assert.Equal(cancel, page.Find("#consent-cancel").TextContent.Trim());
    }

    [Fact]
    public void The_consent_page_names_the_client_the_organisation_and_the_return_address_and_starts_at_read_only()
    {
        UseLanguage("en");
        Server.Answer<IAgentConsentService, ConsentView>(service => service.DescribeAsync(default!, default),
            DefaultServerAnswers.CONSENT with { ClientName = "<b>Desk</b>", ClientHost = "desk.example" });

        IRenderedComponent<ConsentPage> page = OpenConsent();

        Assert.Equal("<b>Desk</b> asks to act for you in Al-Noor Studio.", page.Find("#consent-request").TextContent);
        Assert.Empty(page.FindAll("#consent-request b"));
        Assert.Equal("desk.example", page.Find("#consent-client-host").TextContent);
        Assert.Equal("http://127.0.0.1:5000/callback", page.Find("#consent-return-address").TextContent);
        Assert.NotEmpty(page.FindAll("#consent-local"));
        Assert.True(page.Find("#access-ReadOnly").HasAttribute("checked"));
        AuthorizationQuery described = Assert.Single(Server.Sent<IAgentConsentService, AuthorizationQuery>(service => service.DescribeAsync(default!, default)));
        Assert.Equal(("abc", "xyz"), (described.ClientId, described.State));
    }

    [Theory]
    [InlineData(AgentAccess.ReadAndChange)]
    [InlineData(AgentAccess.ReadChangeAndReview)]
    public void Allowing_sends_the_chosen_access_and_leaves_for_the_address_answered(AgentAccess access)
    {
        UseLanguage("en");
        IRenderedComponent<ConsentPage> page = OpenConsent();

        page.Find($"#access-{access}").Change("on");
        page.Find("#consent-allow").Click();

        ApproveAgentForm approved = Assert.Single(Server.Sent<IAgentConsentService, ApproveAgentForm>(service => service.ApproveAsync(default!, default)));
        Assert.Equal((access, "abc", 1L), (approved.Access, approved.Request.ClientId, approved.PersonId));
        Assert.Equal("http://127.0.0.1:5000/callback?code=the-code", Navigation.History.First().Uri);
        Assert.True(Navigation.History.First().Options.ForceLoad);
    }

    [Theory]
    [InlineData("en", "You are now signed in as someone else, so nothing was connected. Check whom the agent would act for, then allow it again.")]
    [InlineData("ar", "سُجّل الدخول الآن بحساب شخص آخر، فلم يُربط شيء. تحقّق ممن سيعمل الوكيل باسمه ثم اسمح له مجددًا.")]
    public void Allowing_after_someone_else_signed_in_shows_the_request_again_for_them(string code, string refusal)
    {
        UseLanguage(code);
        IRenderedComponent<ConsentPage> page = OpenConsent();
        page.Find("#access-ReadChangeAndReview").Change("on");
        Server.Refuse<IAgentConsentService>(service => service.ApproveAsync(default!, default), Refusal.AgentPersonChanged);
        Server.Answer<IAgentConsentService, ConsentView>(service => service.DescribeAsync(default!, default), DefaultServerAnswers.CONSENT with { PersonId = 2, PersonName = "Gina" });

        page.Find("#consent-allow").Click();

        Assert.Equal(refusal, page.Find("[role=alert]").TextContent.Trim());
        Assert.Contains("Gina", page.Markup, StringComparison.Ordinal);
        Assert.True(page.Find("#access-ReadOnly").HasAttribute("checked"));
        Assert.Single(Navigation.History);
        Server.Answer<IAgentConsentService, string>(service => service.ApproveAsync(default!, default), "http://127.0.0.1:5000/callback?code=the-code");
        page.Find("#consent-allow").Click();
        Assert.Equal([1L, 2L], Server.Sent<IAgentConsentService, ApproveAgentForm>(service => service.ApproveAsync(default!, default)).Select(form => form.PersonId));
        Assert.Empty(page.FindAll("[role=alert]"));
    }

    [Theory]
    [InlineData("en", "Open the program")]
    [InlineData("ar", "فتح البرنامج")]
    public void An_answer_to_a_program_with_its_own_address_scheme_leaves_a_link_to_it_and_nothing_more_to_allow(string code, string open)
    {
        UseLanguage(code);
        const string answer = "desk://app/callback?code=the-code";
        Server.Answer<IAgentConsentService, string>(service => service.ApproveAsync(default!, default), answer);
        Server.Answer<ISignInService, FinishedProviderSignIn>(service => service.FinishProviderSignInAsync(default!, default), new FinishedProviderSignIn(answer));

        IRenderedComponent<ConsentPage> consent = OpenConsent();
        consent.Find("#consent-allow").Click();
        Assert.Equal(answer, Navigation.History.First().Uri);
        IRenderedComponent<ProviderCallbackPage> callback = Render<ProviderCallbackPage>();

        Assert.Empty(consent.FindAll("#consent-allow"));
        foreach (AngleSharp.Dom.IElement link in new[] { consent.Find("#agent-open-program"), callback.Find("#agent-open-program") })
            Assert.Equal((open, answer), (link.TextContent, link.GetAttribute("href")));
        AssertFitsAPhone(consent);
        AssertFitsAPhone(callback);
    }

    [Fact]
    public void Cancelling_tells_the_client()
    {
        UseLanguage("en");
        IRenderedComponent<ConsentPage> page = OpenConsent();

        page.Find("#consent-cancel").Click();

        Assert.Single(Server.CallsTo<IAgentConsentService>(service => service.DenyAsync(default!, default)));
        Assert.Equal("http://127.0.0.1:5000/callback?error=access_denied", Navigation.History.First().Uri);
    }

    [Theory]
    [InlineData("en", "Hasana does not know this client. Start connecting it again from the client itself.")]
    [InlineData("ar", "لا تعرف Hasana هذا العميل. ابدأ ربطه من جديد من العميل نفسه.")]
    public void A_request_that_cannot_be_trusted_offers_nothing_to_allow(string code, string refusal)
    {
        UseLanguage(code);
        Server.Refuse<IAgentConsentService>(service => service.DescribeAsync(default!, default), Refusal.UnknownAgentClient);

        IRenderedComponent<ConsentPage> page = OpenConsent();

        Assert.Equal(refusal, page.Find("[role=alert]").TextContent);
        Assert.Empty(page.FindAll("#consent-allow"));
        Assert.Single(Navigation.History);
    }

    [Fact]
    public void A_faulty_request_leaves_only_by_a_link_the_person_follows()
    {
        UseLanguage("en");
        Server.Answer<IAgentConsentService, ConsentView>(service => service.DescribeAsync(default!, default),
            DefaultServerAnswers.CONSENT with { FaultyRequestAddress = "http://127.0.0.1:5000/callback?error=invalid_request" });

        IRenderedComponent<ConsentPage> page = OpenConsent();

        Assert.Equal("http://127.0.0.1:5000/callback?error=invalid_request", page.Find("#consent-tell-client").GetAttribute("href"));
        Assert.Empty(page.FindAll("#consent-allow"));
        Assert.Single(Navigation.History);
    }

    [Fact]
    public void A_person_not_signed_in_signs_in_first_and_is_brought_back_to_the_request()
    {
        UseLanguage("en");
        Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default), new SignInState(true, null, false));

        OpenConsent();

        Assert.Equal(SignInPage.ROUTE, Navigation.History.First().Uri);
        Assert.Empty(Server.CallsTo<IAgentConsentService>(service => service.DescribeAsync(default!, default)));
        Navigation.NavigateTo(Home.ROUTE);
        Render<PendingAgentResume>();
        Assert.Equal(ConsentPage.ROUTE + REQUEST, Navigation.History.First().Uri);
    }

    [Fact]
    public void A_person_who_must_add_an_authenticator_code_adds_it_first()
    {
        UseLanguage("en");
        Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default),
            new SignInState(true, DefaultServerAnswers.ADMIN, false, ShouldAddAuthenticatorCode: true));

        OpenConsent();

        Assert.Equal(AuthenticatorCodePage.ROUTE, Navigation.History.First().Uri);
        Assert.Empty(Server.CallsTo<IAgentConsentService>(service => service.DescribeAsync(default!, default)));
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
        string returnAddress = "http://127.0.0.1:5000/callback?code=the-code";
        Server.Answer<ISignInService, FinishedProviderSignIn>(service => service.FinishProviderSignInAsync(default!, default),
            new FinishedProviderSignIn(returnAddress));
        Navigation.NavigateTo(ProviderCallbackPage.ROUTE + "?code=a&state=b");

        Render<ProviderCallbackPage>();

        Assert.Equal(returnAddress, Navigation.History.First().Uri);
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
        Assert.Equal(DefaultServerAnswers.MCP_ADDRESS, page.Find("#mcp-address").GetAttribute("value"));
        string row = page.Find("#agent-connection-4").TextContent;
        Assert.Contains("Desk helper", row, StringComparison.Ordinal);
        Assert.Contains("https://desk.example/callback", row, StringComparison.Ordinal);
        Assert.Contains(access, row, StringComparison.Ordinal);
        Assert.Equal(2, page.FindAll("#agent-connection-4 time").Count);
        Assert.StartsWith("/connected-agents/activity?person=7&since=", page.Find("#agent-connection-4 a").GetAttribute("href"), StringComparison.Ordinal);
        Assert.Equal(revoke, page.Find("#revoke-4").TextContent.Trim());
    }

    [Theory]
    [InlineData("en", "Read, change and review")]
    [InlineData("ar", "قراءة وتغيير ومراجعة")]
    public void The_connected_agents_page_names_the_level_that_may_review(string code, string access)
    {
        UseLanguage(code);
        Server.Answer<IAgentConnectionService, OwnAgentConnections>(service => service.GetOwnAsync(default),
            new OwnAgentConnections(DefaultServerAnswers.MCP_ADDRESS, [DefaultServerAnswers.CONNECTION with { Access = AgentAccess.ReadChangeAndReview }]));

        Assert.Equal(access, Render<ConnectedAgentsPage>().Find("#agent-connection-4 .badge").TextContent);
    }

    [Fact]
    public void Revoking_takes_the_connection_off_the_list_once_confirmed()
    {
        UseLanguage("en");
        IRenderedComponent<ConnectedAgentsPage> page = Render<ConnectedAgentsPage>();
        page.Find("#revoke-4").Click();
        Assert.Empty(Server.CallsTo<IAgentConnectionService>(service => service.RevokeAsync(0, default)));

        Server.Answer<IAgentConnectionService, OwnAgentConnections>(service => service.GetOwnAsync(default),
            new OwnAgentConnections(DefaultServerAnswers.MCP_ADDRESS, []));
        page.Find("#revoke-4-confirm").Click();

        Assert.Equal([4L], Server.Sent<IAgentConnectionService, long>(service => service.RevokeAsync(0, default)));
        Assert.Empty(page.FindAll("#agent-connection-4"));
        Assert.Contains("No agent is connected.", page.Markup, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "Desk helper can no longer read or change anything as you. To use it again, you have to connect it again.", "Desk helper can no longer read or change anything as سارة. To use it again, they have to connect it again.")]
    [InlineData("ar", "لن يستطيع Desk helper بعد الآن قراءة شيء أو تغييره باسمك. ولاستخدامه مجددًا عليك ربطه من جديد.", "لن يستطيع Desk helper بعد الآن قراءة شيء أو تغييره باسم سارة. ولاستخدامه مجددًا يجب ربطه من جديد.")]
    public void Revoking_asks_first_and_names_the_client_and_for_an_admin_the_person(string code, string own, string admins)
    {
        UseLanguage(code);

        Assert.Equal(own, Render<ConnectedAgentsPage>().Find("#revoke-4-dialog p").TextContent.Trim());
        IRenderedComponent<AgentConnectionsPage> page = RenderAdminPage(DefaultServerAnswers.ADMIN);
        Assert.Equal(admins, page.Find("#revoke-4-dialog p").TextContent.Trim());
        Assert.Contains("سارة", page.Find("#revoke-4").GetAttribute("aria-label"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "Agent connections", "Block client", "Blocked clients", "Unblock")]
    [InlineData("ar", "ارتباطات الوكلاء", "حظر العميل", "العملاء المحظورون", "رفع الحظر")]
    public void An_admin_blocks_and_unblocks_a_client_in_their_language(string code, string title, string block, string blocked, string unblock)
    {
        UseLanguage(code);
        IRenderedComponent<AgentConnectionsPage> page = RenderAdminPage(DefaultServerAnswers.ADMIN);
        Assert.Equal(title, page.Find("h1").TextContent);
        Assert.Contains("سارة", page.Find("#agent-connection-4").TextContent, StringComparison.Ordinal);
        Assert.Equal(blocked, page.Find("#blocked-clients h2").TextContent);

        page.Find("#block-4").Click();
        Assert.Empty(Server.CallsTo<IAgentConnectionService>(service => service.BlockClientAsync(0, default)));
        Assert.Equal(block, page.Find("#block-4-confirm").TextContent);
        Server.Answer<IAgentConnectionService, AllAgentConnections>(service => service.GetAllAsync(default),
            new AllAgentConnections([], [], [new AgentClientView(9, "Desk helper", ["https://desk.example/callback"], DefaultServerAnswers.CONNECTED.AddHours(2))]));
        page.Find("#block-4-confirm").Click();

        Assert.Equal([9L], Server.Sent<IAgentConnectionService, long>(service => service.BlockClientAsync(0, default)));
        Assert.Equal(unblock, page.Find("#unblock-9").TextContent.Trim());
        Server.Answer<IAgentConnectionService, AllAgentConnections>(service => service.GetAllAsync(default),
            new AllAgentConnections([], [], []));
        page.Find("#unblock-9").Click();
        Assert.Equal([9L], Server.Sent<IAgentConnectionService, long>(service => service.UnblockClientAsync(0, default)));
        Assert.Empty(page.FindAll("#agent-client-9"));
    }

    [Fact]
    public void A_client_blocked_stands_so_before_the_server_answers_and_no_longer_when_that_is_refused()
    {
        UseLanguage("en");
        TaskCompletionSource<object?> blocking = Server.Hold<IAgentConnectionService>(service => service.BlockClientAsync(0, default));
        IRenderedComponent<AgentConnectionsPage> page = RenderAdminPage(DefaultServerAnswers.ADMIN);
        page.Find("#block-4").Click();

        page.Find("#block-4-confirm").Click();

        Assert.Empty(page.FindAll("#agent-connection-4"));
        blocking.SetException(new RefusedException(Refusal.UnknownAgentClient));
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#agent-connection-4")));
        Assert.NotEmpty(page.FindAll("[role=alert]"));
    }

    [Theory]
    [InlineData("en", "Not connected now")]
    [InlineData("ar", "غير مرتبطين الآن")]
    public void An_admin_blocks_a_client_whose_connections_all_ended(string code, string heading)
    {
        UseLanguage(code);
        Server.Answer<IAgentConnectionService, AllAgentConnections>(service => service.GetAllAsync(default),
            new AllAgentConnections([DefaultServerAnswers.CONNECTION], [new AgentClientView(12, "Desk helper", ["https://desk.example/callback"])], []));
        IRenderedComponent<AgentConnectionsPage> page = RenderAdminPage(DefaultServerAnswers.ADMIN);
        Assert.Equal(heading, page.Find("#former-clients h2").TextContent);

        Server.Answer<IAgentConnectionService, AllAgentConnections>(service => service.GetAllAsync(default),
            new AllAgentConnections([DefaultServerAnswers.CONNECTION], [], [new AgentClientView(12, "Desk helper", ["https://desk.example/callback"], DefaultServerAnswers.CONNECTED.AddHours(2))]));
        page.Find("#block-client-12-confirm").Click();

        Assert.Equal([12L], Server.Sent<IAgentConnectionService, long>(service => service.BlockClientAsync(0, default)));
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
        Server.Answer<ITaskActivityService, ActivityPage<AgentActionView>>(service => service.GetByAgentsAsync(default!, default),
            new ActivityPage<AgentActionView>([AGENT_ACTION with { CommentStart = "The rig is ready." }], HasMore: false));
        Navigation.NavigateTo(AgentActivityPage.PathOf(7, DefaultServerAnswers.CONNECTED));

        IRenderedComponent<AgentActivityPage> page = Render<AgentActivityPage>();

        Assert.Equal(title, page.Find("h1").TextContent);
        Assert.Contains($"Sara[bot] {commented}", page.Find("#agent-activity li").TextContent, StringComparison.Ordinal);
        Assert.Contains("The rig is ready.", page.Find("#agent-activity li").TextContent, StringComparison.Ordinal);
        Assert.Equal([("/projects/3?task=21", "Set up the rig"), ("/projects/3", "Brand")], page.FindAll("#agent-activity a").Select(link => (link.GetAttribute("href"), link.TextContent)));
        Assert.Empty(page.FindAll("#agent-activity-more"));
        Assert.Equal(new AgentActivityQuery { PersonId = 7, Since = DefaultServerAnswers.CONNECTED },
            Assert.Single(Server.Sent<ITaskActivityService, AgentActivityQuery>(service => service.GetByAgentsAsync(default!, default))));
    }

    [Theory]
    [InlineData("en", "Changes requested", "answered the decision request", "asked for review", "asked for review of “Hero”", "asked for review of “Link”")]
    [InlineData("ar", "طُلبت تعديلات", "ردّ على طلب القرار", "طلب المراجعة", "طلب مراجعة «Hero»", "طلب مراجعة «رابط»")]
    public void The_activity_page_lists_the_verdicts_decisions_and_requests_agents_gave(string code, string verdict, string decided, string asked, string askedOfHero, string askedOfLink)
    {
        UseLanguage(code);
        Server.Answer<ITaskActivityService, ActivityPage<AgentActionView>>(service => service.GetByAgentsAsync(default!, default),
            new ActivityPage<AgentActionView>([AGENT_ACTION with { Kind = AgentActionKind.Verdict, Verdict = Verdict.RequestChanges }, AGENT_ACTION with { Kind = AgentActionKind.DecisionAnswer, Decision = DecisionOutcome.Declined }, AGENT_ACTION with { Kind = AgentActionKind.ReviewRequest }, AGENT_ACTION with { EntryId = 5, Kind = AgentActionKind.ReviewRequest, Deliverable = new DeliverableHeading(new ExpectedDeliverableName("Hero", null), null, IsTelling: true) }, AGENT_ACTION with { EntryId = 6, Kind = AgentActionKind.ReviewRequest, Deliverable = new DeliverableHeading(new ExpectedDeliverableName(null, DeliverableCarries.Link), null, IsTelling: false) }], HasMore: false));

        IRenderedComponent<AgentActivityPage> page = Render<AgentActivityPage>();

        Assert.Contains($"Sara[bot] {verdict}", page.FindAll("#agent-activity li")[0].TextContent.ReplaceLineEndings(string.Empty), StringComparison.Ordinal);
        Assert.Contains($"Sara[bot] {decided}", page.FindAll("#agent-activity li")[1].TextContent, StringComparison.Ordinal);
        Assert.Contains($"Sara[bot] {asked}", page.FindAll("#agent-activity li")[2].TextContent, StringComparison.Ordinal);
        Assert.Contains($"Sara[bot] {askedOfHero}", page.FindAll("#agent-activity li")[3].TextContent, StringComparison.Ordinal);
        Assert.Contains($"Sara[bot] {askedOfLink}", page.FindAll("#agent-activity li")[4].TextContent, StringComparison.Ordinal);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "completed the project", "Show more")]
    [InlineData("ar", "أكمل المشروع", "عرض المزيد")]
    public void The_activity_page_lists_changes_of_projects_and_shows_more_on_request(string code, string completed, string more)
    {
        UseLanguage(code);
        AgentActionView change = AGENT_ACTION with
        {
            Kind = AgentActionKind.ProjectChange,
            Place = new AgentActionPlace(null, null, 3, "Brand"),
            ProjectChange = new ProjectActivityView(AGENT_ACTION.Actor, AGENT_ACTION.At, ProjectActivityKind.Completed, null, null),
        };
        AgentActionView described = change with { EntryId = 5, ProjectChange = change.ProjectChange with { Kind = ProjectActivityKind.DescriptionChanged, RevisionId = 8 } };
        Server.Answer<ITaskActivityService, AgentActivityQuery, ActivityPage<AgentActionView>>(service => service.GetByAgentsAsync(default!, default),
            query => query.Before is null ? new ActivityPage<AgentActionView>([change], HasMore: true) : new ActivityPage<AgentActionView>([described], HasMore: false));
        IRenderedComponent<AgentActivityPage> page = Render<AgentActivityPage>();

        AngleSharp.Dom.IElement row = Assert.Single(page.FindAll("#agent-activity li"));
        Assert.Contains(completed, row.TextContent, StringComparison.Ordinal);
        Assert.Equal("/projects/3", row.QuerySelectorAll("a")[^1].GetAttribute("href"));
        Assert.Equal(more, page.Find("#agent-activity-more").TextContent.Trim());
        page.Find("#agent-activity-more").Click();

        Assert.Equal(2, page.FindAll("#agent-activity li").Count);
        Assert.NotEmpty(page.FindAll("#project-description-changes-8"));
        Assert.Empty(page.FindAll("#agent-activity-more"));
        Assert.Equal(new AgentActionCursor(change.At, change.Kind, change.EntryId), Server.Sent<ITaskActivityService, AgentActivityQuery>(service => service.GetByAgentsAsync(default!, default))[^1].Before);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("99999999999999")]
    [InlineData("-99999999999999")]
    [InlineData("99999999999999999999999")]
    [InlineData("yesterday")]
    public void A_since_that_is_no_moment_counts_as_none(string since)
    {
        UseLanguage("en");
        Navigation.NavigateTo($"{AgentActivityPage.ROUTE}?person=7&since={since}");

        Render<AgentActivityPage>();

        Assert.Equal(new AgentActivityQuery { PersonId = 7 }, Assert.Single(Server.Sent<ITaskActivityService, AgentActivityQuery>(service => service.GetByAgentsAsync(default!, default))));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void The_agent_screens_fit_a_phone(string code)
    {
        UseLanguage(code);

        AssertFitsAPhone(OpenConsent());
        AssertFitsAPhone(Render<ConnectedAgentsPage>());
        AssertFitsAPhone(RenderAdminPage(DefaultServerAnswers.ADMIN));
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
