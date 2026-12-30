using Bunit;
using Hasana.Application.GitHub;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.GitHub;
using Hasana.Domain.Reviews;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Tests.Extensions;

namespace Hasana.Server.Client.Tests;

public sealed class GitHubScreenTests : LocalisedContextBase
{
    private const string URL = "https://github.com/alnoor/site/pull/7";

    private static readonly DeliverableKindView GITHUB_KIND = new(2, 1, "Art", "GitHub pull request", DeliverableCarries.PullRequest, string.Empty, DeliverableIcon.PullRequest, true, true);

    private static readonly GitHubSettings CONNECTED = new(new ConnectedGitHubApp("https://github.com", 4242, "hasana-alnoor",
        "https://github.com/apps/hasana-alnoor/installations/new", false), "https://hasana.alnoor.example/github/webhooks");

    [Theory]
    [InlineData("en", "Connected to the app hasana-alnoor")]
    [InlineData("ar", "متصل بالتطبيق")]
    public void An_admin_sees_the_connected_app_where_to_install_it_and_switches_bot_reviews(string code, string status)
    {
        UseLanguage(code);
        Server.Answer<IGitHubService, GitHubSettings>(service => service.GetSettingsAsync(default), CONNECTED);
        Server.Answer<IGitHubService, GitHubSettings>(service => service.SwitchBotReviewsAsync(default!, default), CONNECTED);
        IRenderedComponent<GitHubPage> page = Render<GitHubPage>();

        Assert.Contains(status, page.Find("#github-status").TextContent.Replace("⁨", "").Replace("⁩", ""));
        Assert.Equal(CONNECTED.App!.InstallAddress, page.Find("#github-install").GetAttribute("href"));
        Assert.Contains(CONNECTED.WebhookAddress, page.Find("#github-webhook-address").TextContent);
        page.Find("#github-bot-reviews").Change(true);
        Assert.True(Assert.Single(Server.Sent<IGitHubService, BotReviewsSwitch>(service => service.SwitchBotReviewsAsync(default!, default))).IsOn);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Replace the connection")]
    [InlineData("ar", "استبدال الاتصال")]
    public void A_connected_page_folds_the_ways_to_connect_and_asks_before_new_keys_replace_the_connection(string code, string heading)
    {
        UseLanguage(code);
        Server.Answer<IGitHubService, GitHubSettings>(service => service.GetSettingsAsync(default), CONNECTED);
        Server.Answer<IGitHubService, GitHubSettings>(service => service.SaveKeysAsync(default!, default), CONNECTED with { App = CONNECTED.App! with { Slug = "hasana-new" } });
        IRenderedComponent<GitHubPage> page = Render<GitHubPage>();

        Assert.Equal(heading, page.Find("#github-replace > summary").TextContent);
        Assert.False(page.Find("#github-replace").HasAttribute("open"));
        Assert.NotNull(page.Find("#github-replace #github-manifest-form"));
        page.Find("#github-app-id").Change("77");
        page.Find("#github-private-key").Change("-----BEGIN RSA PRIVATE KEY-----");
        page.Find("#github-webhook-secret").Change("secret");
        Assert.Empty(page.FindAll("#github-keys-form button[type=submit]"));
        Assert.Contains("hasana-alnoor", page.Find("#github-replace-keys-dialog").TextContent);
        AssertFitsAPhone(page);

        page.Find("#github-replace-keys-confirm").Click();

        Assert.Equal(77, Assert.Single(Server.Sent<IGitHubService, GitHubKeysForm>(service => service.SaveKeysAsync(default!, default))).AppId);
        page.WaitForAssertion(() => Assert.Contains("hasana-new", page.Find("#github-status").TextContent));
    }

    [Theory]
    [InlineData("en", "Create GitHub App", "Once GitHub brings you back")]
    [InlineData("ar", "إنشاء تطبيق GitHub", "عندما يعيدك GitHub")]
    public void A_connected_page_asks_before_a_new_app_replaces_the_connection(string code, string button, string message)
    {
        UseLanguage(code);
        Server.Answer<IGitHubService, GitHubSettings>(service => service.GetSettingsAsync(default), CONNECTED);
        Server.Answer<IGitHubService, GitHubManifest>(service => service.StartManifestAsync(default!, default), new GitHubManifest("https://github.com/settings/apps/new?state=abc", "{}"));
        IRenderedComponent<GitHubPage> page = Render<GitHubPage>();

        Assert.Empty(page.FindAll("#github-manifest-form button[type=submit]"));
        Assert.Equal(button, page.Find("#github-replace-app").TextContent.Trim());
        string asked = page.Find("#github-replace-app-dialog").TextContent;
        Assert.All([message, "hasana-alnoor"], words => Assert.Contains(words, asked));
        Assert.Empty(Server.Sent<IGitHubService, GitHubManifestForm>(service => service.StartManifestAsync(default!, default)));

        page.Find("#github-replace-app-confirm").Click();

        page.WaitForAssertion(() => Assert.NotNull(page.Find("#github-manifest-post")));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void An_unconnected_page_shows_both_ways_to_connect_and_saves_keys_without_asking(string code)
    {
        UseLanguage(code);
        Server.Answer<IGitHubService, GitHubSettings>(service => service.GetSettingsAsync(default), CONNECTED with { App = null });
        IRenderedComponent<GitHubPage> page = Render<GitHubPage>();

        Assert.Empty(page.FindAll("#github-replace, #github-replace-keys, #github-replace-app"));
        Assert.NotNull(page.Find("#github-manifest-form"));
        Assert.NotNull(page.Find("#github-keys-form button[type=submit]"));
    }

    [Fact]
    public void Bot_reviews_switch_before_the_server_answers_and_back_when_that_is_refused()
    {
        UseLanguage("en");
        Server.Answer<IGitHubService, GitHubSettings>(service => service.GetSettingsAsync(default), CONNECTED);
        TaskCompletionSource<GitHubSettings> switching = Server.Hold<IGitHubService, GitHubSettings>(service => service.SwitchBotReviewsAsync(default!, default));
        IRenderedComponent<GitHubPage> page = Render<GitHubPage>();

        page.Find("#github-bot-reviews").Change(true);

        Assert.True(page.Find("#github-bot-reviews").HasAttribute("checked"));
        switching.SetException(new RefusedException(Refusal.NotWorkspaceAdmin));
        page.WaitForAssertion(() => Assert.False(page.Find("#github-bot-reviews").HasAttribute("checked")));
        Assert.NotEmpty(page.FindAll("[role=alert]"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Creating_the_app_posts_the_manifest_to_GitHub(string code)
    {
        UseLanguage(code);
        Server.Answer<IGitHubService, GitHubSettings>(service => service.GetSettingsAsync(default), CONNECTED with { App = null });
        Server.Answer<IGitHubService, GitHubManifest>(service => service.StartManifestAsync(default!, default),
            new GitHubManifest("https://github.com/settings/apps/new?state=abc", """{"name":"Hasana"}"""));
        IRenderedComponent<GitHubPage> page = Render<GitHubPage>();

        page.Find("#github-manifest-form").Submit();

        Assert.Equal("https://github.com/settings/apps/new?state=abc", page.Find("#github-manifest-post").GetAttribute("action"));
        Assert.Equal("""{"name":"Hasana"}""", page.Find("#github-manifest-post input[name=manifest]").GetAttribute("value"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_server_address_with_a_path_is_refused_beside_its_field(string code)
    {
        UseLanguage(code);
        Server.Answer<IGitHubService, GitHubSettings>(service => service.GetSettingsAsync(default), CONNECTED with { App = null });
        IRenderedComponent<GitHubPage> page = Render<GitHubPage>();

        page.Find("#github-manifest-server").Change("https://github.example.com/admin");
        page.Find("#github-manifest-form").Submit();

        Assert.Contains("https://github.example.com", page.Find("#github-manifest-form").TextContent);
        Assert.Empty(Server.Sent<IGitHubService, GitHubManifestForm>(service => service.StartManifestAsync(default!, default)));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_pull_request_is_asked_with_its_address_and_no_reviewers(string code)
    {
        UseLanguage(code);
        Server.Answer<IReviewService, ReviewRequestOptions>(service => service.GetRequestOptionsAsync(0, default),
            new ReviewRequestOptions([DefaultServerAnswers.SAAD], [DefaultServerAnswers.OMAR], [], [], [GITHUB_KIND]));
        IRenderedComponent<RequestApproval> ask = Render<RequestApproval>(parameters => parameters.AddTask(DefaultServerAnswers.SETUP_TASK_DETAIL with { CanEdit = true }));
        ask.Find("#request-approval-open").Click();

        Assert.Empty(ask.FindAll("#review-pull-request-0"));
        ask.Find("#review-kind-0").Change(ask.FindAll("#review-kind-0 option").Single(option => option.TextContent.Contains("GitHub", StringComparison.Ordinal)).GetAttribute("value"));
        Assert.Empty(ask.FindAll("#review-link-0"));
        ask.Find("#review-pull-request-0").Change(URL);

        Assert.Empty(ask.FindAll("#review-rule-0"));
        ask.Find("#request-approval-form").Submit();
        DeliverableForm sent = Assert.Single(Assert.Single(Server.Sent<IReviewService, RequestApprovalForm>(service => service.RequestApprovalAsync(default!, default))).Deliverables);
        Assert.Equal((URL, 0, GITHUB_KIND.Id), (sent.PullRequestUrl, sent.ReviewerIds.Count, sent.KindId));
        AssertFitsAPhone(ask);
    }

    [Fact]
    public void A_team_without_the_GitHub_kind_is_offered_no_pull_request_deliverable()
    {
        UseLanguage("en");
        Server.Answer<IReviewService, ReviewRequestOptions>(service => service.GetRequestOptionsAsync(0, default),
            new ReviewRequestOptions([DefaultServerAnswers.SAAD], [DefaultServerAnswers.OMAR], [], [], []));
        IRenderedComponent<RequestApproval> ask = Render<RequestApproval>(parameters => parameters.AddTask(DefaultServerAnswers.SETUP_TASK_DETAIL with { CanEdit = true }));
        ask.Find("#request-approval-open").Click();

        Assert.Empty(ask.FindAll("#review-kind-0"));
        Assert.Empty(ask.FindAll("#review-pull-request-0"));
    }

    [Theory]
    [InlineData("en", "Draft", "Waiting on GitHub for")]
    [InlineData("ar", "مسودة", "على GitHub بانتظار")]
    public void The_task_shows_the_pull_request_its_state_and_who_GitHub_waits_on(string code, string draft, string waiting)
    {
        UseLanguage(code);

        IRenderedComponent<TaskReview> review = Render<TaskReview>(parameters => parameters.AddTask(Asked(Pull() with { IsDraft = true, RequestedNames = ["octocat"] })));

        string shown = review.Find("#pull-request-5").TextContent;
        Assert.Equal(URL, review.Find("#pull-request-5 a").GetAttribute("href"));
        Assert.All(["alnoor/site#7", "Draw the new hero", draft, waiting, "octocat"], words => Assert.Contains(words, shown));
        AssertFitsAPhone(review);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void When_GitHub_cannot_be_read_reviewers_can_be_named_in_the_change_dialog(string code)
    {
        UseLanguage(code);
        Server.Answer<IReviewService, ReviewRequestOptions>(service => service.GetRequestOptionsAsync(0, default),
            new ReviewRequestOptions([DefaultServerAnswers.SAAD], [], [], [], []));

        IRenderedComponent<TaskReview> readable = Render<TaskReview>(parameters => parameters.AddTask(Asked(Pull())));
        IRenderedComponent<TaskReview> lost = Render<TaskReview>(parameters => parameters.AddTask(Asked(Pull() with { IsUnreadable = true })));
        readable.Find("#change-review-open").Click();
        lost.Find("#change-review-open").Click();

        Assert.Empty(readable.FindAll("#review-rule-0"));
        Assert.NotNull(lost.Find("#review-rule-0"));
        Assert.Single(lost.FindAll("#review-approvals-0, #review-github-approvals-0"));
    }

    [Theory]
    [InlineData("en", "Approved, waiting to be merged")]
    [InlineData("ar", "وُوفق عليه، بانتظار الدمج")]
    public void The_summary_says_an_approved_pull_request_waits_to_be_merged(string code, string words)
    {
        UseLanguage(code);

        IRenderedComponent<ReviewSummary> summary = Render<ReviewSummary>(parameters => parameters
            .Add(component => component.Review, Asked(Pull() with { IsAwaitingMerge = true }).Review!));

        Assert.Equal(words, summary.Find("p").TextContent.Trim());
    }

    [Theory]
    [InlineData("en", "Changes requested on GitHub · octocat")]
    [InlineData("ar", "طُلبت تعديلات على GitHub · octocat")]
    public void The_summary_names_who_asked_for_changes_on_GitHub(string code, string words)
    {
        UseLanguage(code);
        WorkReviewView review = Asked(Pull()).Review!;
        DeliverableView sentBack = review.Deliverables[0] with
        {
            Outcome = ReviewOutcome.ChangesRequested,
            Rounds = [review.Deliverables[0].Rounds[0] with { GitHubReviews = [new GitHubReviewView("octocat", Verdict.RequestChanges, DateTimeOffset.UnixEpoch)] }],
        };

        IRenderedComponent<ReviewSummary> summary = Render<ReviewSummary>(parameters => parameters
            .Add(component => component.Review, review with { Outcome = ReviewOutcome.ChangesRequested, Deliverables = [sentBack] }));

        Assert.Equal(words, summary.Find("p").TextContent.Trim());
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_pause_on_a_pull_request_that_names_nobody_waits_on_GitHub(string code)
    {
        UseLanguage(code);

        IRenderedComponent<DuePauseLine> line = Render<DuePauseLine>(parameters => parameters.Add(component => component.Pause, new DuePauseView(null, true, 0, [], [])));

        Assert.Equal("GitHub", line.Find("#task-due-pause bdi").TextContent);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void An_ended_pull_request_keeps_its_address_when_the_request_is_changed(string code)
    {
        UseLanguage(code);
        Server.Answer<IReviewService, ReviewRequestOptions>(service => service.GetRequestOptionsAsync(0, default),
            new ReviewRequestOptions([DefaultServerAnswers.SAAD], [DefaultServerAnswers.OMAR], [], [], []));
        IRenderedComponent<TaskReview> review = Render<TaskReview>(parameters => parameters.AddTask(Asked(Pull() with { IsDeciding = false })));

        review.Find("#change-review-open").Click();
        review.Find("#change-review-form").Submit();

        DeliverableForm sent = Assert.Single(Assert.Single(Server.Sent<IReviewService, RequestApprovalForm>(service => service.ChangeRequestAsync(default!, default))).Deliverables);
        Assert.Equal((URL, 0), (sent.PullRequestUrl, sent.ReviewerIds.Count));
    }

    private static PullRequestView Pull() => new(URL, "alnoor/site", 7, "Draw the new hero", PullRequestState.Open, false, false, false, true, []);

    private static TaskDetail Asked(PullRequestView pull) => DefaultServerAnswers.SETUP_TASK_DETAIL with
    {
        CanEdit = true,
        Review = new WorkReviewView(ReviewOutcome.Pending, false,
        [
            new DeliverableView(5, "", false, ApprovalRule.AtLeast, ReviewOutcome.Pending, false, 0, 1, [], [],
                [new ReviewRoundView(1, DefaultServerAnswers.SARA, DateTimeOffset.UnixEpoch, [])], ApprovalsAsked: 1, IsPending: true, PullRequest: pull),
        ], true),
    };
}
