using Bunit;
using Hasana.Application.AccessRequests;
using Hasana.Application.Inbox;
using Hasana.Application.People;
using Hasana.Application.Portfolios;
using Hasana.Application.Refusals;
using Hasana.Domain.AccessRequests;
using Hasana.Domain.Inbox;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Hasana.Server.Client.Tests.Extensions;

namespace Hasana.Server.Client.Tests;

public sealed class AccessRequestScreenTests : LocalisedContextBase
{
    private const long ZEPPELIN = 70;
    private const long BOARD = 71;
    private const long REQUEST = 5;

    private static readonly PersonSummary OMAR = new(9, "Omar Salem", "omar@alnoor.example");
    private static readonly PersonSummary LINA = new(10, "Lina Haddad", "lina@alnoor.example");

    public AccessRequestScreenTests()
    {
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IChangeFeed>(new StubChangeFeed());
    }

    [Theory]
    [InlineData("en", "You don't have access to 2 items", "Private project", "Private portfolio", "Owned by Art", "Request access", "Requested")]
    [InlineData("ar", "لا تملك صلاحية الوصول إلى عنصرين", "مشروع خاص", "محفظة خاصة", "يملكه Art", "طلب الوصول", "تم الطلب")]
    public void The_banner_folds_unreadable_items_to_one_line_and_Show_lists_each_by_kind_and_team_with_Request_access(
        string code, string line, string project, string portfolio, string owner, string request, string requested)
    {
        UseLanguage(code);
        AnswerHidden(new HiddenItemRow(new AccessItem(AccessItemKind.Project, ZEPPELIN), "Art", IsRequested: false),
            new HiddenItemRow(new AccessItem(AccessItemKind.Portfolio, BOARD), "Art", IsRequested: true));
        IRenderedComponent<PortfolioPage> page = Show();

        Assert.Equal(line, page.Find("#private-items p").TextContent);
        Assert.Empty(page.FindAll("#private-items-list"));
        page.Find("#private-items-toggle").Click();

        Assert.Equal([project, portfolio], page.FindAll("#private-items-list li .font-medium").Select(name => name.TextContent));
        Assert.Equal(owner, page.Find("#private-items-list li .text-muted").TextContent);
        Assert.Equal(request, page.Find("#request-access-Project-70").TextContent.Trim());
        Assert.Equal(requested, page.Find("#access-requested-Portfolio-71").TextContent);
        AssertFitsAPhone(page);
        page.Find("#request-access-Project-70").Click();

        AccessRequestForm sent = Assert.Single(Server.Sent<IAccessRequestService, AccessRequestForm>(service => service.RequestAsync(default!, default)));
        Assert.Equal((AccessItemKind.Project, ZEPPELIN), (sent.Kind, sent.ItemId));
    }

    [Theory]
    [InlineData("en", "This portfolio lists 1 item you can't see.")]
    [InlineData("ar", "تدرج هذه المحفظة عنصرًا واحدًا لا يمكنك رؤيته.")]
    public void A_portfolio_whose_items_are_all_hidden_shows_the_banner_and_does_not_claim_to_list_none(string code, string empty)
    {
        UseLanguage(code);
        Server.Answer<IPortfolioService, PortfolioDetail>(service => service.GetPortfolioAsync(0, default), DefaultServerAnswers.ROADMAP_DETAIL with { Projects = [], HiddenItemCount = 1 });
        AnswerHidden(new HiddenItemRow(new AccessItem(AccessItemKind.Project, ZEPPELIN), "Art", IsRequested: false));

        IRenderedComponent<PortfolioPage> page = Show();

        Assert.Single(page.FindAll("#private-items"));
        Assert.Equal(empty, page.Find("#portfolio-empty").TextContent);
    }

    [Fact]
    public void A_banner_that_cannot_be_read_leaves_the_portfolio_page_showing_its_projects()
    {
        UseLanguage("en");
        Server.Answer<IAccessRequestService, IReadOnlyList<HiddenItemRow>>(service => service.GetHiddenItemsAsync(0, default), () => throw new HttpRequestException("The server is down."));

        IRenderedComponent<PortfolioPage> page = Show();

        Assert.Empty(page.FindAll("#private-items"));
        Assert.Equal(2, page.FindAll("tr[id^=portfolio-project-]").Count);
    }

    [Fact]
    public void A_portfolio_with_nothing_hidden_shows_no_banner()
    {
        UseLanguage("en");

        Assert.Empty(Show().FindAll("#private-items"));
    }

