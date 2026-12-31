using AngleSharp.Dom;
using Bunit;
using Hasana.Application.GitHub;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.GitHub;
using Hasana.Domain.Reviews;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Localisation;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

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
    [InlineData("en", PullRequestState.Open, true, "Draft", "Not ready yet")]
    [InlineData("ar", PullRequestState.Open, true, "مسودة", "ليس جاهزًا بعد")]
    [InlineData("en", PullRequestState.Open, false, "Open", "Nobody asked yet")]
    [InlineData("ar", PullRequestState.Open, false, "مفتوح", "لم يُطلب من أحد بعد")]
    [InlineData("en", PullRequestState.Merged, false, "Merged", null)]
    [InlineData("ar", PullRequestState.Merged, false, "مدموج", null)]
    [InlineData("en", PullRequestState.Closed, true, "Closed", null)]
    [InlineData("ar", PullRequestState.Closed, true, "مغلق", null)]
    public void The_card_says_the_state_in_words_and_its_own_icon_and_when_it_ended(string code, PullRequestState state, bool isDraft, string word, string? review)
    {
        UseLanguage(code);
        DateTimeOffset? closedAt = state == PullRequestState.Open ? null : DateTimeOffset.UnixEpoch;

        IRenderedComponent<TaskReview> screen = Render<TaskReview>(parameters => parameters.AddTask(Asked(Pull() with { State = state, IsDraft = isDraft, ClosedAt = closedAt })));

        Assert.Equal(word, screen.Find("#pull-request-5-state > span").TextContent);
        Assert.Equal(closedAt is null ? 0 : 1, screen.FindAll("#pull-request-5-state > time").Count);
        Assert.Equal(review, screen.FindAll("#pull-request-5-review dd").SingleOrDefault()?.TextContent.Trim());
        Assert.Empty(screen.FindAll("#pull-request-5 .reviewers"));
        AssertFitsAPhone(screen);
    }

    [Fact]
    public void Draft_open_merged_and_closed_each_have_an_icon_of_their_own()
    {
        UseLanguage("en");
        PullRequestView[] pulls = [Pull(), Pull() with { IsDraft = true }, Pull() with { State = PullRequestState.Merged }, Pull() with { State = PullRequestState.Closed }];

        IEnumerable<string> icons = pulls.Select(pull => Card(pull).Find("#pull-state svg").InnerHtml);

        Assert.Equal(pulls.Length, icons.Distinct().Count());
    }

    [Theory]
    [InlineData("en", "Lines added: 12,840, removed: 34", "in 6 files", "Opened by omar-dev", "read from GitHub")]
    [InlineData("ar", "الأسطر المضافة: 12,840، المحذوفة: 34", "في 6 ملفات", "فتحه omar-dev", "قُرئ من GitHub")]
    public void The_card_opens_on_GitHub_and_shows_its_size_its_branches_who_opened_it_and_when_it_was_read(string code, string lines, string files, string opened, string read)
    {
        UseLanguage(code);

        IRenderedComponent<PullRequestCard> card = Card(Pull());

        Assert.Equal((URL, "Draw the new hero"), (card.Find("#pull-link").GetAttribute("href"), card.Find("#pull-link").TextContent));
        Assert.Contains("alnoor/site#7", card.Find(".pull-request-head").TextContent);
        Assert.All([lines, files, "+12,840"], words => Assert.Contains(words, card.Find("#pull-size").TextContent));
        Assert.Equal(["feature/keep-cart", "main"], card.FindAll("#pull-branches [title]").Select(branch => branch.GetAttribute("title")));
        Assert.All([opened, read], words => Assert.Contains(words, card.Find(".pull-request-foot").TextContent));
        AssertFitsAPhone(card);
    }

    [Theory]
    [InlineData("en", "Opened ")]
    [InlineData("ar", "فُتح ")]
    public void A_card_whose_opener_is_unknown_says_only_when_it_was_opened(string code, string words)
    {
        UseLanguage(code);

        Assert.StartsWith(words, Card(Pull() with { OpenedBy = null }).Find(".pull-request-foot > span").TextContent);
    }

    [Theory]
    [InlineData("en", "Changes requested", "Changes requested", "Approved", "Asked to review", "asked again")]
    [InlineData("ar", "طُلبت تعديلات", "طُلبت تعديلات", "تمت الموافقة", "بانتظار المراجعة", "طُلبت المراجعة من جديد")]
    public void The_card_lists_each_reviewer_once_with_their_verdict_and_those_still_asked(string code, string state, string changes, string approved, string asked, string again)
    {
        UseLanguage(code);

        IRenderedComponent<PullRequestCard> card = Card(Pull() with
        {
            ReviewState = ReviewDecision.ChangesRequested,
            Reviews = [new GitHubReviewView("sara-k", Verdict.RequestChanges, DateTimeOffset.UnixEpoch), new GitHubReviewView("yousef99", Verdict.Approve, DateTimeOffset.UnixEpoch)],
            RequestedNames = ["sara-k", "store-reviews"],
        });

        Assert.Equal(state, card.Find("#pull-review dd").TextContent.Trim());
        Assert.Equal([("sara-k", changes), ("yousef99", approved), ("store-reviews", asked)],
            card.FindAll(".reviewer").Select(line => (line.QuerySelector("bdi")!.TextContent, line.QuerySelector(".reviewer-answer")!.TextContent.Trim())));
        Assert.Equal([true, false, false], card.FindAll(".reviewer").Select(line => line.TextContent.Contains(again, StringComparison.Ordinal)));
        Assert.Equal(2, card.FindAll(".reviewer time").Count);
        AssertFitsAPhone(card);
    }

    [Theory]
    [InlineData("en", "Waiting for a review")]
    [InlineData("ar", "بانتظار مراجعة")]
    public void The_card_waits_for_a_review_while_somebody_is_asked_or_one_approval_is_not_enough(string code, string words)
    {
        UseLanguage(code);

        Assert.Equal(words, Card(Pull() with { RequestedNames = ["octocat"] }).Find("#pull-review dd").TextContent.Trim());
        Assert.Equal(words, Card(Pull() with { Reviews = [new GitHubReviewView("octocat", Verdict.Approve, DateTimeOffset.UnixEpoch)] }).Find("#pull-review dd").TextContent.Trim());
    }

    [Theory]
    [InlineData("en", "GitHub cannot be read. This is what it said")]
    [InlineData("ar", "تتعذّر القراءة من GitHub. هذا ما ورد منه")]
    public void An_unreadable_card_says_how_old_its_facts_are(string code, string words)
    {
        UseLanguage(code);

        IElement alert = Card(Pull() with { IsUnreadable = true }).Find("#pull-unreadable[role=alert]");

        Assert.StartsWith(words, alert.TextContent.Trim());
        Assert.NotNull(alert.QuerySelector("time"));
        Assert.Empty(Card(Pull()).FindAll("[role=alert]"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void The_line_of_the_kind_shows_above_a_card_only_when_the_team_named_it(string code)
    {
        UseLanguage(code);
        DeliverableKindSummary unnamed = new(2, string.Empty, DeliverableCarries.PullRequest, DeliverableIcon.PullRequest);

        Assert.Empty(ShownAs(unnamed).FindAll("#deliverable-kind-5"));
        Assert.Contains("Site change", ShownAs(unnamed with { Name = "Site change" }).Find("#deliverable-kind-5").TextContent);

        IRenderedComponent<TaskReview> ShownAs(DeliverableKindSummary kind)
        {
            TaskDetail task = Asked(Pull());
            return Render<TaskReview>(parameters => parameters.AddTask(task with { Review = task.Review! with { Deliverables = [task.Review.Deliverables[0] with { Name = "Hero", Kind = kind }] } }));
        }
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
    [InlineData("en", "Approved", "read from GitHub")]
    [InlineData("ar", "موافَق عليه", "قُرئ من GitHub")]
    public void The_pull_request_shows_its_own_review_state_the_reviews_that_stand_and_when_it_was_read_after_the_Review_is_over(string code, string state, string read)
    {
        UseLanguage(code);
        TaskDetail task = Asked(Pull() with { IsDeciding = false, ReviewState = ReviewDecision.Approved, Reviews = [new GitHubReviewView("octocat", Verdict.Approve, DateTimeOffset.UnixEpoch)], RequestedNames = ["hubot"] });
        DeliverableView cancelled = task.Review!.Deliverables[0] with
        {
            IsOver = true,
            IsPending = false,
            Rounds = [task.Review.Deliverables[0].Rounds[0] with { GitHubReviews = [new GitHubReviewView("dismissed-cat", Verdict.Approve, DateTimeOffset.UnixEpoch)] }],
        };

        IRenderedComponent<TaskReview> review = Render<TaskReview>(parameters => parameters.AddTask(task with { Review = task.Review with { Deliverables = [cancelled] } }));

        string shown = review.Find("#pull-request-5").TextContent;
        Assert.All([state, read, "octocat", "hubot"], words => Assert.Contains(words, shown));
        Assert.DoesNotContain("dismissed-cat", shown);
        AssertFitsAPhone(review);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_merged_pull_request_that_nobody_reviewed_waits_for_no_review(string code)
    {
        UseLanguage(code);

        IRenderedComponent<TaskReview> review = Render<TaskReview>(parameters => parameters.AddTask(Asked(Pull() with { State = PullRequestState.Merged, RequestedNames = ["octocat"] })));

        string shown = review.Find("#pull-request-5").TextContent;
        Assert.DoesNotContain(Services.GetRequiredService<IStringLocalizer<Strings>>().Name(ReviewDecision.ReviewRequired), shown);
        Assert.DoesNotContain("octocat", shown);
    }

    [Theory]
    [InlineData("en", ReviewOutcome.Approved, false, "Round 2, approved on GitHub")]
    [InlineData("ar", ReviewOutcome.Approved, false, "الجولة 2، تمت الموافقة على GitHub")]
    [InlineData("en", ReviewOutcome.Approved, true, "Round 2, merged on GitHub")]
    [InlineData("ar", ReviewOutcome.Approved, true, "الجولة 2، تم الدمج على GitHub")]
    [InlineData("en", ReviewOutcome.Rejected, false, "Round 2, closed on GitHub without merging")]
    [InlineData("ar", ReviewOutcome.Rejected, false, "الجولة 2، أُغلق طلب الدمج على GitHub دون دمج")]
    [InlineData("en", ReviewOutcome.ChangesRequested, false, "Round 2, changes requested on GitHub")]
    [InlineData("ar", ReviewOutcome.ChangesRequested, false, "الجولة 2، طُلبت تعديلات على GitHub")]
    public void The_Review_says_in_one_line_what_decided_its_round_and_when_whatever_the_pull_request_became(string code, ReviewOutcome outcome, bool isApprovedByMerge, string words)
    {
        UseLanguage(code);
        WorkReviewView review = Asked(Pull() with { State = PullRequestState.Merged }).Review!;
        DeliverableView decided = review.Deliverables[0] with
        {
            Outcome = outcome,
            IsPending = false,
            Rounds = [review.Deliverables[0].Rounds[0] with
            {
                Number = 2,
                MirroredAt = DateTimeOffset.UnixEpoch,
                IsApprovedByMerge = isApprovedByMerge,
                GitHubReviews = [new GitHubReviewView("octocat", Verdict.RequestChanges, DateTimeOffset.UnixEpoch)],
            }],
        };

        IRenderedComponent<ReviewSummary> summary = Render<ReviewSummary>(parameters => parameters
            .Add(component => component.Review, review with { Outcome = outcome, Deliverables = [decided] }));

        Assert.Equal(words, summary.Find("p > span").TextContent);
        Assert.StartsWith($"{words} {summary.Find("p > time").TextContent}", summary.Find("p").TextContent.Trim());
        Assert.DoesNotContain("octocat", summary.Find("p").TextContent);
    }

    [Theory]
    [InlineData("en", false, false, "Round 1, waiting for a review on GitHub")]
    [InlineData("ar", false, false, "الجولة 1، بانتظار المراجعة على GitHub")]
    [InlineData("en", true, false, "Round 1, approved, waiting to be merged")]
    [InlineData("ar", true, false, "الجولة 1، تمت الموافقة، بانتظار الدمج")]
    [InlineData("en", false, true, "Round 1, waiting while the pull request is a draft")]
    [InlineData("ar", false, true, "الجولة 1، بانتظار اكتمال مسودة طلب الدمج")]
    public void The_Review_says_what_a_waiting_round_waits_for_without_naming_reviewers_on_GitHub(string code, bool isAwaitingMerge, bool isDraft, string words)
    {
        UseLanguage(code);

        IRenderedComponent<ReviewSummary> summary = Render<ReviewSummary>(parameters => parameters
            .Add(component => component.Review, Asked(Pull() with { IsAwaitingMerge = isAwaitingMerge, IsDraft = isDraft, RequestedNames = ["octocat"] }).Review!));

        Assert.Equal(words, summary.Find("p").TextContent.Trim());
    }

    [Theory]
    [InlineData("en", ReviewOutcome.Pending)]
    [InlineData("ar", ReviewOutcome.Pending)]
    [InlineData("en", ReviewOutcome.ChangesRequested)]
    [InlineData("ar", ReviewOutcome.ChangesRequested)]
    public void The_line_of_several_deliverables_names_GitHub_and_none_of_its_reviewers(string code, ReviewOutcome outcome)
    {
        UseLanguage(code);
        WorkReviewView review = Asked(Pull() with { RequestedNames = ["octocat"] }).Review!;
        DeliverableView site = review.Deliverables[0] with { Name = "site#7", Outcome = outcome, IsPending = outcome == ReviewOutcome.Pending };
        DeliverableView shop = site with { Id = 6, Name = "shop#8", Outcome = ReviewOutcome.Approved, IsPending = false };

        IRenderedComponent<ReviewSummary> summary = Render<ReviewSummary>(parameters => parameters
            .Add(component => component.Review, review with { Outcome = outcome, Deliverables = [site, shop] }));

        string shown = summary.Find("p").TextContent;
        Assert.Contains("GitHub", shown);
        Assert.Contains("site#7", shown);
        Assert.DoesNotContain("shop#8", shown);
        Assert.DoesNotContain("octocat", shown);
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
        Assert.Equal("alnoor/site#7 Draw the new hero", review.Find("#review-pull-0").TextContent);
        review.Find("#change-review-form").Submit();

        DeliverableForm sent = Assert.Single(Assert.Single(Server.Sent<IReviewService, RequestApprovalForm>(service => service.ChangeRequestAsync(default!, default))).Deliverables);
        Assert.Equal((URL, 0), (sent.PullRequestUrl, sent.ReviewerIds.Count));
    }

    private IRenderedComponent<PullRequestCard> Card(PullRequestView pull) => Render<PullRequestCard>(parameters => parameters.Add(card => card.Id, "pull").Add(card => card.Pull, pull));

    private static PullRequestView Pull() => new(URL, "alnoor/site", 7, "Draw the new hero", PullRequestState.Open, false, "omar-dev", DateTimeOffset.UnixEpoch, null, "feature/keep-cart", "main", new PullRequestSize(12840, 34, 6), false, false, true, [], ReviewDecision.ReviewRequired, [], DateTimeOffset.UnixEpoch);

    private static TaskDetail Asked(PullRequestView pull) => DefaultServerAnswers.SETUP_TASK_DETAIL with
    {
        CanEdit = true,
        Review = new WorkReviewView(ReviewOutcome.Pending, false,
        [
            new DeliverableView(5, "", false, ApprovalRule.AtLeast, ReviewOutcome.Pending, false, 0, 1, [], [],
                [new ReviewRoundView(1, DefaultServerAnswers.SARA, DateTimeOffset.UnixEpoch, []) { IsMirrored = true }], ApprovalsAsked: 1, IsPending: true, PullRequest: pull),
        ], true),
    };
}