    [Theory]
    [InlineData("en", "Grant", "Decline", "Why are you declining it? (optional)")]
    [InlineData("ar", "منح الوصول", "رفض", "لماذا ترفض الطلب؟ (اختياري)")]
    public void An_open_request_in_Team_intake_is_granted_or_declined_with_a_reason(string code, string grant, string decline, string reason)
    {
        UseLanguage(code);
        AnswerTeamIntake(AccessItem(NoticeKind.AccessRequested, new AccessRequestView(REQUEST, AccessRequestState.Open, null, null)));
        IRenderedComponent<InboxPage> page = ShowTeamIntake();

        Assert.Equal(grant, page.Find($"#grant-access-{REQUEST}").TextContent.Trim());
        Assert.Equal(decline, page.Find($"#decline-access-{REQUEST}-open").TextContent.Trim());
        Assert.Equal(reason, page.Find($"label[for=decline-access-reason-{REQUEST}]").TextContent);
        AssertFitsAPhone(page);
        TaskCompletionSource<object?> declining = Server.Hold<IAccessRequestService>(service => service.DeclineAsync(default!, default));
        page.Find($"#decline-access-{REQUEST}-open").Click();
        page.Find($"#decline-access-reason-{REQUEST}").Change("Board only");
        page.Find($"#decline-access-{REQUEST} form").Submit();
        Assert.Contains("Board only", page.Markup, StringComparison.Ordinal);
        Assert.Empty(page.FindAll($"#grant-access-{REQUEST}"));
        declining.SetException(new RefusedException(Refusal.UnknownAccessRequest));

        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("[role=alert]")));
        page.Find($"#decline-access-{REQUEST}-open").Click();
        Assert.Contains("Board only", page.Find($"#decline-access-{REQUEST}").InnerHtml, StringComparison.Ordinal);
        TaskCompletionSource<object?> granting = Server.Hold<IAccessRequestService>(service => service.GrantAsync(default, default));
        page.Find($"#grant-access-{REQUEST}").Click();
        Assert.NotEmpty(page.FindAll($"#access-state-{REQUEST}"));
        Assert.Empty(page.FindAll($"#grant-access-{REQUEST}"));
        granting.SetResult(null);

        Assert.Equal([REQUEST], Server.Sent<IAccessRequestService, long>(service => service.GrantAsync(0, default)));
        AccessDeclineForm declined = Assert.Single(Server.Sent<IAccessRequestService, AccessDeclineForm>(service => service.DeclineAsync(default!, default)));
        Assert.Equal((REQUEST, "Board only"), (declined.RequestId, declined.Reason));
    }

    [Theory]
    [InlineData("en", AccessRequestState.Granted, "Granted by Lina Haddad")]
    [InlineData("ar", AccessRequestState.Declined, "رفضه Lina Haddad")]
    [InlineData("en", AccessRequestState.NoLongerNeeded, "No longer needed")]
    public void An_answered_request_shows_who_answered_and_offers_no_answer(string code, AccessRequestState state, string shown)
    {
        UseLanguage(code);
        PersonSummary? answerer = state == AccessRequestState.NoLongerNeeded ? null : LINA;
        AnswerTeamIntake(AccessItem(NoticeKind.AccessRequested, new AccessRequestView(REQUEST, state, answerer, null)) with { IsNew = false });

        IRenderedComponent<InboxPage> page = ShowTeamIntake();

        Assert.Equal(shown, page.Find($"#access-state-{REQUEST}").TextContent);
        Assert.Empty(page.FindAll($"#grant-access-{REQUEST}, #decline-access-{REQUEST}-open"));
    }

    [Fact]
    public void A_declined_requester_reads_the_reason_and_opening_the_notice_goes_nowhere()
    {
        UseLanguage("en");
        Server.Answer<IInboxService, InboxQueue, IReadOnlyList<InboxItemView>>(service => service.GetItemsAsync(default, default),
            queue => queue == InboxQueue.Activity ? [AccessItem(NoticeKind.AccessDeclined, new AccessRequestView(REQUEST, AccessRequestState.Declined, LINA, "Board only"))] : []);
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo(InboxLink.PathOf(InboxView.Activity));
        IRenderedComponent<InboxPage> page = Render<InboxPage>();

        Assert.Contains("Reason: Board only", page.Find("#inbox-items").TextContent, StringComparison.Ordinal);
        Assert.Empty(page.FindAll($"#access-state-{REQUEST}"));
        navigation.NavigateTo(InboxLink.PathOf(InboxView.Activity, 8));

        Assert.EndsWith(InboxLink.PathOf(InboxView.Activity, 8), navigation.Uri, StringComparison.Ordinal);
    }

    private static InboxItemView AccessItem(NoticeKind kind, AccessRequestView request) =>
        new(8, kind, OMAR.AsActor(), null, null, "Omar Salem asks for access to the project Zeppelin", DefaultServerAnswers.POSTED, true, AccessRequest: request);

    private void AnswerHidden(params HiddenItemRow[] rows) =>
        Server.Answer<IAccessRequestService, IReadOnlyList<HiddenItemRow>>(service => service.GetHiddenItemsAsync(0, default), rows);

    private void AnswerTeamIntake(InboxItemView item) =>
        Server.Answer<IInboxService, InboxQueue, IReadOnlyList<InboxItemView>>(service => service.GetItemsAsync(default, default),
            queue => queue == InboxQueue.TeamIntake ? [item] : []);

    private IRenderedComponent<PortfolioPage> Show() =>
        Render<PortfolioPage>(parameters => parameters.Add(page => page.PortfolioId, DefaultServerAnswers.ROADMAP));

    private IRenderedComponent<InboxPage> ShowTeamIntake()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(InboxLink.PathOf(InboxView.TeamIntake));
        return RenderSignedIn<InboxPage>(DefaultServerAnswers.ADMIN);
    }
}
