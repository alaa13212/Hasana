using Bunit;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Reviews;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Domain.GitHub;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>What is expected and the review of it as one section, and the request that starts from what is expected.</summary>
public sealed class ExpectedReviewScreenTests : LocalisedContextBase
{
    private const long TASK = 1;
    private const long HERO = 11;
    private const long PAGE = 12;
    private const long NOTES = 13;
    private const long VIDEO = 14;

    private static readonly PersonSummary OMAR = new(7, "Omar", "omar@example.com");
    private static readonly PersonSummary HUDA = new(8, "Huda", "huda@example.com");
    private static readonly PersonSummary LINA = new(9, "Lina", "lina@example.com");
    private static readonly DateTimeOffset ASKED_AT = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly DeliverableKindSummary LINK = new(32, "Figma file", DeliverableCarries.Link, DeliverableIcon.Design) { LinkHost = "figma.com" };
    private static readonly DeliverableKindSummary PULL = new(33, string.Empty, DeliverableCarries.PullRequest, DeliverableIcon.PullRequest);

    private static readonly ExpectedRights ASKING = new() { CanMarkNotNeeded = true, CanAsk = true };

    private static readonly ExpectedDeliverableView HERO_ITEM = new(HERO, "Hero layout", "Three sizes", LINK, ExpectedApproverView.From(HUDA)) { ApproverNow = ExpectedApproverView.From(HUDA), Rights = ASKING };
    private static readonly ExpectedDeliverableView PAGE_ITEM = new(PAGE, "Store page", string.Empty, PULL, null) { Rights = ASKING };
    private static readonly ExpectedDeliverableView NOTES_ITEM = new(NOTES, "Release notes", string.Empty, null, null) { Rights = new ExpectedRights { CanHandOver = true, CanMarkNotNeeded = true } };
    private static readonly ExpectedDeliverableView VIDEO_ITEM = new(VIDEO, "Teaser", string.Empty, null, ExpectedApproverView.From(LINA)) { ApproverNow = ExpectedApproverView.From(LINA), Rights = ASKING };

    private static readonly ExpectedDeliverablesView MISSING = new([HERO_ITEM, PAGE_ITEM, NOTES_ITEM, VIDEO_ITEM], CanAdd: false);

    /// <summary>A task on which one item is sent back, one waits, one is delivered and one is missing, with a Deliverable nobody expected.</summary>
    private static TaskDetail Reviewed => Bare(
        HERO_ITEM with { State = ExpectedState.SentBack, Rights = new ExpectedRights { CanMarkNotNeeded = true }, DeliverableId = 21 },
        VIDEO_ITEM with { State = ExpectedState.Delivered, Rights = default, DeliverableId = 23 },
        NOTES_ITEM) with
    {
        Review = ReviewOf(
            Asked(21, "Hero layout") with { Outcome = ReviewOutcome.ChangesRequested, IsPending = false, WaitingOn = [], CanResubmit = true, Rounds = [Round(new VerdictView(HUDA, Verdict.RequestChanges, "The small size cuts the logo", ASKED_AT))] },
            Asked(22, "Copy"),
            Asked(23, "Teaser") with { Outcome = ReviewOutcome.Approved, IsPending = false, Reviewers = [new ReviewerView(LINA, Verdict.Approve)], WaitingOn = [], Rounds = [Round(new VerdictView(LINA, Verdict.Approve, string.Empty, ASKED_AT))] }) with
        {
            CanChange = true,
            CanCancel = true,
        },
    };

    private readonly StubChangeFeed _changes = new();
    private readonly StubBrowserElements _elements = new();

    private IReadOnlyList<RequestApprovalForm> Requested => Server.Sent<IReviewService, RequestApprovalForm>(service => service.RequestApprovalAsync(default!, default));

    public ExpectedReviewScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IBrowserFiles>(new StubBrowserFiles());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton<IChangeFeed>(_changes);
        Server.Answer<IExpectedDeliverableService>(service => service.HandOverAsync(default!, default));
        Offer(new ReviewRequestOptions([LINA, OMAR], [], [], [], []) { Approvers = [HUDA] });
    }

    [Theory]
    [InlineData("en", "1 of 3 delivered", "Still to deliver", "In review", "Delivered", "Sent back", "Request approval again", "Edit request", "Cancel request")]
    [InlineData("ar", "سُلِّم 1 من 3", "لم يُسلَّم بعد", "قيد المراجعة", "سُلِّم", "أُعيد للتعديل", "طلب الموافقة من جديد", "تعديل الطلب", "إلغاء الطلب")]
    public void What_is_expected_and_its_review_are_one_section(string code, params string[] words)
    {
        UseLanguage(code);

        IRenderedComponent<TaskPane> pane = OpenPane(Reviewed);

        Assert.Empty(pane.FindAll("#task-review"));
        Assert.Equal(words[0], pane.Find("#expected-progress").TextContent);
        Assert.Equal(words[1..4], pane.FindAll("#task-expected h4").Select(heading => heading.TextContent));
        Assert.Equal(words[4], pane.Find("#expected-list .sr-only").TextContent);
        Assert.Contains("The small size cuts the logo", pane.Find("#expected-list #deliverable-21 .reviewer").TextContent, StringComparison.Ordinal);
        Assert.Equal(words[5], pane.Find("#resubmit-review-21").TextContent.Trim());
        Assert.Contains("Huda", pane.Find("#expected-in-review #deliverable-22 .reviewer").TextContent, StringComparison.Ordinal);
        Assert.Contains("Lina", pane.Find("#expected-delivered #deliverable-23 .reviewer").TextContent, StringComparison.Ordinal);
        Assert.NotNull(pane.Find("#expected-delivered #deliverable-23 .reviewer time"));
        Assert.Equal(["Copy"], pane.FindAll("li:has(#deliverable-22) .expected-name").Select(name => name.TextContent));
        Assert.Equal((words[6], words[7]), (pane.Find("#task-expected .expected-foot #change-review-open").TextContent.Trim(), pane.Find(".expected-foot #cancel-review").TextContent.Trim()));
        AssertFitsAPhone(pane);
    }

    [Fact]
    public async Task What_was_sent_back_is_asked_about_again_in_the_list()
    {
        Server.Answer<IReviewService>(service => service.ResubmitAsync(default!, default));
        IRenderedComponent<TaskPane> pane = OpenPane(Reviewed);

        await pane.Find("#ask-again-21").SubmitAsync();

        Assert.Equal((TASK, 21L), Assert.Single(Server.Sent<IReviewService, ResubmitForm>(service => service.ResubmitAsync(default!, default)).Select(sent => (sent.TaskId, sent.DeliverableId))));
        Assert.Equal($"expected-name-{HERO}", _elements.FocusedIfLost[^1]);
    }

    [Theory]
    [InlineData("en", "Review")]
    [InlineData("ar", "المراجعة")]
    public void A_reviewer_answers_at_the_top_while_the_list_only_says_that_it_is_in_review(string code, string heading)
    {
        UseLanguage(code);
        DeliverableView asked = Asked(21, "Hero layout") with { CanAnswer = true };

        IRenderedComponent<TaskPane> pane = OpenPane(Bare(HERO_ITEM with { State = ExpectedState.InReview, Rights = default, DeliverableId = 21 }, NOTES_ITEM) with { Review = ReviewOf(asked, Asked(22, "Copy")) }, HUDA);

        Assert.Equal(heading, pane.Find("#task-review h3").TextContent.Trim());
        Assert.Single(pane.FindAll("#deliverable-21"));
        Assert.NotEmpty(pane.FindAll("#task-review #deliverable-21 .verdict-form"));
        Assert.Contains("Hero layout", pane.Find("#expected-in-review").TextContent, StringComparison.Ordinal);
        Assert.NotEmpty(pane.FindAll("#task-expected #deliverable-22"));
        Assert.Empty(pane.FindAll("#task-review #change-review-open"));
    }

    [Fact]
    public void A_rejected_item_is_asked_about_with_its_own_button_and_a_cancelled_one_shows_no_review()
    {
        DeliverableView rejected = Asked(21, "Hero layout") with { Outcome = ReviewOutcome.Rejected, IsPending = false, WaitingOn = [], CanResubmit = true };
        DeliverableView cancelled = Asked(22, "Teaser") with { IsOver = true, IsPending = false, WaitingOn = [], CanResubmit = true };

        IRenderedComponent<TaskPane> pane = OpenPane(Bare(HERO_ITEM with { DeliverableId = 21 }, VIDEO_ITEM with { DeliverableId = 22 }) with { Review = ReviewOf(rejected, cancelled) });

        Assert.NotEmpty(pane.FindAll("#expected-list #deliverable-21"));
        Assert.Empty(pane.FindAll("#deliverable-22, #ask-again-21, #resubmit-review-21, #resubmit-review-dialog-21-open"));
        Assert.Equal(2, pane.FindAll("[id^=ask-expected-]").Count);
    }

    [Theory]
    [InlineData("en", "Figma file · Three sizes", "In the request above", "Another deliverable", "Add Store page to the request")]
    [InlineData("ar", "Figma file · Three sizes", "ضمن الطلب أعلاه", "مُخرَج آخر", "إضافة Store page إلى الطلب")]
    public async Task The_request_starts_from_every_missing_item_with_an_approver(string code, string detail, string asked, string another, string add)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = OpenPane(Bare([.. MISSING.Items]));

        await pane.Find("#request-approval-open").ClickAsync();

        Assert.Equal(["Hero layout", "Teaser"], pane.FindAll(".asked-part-band h4").Select(title => title.TextContent));
        Assert.Equal(detail, pane.Find("#deliverable-fields-0 .expected-detail").TextContent);
        Assert.Contains("Huda", pane.Find("#deliverable-fields-0 .ask-sentence").TextContent, StringComparison.Ordinal);
        Assert.Contains("Lina", pane.Find("#deliverable-fields-1 .ask-sentence").TextContent, StringComparison.Ordinal);
        Assert.NotNull(pane.Find("#review-link-0"));
        Assert.Empty(pane.FindAll("#review-name-0, #review-kind-0, #review-optional-0"));
        await pane.WaitForAssertionAsync(() => Assert.Equal(asked, pane.Find($"#expected-asked-{HERO}").TextContent));
        Assert.Empty(pane.FindAll($"#ask-expected-{HERO}"));
        Assert.Equal(another, pane.Find("#add-deliverable").TextContent.Trim());
        Assert.Equal(add, Plain(pane.Find($"#ask-item-{PAGE}").GetAttribute("aria-label")!));
        AssertFitsAPhone(pane);
    }

    [Theory]
    [InlineData("en", "GitHub pull request", "Add GitHub pull request 2 to the request")]
    [InlineData("ar", "طلب دمج على GitHub", "إضافة طلب دمج على GitHub 2 إلى الطلب")]
    public async Task Items_of_one_kind_without_a_name_are_told_apart_by_the_number_they_are_asked_under(string code, string heading, string addSecond)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = OpenPane(Bare(VIDEO_ITEM, PAGE_ITEM with { Name = string.Empty }, PAGE_ITEM with { Id = HERO, Name = string.Empty }));
        await pane.Find("#request-approval-open").ClickAsync();
        Assert.Equal([heading, $"{heading} 2"], pane.FindAll("[id^=ask-item-]").Select(button => button.TextContent.Trim()));
        Assert.Equal(addSecond, Plain(pane.Find($"#ask-item-{HERO}").GetAttribute("aria-label")!));

        await pane.Find($"#ask-item-{PAGE}").ClickAsync();

        Assert.Equal(["Teaser", heading], pane.FindAll(".asked-part-band h4").Select(title => title.TextContent));
        Assert.Equal(addSecond, Plain(Assert.Single(pane.FindAll("[id^=ask-item-]")).GetAttribute("aria-label")!));
    }

    [Fact]
    public async Task Removing_a_card_leaves_its_item_to_deliver_and_a_button_that_puts_it_back()
    {
        IRenderedComponent<TaskPane> pane = OpenPane(Bare([.. MISSING.Items]));
        await pane.Find("#request-approval-open").ClickAsync();

        await pane.Find("#remove-deliverable-1").ClickAsync();

        await pane.WaitForAssertionAsync(() => Assert.NotNull(pane.Find($"#ask-expected-{VIDEO}")));
        await pane.Find($"#ask-item-{VIDEO}").ClickAsync();
        Assert.Equal(["Hero layout", "Teaser"], pane.FindAll(".asked-part-band h4").Select(title => title.TextContent));
        Assert.Equal("deliverable-fields-1", _elements.Focused[^1]);
        await pane.Find("#remove-deliverable-1").ClickAsync();
        await pane.Find("#review-link-0").ChangeAsync("https://figma.com/hero");
        TaskCompletionSource<object?> sending = Server.Hold<IReviewService>(service => service.RequestApprovalAsync(default!, default));
        Task asking = pane.Find("#request-approval-form").SubmitAsync();

        await pane.WaitForAssertionAsync(() => Assert.Contains("Hero layout", pane.Find("#expected-in-review").TextContent, StringComparison.Ordinal));
        Assert.Equal(3, pane.FindAll("#expected-list > li").Count);
        DeliverableForm sent = Assert.Single(Assert.Single(Requested).Deliverables);
        Assert.Equal((HERO, "https://figma.com/hero", HUDA.Id), (sent.ExpectedId!.Value, sent.Link, Assert.Single(sent.ReviewerIds)));
        sending.SetResult(null);
        await asking;
        Assert.Equal($"expected-name-{HERO}", _elements.FocusedIfLost[^1]);
    }

    [Fact]
    public async Task Asking_on_an_item_opens_the_request_about_it_alone_and_adds_another_to_an_open_one()
    {
        IRenderedComponent<TaskPane> pane = OpenPane(Bare([.. MISSING.Items]));

        await pane.Find($"#ask-expected-{VIDEO}").ClickAsync();
        Assert.Equal(["Teaser"], pane.FindAll(".asked-part-band h4").Select(title => title.TextContent));
        await pane.Find("#review-note").ChangeAsync("Look at the colours");

        await pane.Find($"#ask-expected-{HERO}").ClickAsync();
        await pane.WaitForAssertionAsync(() => Assert.Equal(["Teaser", "Hero layout"], pane.FindAll(".asked-part-band h4").Select(title => title.TextContent)));
        Assert.Equal("deliverable-fields-1", _elements.Focused[^1]);
        Assert.Equal("Look at the colours", pane.Find("#review-note").GetAttribute("value"));
        await pane.WaitForAssertionAsync(() => Assert.Empty(pane.FindAll($"#ask-expected-{HERO}, #ask-expected-{VIDEO}")));
    }

    [Fact]
    public async Task Closing_an_untouched_request_leaves_nothing_asked_and_the_next_one_starts_over()
    {
        IRenderedComponent<TaskPane> pane = OpenPane(Bare([.. MISSING.Items]));
        await pane.Find($"#ask-expected-{VIDEO}").ClickAsync();

        await pane.Find("#request-approval-cancel").ClickAsync();

        await pane.WaitForAssertionAsync(() => Assert.NotNull(pane.Find($"#ask-expected-{VIDEO}")));
        Assert.Empty(pane.FindAll("#request-approval"));
        await pane.Find("#request-approval-open").ClickAsync();
        Assert.Equal(2, pane.FindAll(".asked-part").Count);
    }

    [Theory]
    [InlineData("en", "Pick at least one reviewer.")]
    [InlineData("ar", "اختر مراجعًا واحدًا على الأقل.")]
    public async Task An_item_whose_approver_is_the_assignee_by_now_asks_for_somebody_else(string code, string refused)
    {
        UseLanguage(code);
        Offer(new ReviewRequestOptions([OMAR, LINA], [], [], [], []));
        IRenderedComponent<TaskPane> pane = OpenPane(Bare(VIDEO_ITEM with { Approver = ExpectedApproverView.From(OMAR), ApproverNow = null }) with { Assignee = OMAR }, HUDA);
        await pane.Find($"#ask-expected-{VIDEO}").ClickAsync();
        Assert.Empty(pane.FindAll(".asked-party"));

        await pane.Find("#request-approval-form").SubmitAsync();

        Assert.Equal(refused, pane.Find("#review-reviewers-0-refusal").TextContent);
        Assert.Empty(Requested);
        pane.Pick("review-reviewers-0", 0);
        await pane.Find("#request-approval-form").SubmitAsync();
        Assert.Equal([LINA.Id], Assert.Single(Assert.Single(Requested).Deliverables).ReviewerIds);
    }

    [Theory]
    [InlineData("en", "This is marked as not needed. It has to be put back first.")]
    [InlineData("ar", "حُدِّد هذا المُخرَج كغير لازم، ولا بد من إعادته أولًا.")]
    public async Task A_card_says_when_its_item_can_no_longer_be_asked_about(string code, string ending)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = OpenPane(Bare([.. MISSING.Items]));
        await pane.Find("#request-approval-open").ClickAsync();

        Answer(Bare([.. MISSING.With(HERO, item => item.NotNeeded("Gone")).Items]));
        await pane.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Task, TASK)));

        await pane.WaitForAssertionAsync(() => Assert.Equal(ending, pane.Find("#review-item-0-ending").TextContent));
    }

    [Theory]
    [InlineData("en", "Link pull request for Store page")]
    [InlineData("ar", "ربط طلب الدمج من أجل Store page")]
    public async Task Linking_a_pull_request_on_an_item_asks_for_its_review_at_once(string code, string link)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = OpenPane(Bare(PAGE_ITEM));
        Assert.Equal(link, Plain(pane.Find($"#link-expected-{PAGE}-open").TextContent));
        await pane.Find($"#link-expected-{PAGE}-open").ClickAsync();
        await pane.Find($"#link-expected-{PAGE}-form").SubmitAsync();
        Assert.Empty(Requested);

        await pane.Find($"#link-expected-{PAGE}-url").ChangeAsync("https://github.com/northwind/store/pull/512");
        AssertFitsAPhone(pane);
        await pane.Find($"#link-expected-{PAGE}-form").SubmitAsync();

        DeliverableForm sent = Assert.Single(Assert.Single(Requested).Deliverables);
        Assert.Equal((TASK, PAGE, "https://github.com/northwind/store/pull/512"), (Requested[0].TaskId, sent.ExpectedId!.Value, sent.PullRequestUrl));
        Assert.Empty(pane.FindAll("#request-approval"));
    }

    [Theory]
    [InlineData("en", "Pull request details")]
    [InlineData("ar", "تفاصيل طلب الدمج")]
    public async Task A_delivered_pull_request_folds_to_its_title_and_state(string code, string details)
    {
        UseLanguage(code);
        DeliverableView merged = Asked(21, "Store page") with { Reviewers = [], WaitingOn = [], PullRequest = Pull(PullRequestState.Merged), Kind = PULL };

        IRenderedComponent<TaskPane> waiting = OpenPane(Bare(PAGE_ITEM with { State = ExpectedState.InReview, Rights = default, DeliverableId = 21 }) with { Review = ReviewOf(merged with { PullRequest = Pull(PullRequestState.Open) }) });
        Assert.NotEmpty(waiting.FindAll("#expected-in-review #pull-request-21-size"));
        Assert.Empty(waiting.FindAll("#pull-request-21-details"));

        IRenderedComponent<TaskPane> pane = OpenPane(Bare(PAGE_ITEM with { State = ExpectedState.Delivered, Rights = default, DeliverableId = 21 }) with { Review = ReviewOf(merged with { Outcome = ReviewOutcome.Approved, IsPending = false }) });
        Assert.Contains("New banner", pane.Find("#expected-delivered #pull-request-21").TextContent, StringComparison.Ordinal);
        Assert.Empty(pane.FindAll("#pull-request-21-size"));
        Assert.Equal((details, "false"), (pane.Find("#pull-request-21-details").TextContent.Trim(), pane.Find("#pull-request-21-details").GetAttribute("aria-expanded")));

        await pane.Find("#pull-request-21-details").ClickAsync();
        Assert.NotEmpty(pane.FindAll("#pull-request-21-size"));
        Assert.Equal("true", pane.Find("#pull-request-21-details").GetAttribute("aria-expanded"));
    }

    [Fact]
    public async Task A_Deliverable_that_waits_is_picked_for_an_item_which_then_stands_as_its_review()
    {
        DeliverableView draft = Asked(21, "Draft") with { Link = "https://figma.com/draft" };
        IRenderedComponent<TaskPane> pane = OpenPane(Bare(HERO_ITEM, VIDEO_ITEM) with { Review = ReviewOf(draft) });
        TaskCompletionSource<object?> sending = Server.Hold<IExpectedDeliverableService>(service => service.HandOverAsync(default!, default));

        Task picking = pane.Find($"#hand-over-expected-{HERO}-deliverable-21").ClickAsync();

        await pane.WaitForAssertionAsync(() => Assert.Equal(["Hero layout"], pane.FindAll("#expected-in-review .expected-name").Select(name => name.TextContent)));
        Assert.Equal(21, Assert.Single(Server.Sent<IExpectedDeliverableService, HandOverForm>(service => service.HandOverAsync(default!, default))).DeliverableId);
        sending.SetResult(null);
        await picking;
    }

    [Theory]
    [InlineData("en", "Request approval", "Add Hero layout to the request")]
    [InlineData("ar", "طلب الموافقة", "إضافة Hero layout إلى الطلب")]
    public async Task What_was_sent_back_to_its_own_reviewer_is_asked_of_somebody_else(string code, string ask, string add)
    {
        UseLanguage(code);
        Offer(new ReviewRequestOptions([HUDA, LINA], [], [], [], []) { Approvers = [OMAR] });
        IRenderedComponent<TaskPane> pane = OpenPane(SentBackTo(OMAR, ASKING), HUDA);
        Assert.Equal(ask, pane.Find($"#ask-expected-{HERO}").TextContent.Trim());
        Assert.Empty(pane.FindAll("#ask-again-21, #resubmit-review-21"));

        await pane.Find("#request-approval-open").ClickAsync();
        Assert.Equal(["Hero layout", "Teaser"], pane.FindAll(".asked-part-band h4").Select(title => title.TextContent));
        await pane.Find("#remove-deliverable-0").ClickAsync();
        await pane.WaitForAssertionAsync(() => Assert.Equal(add, Plain(pane.Find($"#ask-item-{HERO}").GetAttribute("aria-label")!)));
        await pane.Find($"#ask-item-{HERO}").ClickAsync();
        Assert.Empty(pane.FindAll("#deliverable-fields-1 .asked-party"));
        AssertFitsAPhone(pane);
        pane.Pick("review-reviewers-1", 0);
        await pane.Find("#request-approval-form").SubmitAsync();

        DeliverableForm sent = Assert.Single(Requested).Deliverables[1];
        Assert.Equal((HERO, LINA.Id), (sent.ExpectedId!.Value, Assert.Single(sent.ReviewerIds)));
    }

    [Theory]
    [InlineData("en", "Lina, who gave the task, approves it")]
    [InlineData("ar", "بموافقة Lina، من كلّف بالمهمة")]
    public void What_was_sent_back_names_its_approver_when_its_review_asked_somebody_else(string code, string approves)
    {
        UseLanguage(code);
        DeliverableView asked = SentBack(HUDA);

        IRenderedComponent<TaskPane> replaced = OpenPane(Bare(HERO_ITEM with { State = ExpectedState.SentBack, Rights = default, DeliverableId = 21, Approver = ExpectedApproverView.ASKER, ApproverNow = ExpectedApproverView.From(LINA) }) with { Review = ReviewOf(asked) });
        Assert.Equal(approves, Plain(replaced.Find("#expected-list .expected-approver").TextContent));

        IRenderedComponent<TaskPane> same = OpenPane(Bare(HERO_ITEM with { State = ExpectedState.SentBack, Rights = default, DeliverableId = 21 }) with { Review = ReviewOf(asked) });
        Assert.Empty(same.FindAll(".expected-approver"));
    }

    [Theory]
    [InlineData("en", "Required")]
    [InlineData("ar", "إلزامي")]
    public async Task A_Required_reviewer_who_is_the_assignee_is_asked_about_other_work_only(string code, string required)
    {
        UseLanguage(code);
        Offer(new ReviewRequestOptions([OMAR, LINA], [OMAR], [], [], []));
        IRenderedComponent<TaskPane> pane = OpenPane(Bare(VIDEO_ITEM) with { Assignee = OMAR }, HUDA);

        await pane.Find($"#ask-expected-{VIDEO}").ClickAsync();
        Assert.Contains("Lina", pane.Find("#deliverable-fields-0 .ask-sentence").TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain(required, pane.Find("#deliverable-fields-0").TextContent, StringComparison.Ordinal);
        await pane.Find("#add-deliverable").ClickAsync();
        Assert.Contains(required, pane.Find("#deliverable-fields-1").TextContent, StringComparison.Ordinal);
        await pane.Find("#remove-deliverable-1").ClickAsync();
        await pane.Find("#request-approval-form").SubmitAsync();

        Assert.Equal([LINA.Id], Assert.Single(Assert.Single(Requested).Deliverables).ReviewerIds);
    }

    [Fact]
    public async Task Items_that_go_by_their_kind_are_numbered_alike_in_the_request_and_in_review()
    {
        ExpectedDeliverableView link = HERO_ITEM with { Name = string.Empty };
        IRenderedComponent<TaskPane> asking = OpenPane(Bare(link, link with { Id = VIDEO }));
        await asking.Find("#request-approval-open").ClickAsync();
        Assert.Equal(["Figma file", "Figma file 2"], asking.FindAll(".asked-part-band h4").Select(title => title.TextContent));

        DeliverableView asked = Asked(21, LINK.Name) with { Kind = LINK };
        ExpectedDeliverableView inReview = link with { State = ExpectedState.InReview, Rights = default, DeliverableId = 21 };
        IRenderedComponent<TaskPane> pane = OpenPane(Bare(inReview, inReview with { Id = VIDEO, DeliverableId = 22 }) with { Review = ReviewOf(asked, asked with { Id = 22 }) });

        Assert.Equal(["Figma file", "Figma file 2"], pane.FindAll("#expected-in-review .expected-name").Select(name => name.TextContent.Trim()));
    }

    [Fact]
    public async Task Putting_back_what_was_sent_back_shows_it_sent_back_at_once()
    {
        TaskCompletionSource<object?> sending = Server.Hold<IExpectedDeliverableService>(service => service.PutBackAsync(default!, default));
        IRenderedComponent<TaskPane> pane = OpenPane(Dismissed(SentBack(HUDA)));

        Task puttingBack = pane.Find($"#put-back-expected-{HERO}").ClickAsync();

        await pane.WaitForAssertionAsync(() => Assert.Equal("Sent back", pane.Find("#expected-list .sr-only").TextContent));
        sending.SetResult(null);
        await puttingBack;
    }

    [Fact]
    public async Task Editing_the_request_leaves_out_what_is_Not_needed_and_the_assignee()
    {
        Server.Answer<IReviewService>(service => service.ChangeRequestAsync(default!, default));
        DeliverableView teaser = Asked(22, "Teaser") with { Reviewers = [new ReviewerView(OMAR), new ReviewerView(LINA)], WaitingOn = [OMAR, LINA], Rounds = [Round() with { Author = HUDA }] };
        TaskDetail detail = Dismissed(SentBack(HUDA), VIDEO_ITEM with { State = ExpectedState.InReview, Rights = default, DeliverableId = 22 }) with { Assignee = OMAR };
        Offer(new ReviewRequestOptions([OMAR, LINA], [], [], [], []));
        IRenderedComponent<TaskPane> pane = OpenPane(detail with { Review = ReviewOf(SentBack(HUDA), teaser) with { CanChange = true } }, HUDA);

        await pane.Find("#change-review-open").ClickAsync();
        await pane.Find("#change-review-form").SubmitAsync();

        DeliverableForm sent = Assert.Single(Assert.Single(Server.Sent<IReviewService, RequestApprovalForm>(service => service.ChangeRequestAsync(default!, default))).Deliverables);
        Assert.Equal((22, LINA.Id), (sent.Id!.Value, Assert.Single(sent.ReviewerIds)));
    }

    [Theory]
    [InlineData("en", "Now the assignee, so can’t approve this", "This cannot go on until you ask somebody else.", "Ask somebody else in their place")]
    [InlineData("ar", "أصبحت المهمة مُسنَدة إليه، فلا يمكنه الموافقة", "لا يمكن المتابعة حتى تطلب من شخص آخر.", "اطلب من شخص آخر بدلًا منه")]
    public async Task A_reviewer_who_became_the_assignee_is_marked_and_somebody_else_is_asked(string code, string mark, string move, string hint)
    {
        UseLanguage(code);
        Server.Answer<IReviewService>(service => service.ChangeRequestAsync(default!, default));
        DeliverableView teaser = Asked(22, "Teaser") with { Reviewers = [new ReviewerView(LINA) { IsOwnWork = true }, new ReviewerView(HUDA)], WaitingOn = [HUDA], IsStalled = true, StalledByAssignee = new StalledRequest(2, []) };
        TaskDetail detail = Bare(VIDEO_ITEM with { State = ExpectedState.InReview, Rights = default, DeliverableId = 22 }) with { Assignee = LINA, Review = ReviewOf(teaser) with { CanChange = true } };
        PersonSummary nora = new(31, "Nora", "nora@example.com");
        Offer(new ReviewRequestOptions([LINA, HUDA, nora], [], [], [], []));
        IRenderedComponent<TaskPane> pane = OpenPane(detail);

        Assert.Contains(mark, pane.Find($"#reviewer-22-{LINA.Id}").TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain(mark, pane.Find($"#reviewer-22-{HUDA.Id}").TextContent, StringComparison.Ordinal);
        Assert.Equal(move, pane.Find("#deliverable-stalled-22").TextContent.Trim());

        await pane.Find("#change-review-open").ClickAsync();
        Assert.Contains(hint, pane.Find("#review-short-0").TextContent, StringComparison.Ordinal);
        AssertFitsAPhone(pane);
        pane.Pick("review-reviewers-0-add", 0);
        Assert.Empty(pane.FindAll("#review-short-0"));

        await pane.Find("#change-review-form").SubmitAsync();
        DeliverableForm sent = Assert.Single(Assert.Single(Server.Sent<IReviewService, RequestApprovalForm>(service => service.ChangeRequestAsync(default!, default))).Deliverables);
        Assert.Equal([HUDA.Id, nora.Id], sent.ReviewerIds);
    }

    [Fact]
    public async Task Editing_the_request_keeps_the_assignee_whose_approval_counts()
    {
        Server.Answer<IReviewService>(service => service.ChangeRequestAsync(default!, default));
        DeliverableView teaser = Asked(22, "Teaser") with { Reviewers = [new ReviewerView(LINA, Verdict.Approve) { IsOwnWork = true, IsKept = true }, new ReviewerView(HUDA)], WaitingOn = [HUDA] };
        TaskDetail detail = Bare(VIDEO_ITEM with { State = ExpectedState.InReview, Rights = default, DeliverableId = 22 }) with { Assignee = LINA, Review = ReviewOf(teaser) with { CanChange = true } };
        Offer(new ReviewRequestOptions([LINA, HUDA], [], [], [], []));
        IRenderedComponent<TaskPane> pane = OpenPane(detail);

        await pane.Find("#change-review-open").ClickAsync();
        await pane.Find("#change-review-form").SubmitAsync();

        DeliverableForm sent = Assert.Single(Assert.Single(Server.Sent<IReviewService, RequestApprovalForm>(service => service.ChangeRequestAsync(default!, default))).Deliverables);
        Assert.Equal([LINA.Id, HUDA.Id], sent.ReviewerIds);
    }

    [Theory]
    [InlineData("en", "Changes requested by Huda")]
    [InlineData("ar", "Huda")]
    public async Task What_was_set_aside_is_not_still_to_deliver_and_its_verdict_stays_in_the_activity(string code, string verdict)
    {
        UseLanguage(code);
        Server.Answer<IReviewService>(service => service.ChangeRequestAsync(default!, default));
        DeliverableView teaser = Asked(22, "Teaser");
        IRenderedComponent<TaskPane> pane = OpenPane(Bare(NOTES_ITEM) with { Review = ReviewOf(SentBack(HUDA).SetAside(), teaser) with { CanChange = true } });

        Assert.Equal(["Release notes"], pane.FindAll("#expected-list .expected-name").Select(name => name.TextContent.Trim()));
        Assert.Empty(pane.FindAll("#deliverable-21"));
        Assert.Contains(verdict, Plain(pane.Find("#review-pinned-21").TextContent), StringComparison.Ordinal);

        await pane.Find("#change-review-open").ClickAsync();
        await pane.Find("#change-review-form").SubmitAsync();
        Assert.Equal([22], Assert.Single(Server.Sent<IReviewService, RequestApprovalForm>(service => service.ChangeRequestAsync(default!, default))).Deliverables.Select(part => part.Id!.Value));
    }

    [Fact]
    public async Task Removing_what_was_sent_back_takes_its_Deliverable_off_the_list_at_once()
    {
        TaskCompletionSource<object?> sending = Server.Hold<IExpectedDeliverableService>(service => service.RemoveAsync(default!, default));
        IRenderedComponent<TaskPane> pane = OpenPane(Bare(HERO_ITEM with { State = ExpectedState.SentBack, Rights = new ExpectedRights { CanChange = true }, DeliverableId = 21 }, NOTES_ITEM) with { Review = ReviewOf(SentBack(HUDA)) });

        await pane.Find($"#expected-actions-{HERO}-button").ClickAsync();
        await pane.WaitForElement($"#remove-expected-{HERO}").ClickAsync();

        await pane.WaitForAssertionAsync(() => Assert.Equal(["Release notes"], pane.FindAll("#expected-list .expected-name").Select(name => name.TextContent.Trim())));
        sending.SetResult(null);
    }

    [Fact]
    public void A_request_about_nothing_that_is_needed_is_not_edited() =>
        Assert.Empty(OpenPane(Dismissed(SentBack(HUDA))).FindAll("#change-review-open"));

    [Fact]
    public async Task Cancelling_the_request_moves_the_focus_to_who_cancelled_it()
    {
        Server.Answer<IReviewService>(service => service.CancelRequestAsync(default, default));
        IRenderedComponent<TaskPane> pane = OpenPane(Reviewed);
        await pane.Find("#cancel-review").ClickAsync();
        Answer(Reviewed with { Review = Reviewed.Review!.Cancelled(OMAR) });

        await pane.Find("#cancel-review-confirm").ClickAsync();

        Assert.Equal("review-cancelled-by", _elements.FocusedIfLost[^1]);
        Assert.Equal("-1", pane.Find("#task-expected #review-cancelled-by").GetAttribute("tabindex"));
    }

    [Fact]
    public void A_Deliverable_that_waits_may_fill_an_item_of_no_kind_that_somebody_approves()
    {
        IRenderedComponent<TaskPane> pane = OpenPane(Bare(VIDEO_ITEM, NOTES_ITEM) with { Review = ReviewOf(Asked(21, "Draft")) });

        Assert.NotEmpty(pane.FindAll($"#hand-over-expected-{VIDEO}-deliverable-21"));
        Assert.Empty(pane.FindAll($"#hand-over-expected-{NOTES}-deliverable-21"));
    }

    /// <summary>The Hero layout as <paramref name="reviewer" /> sent it back.</summary>
    private static DeliverableView SentBack(PersonSummary reviewer) => Asked(21, "Hero layout") with
    {
        Outcome = ReviewOutcome.ChangesRequested,
        IsPending = false,
        Reviewers = [new ReviewerView(reviewer, Verdict.RequestChanges)],
        WaitingOn = [],
        CanResubmit = true,
        Rounds = [Round(new VerdictView(reviewer, Verdict.RequestChanges, "Too small", ASKED_AT))],
    };

    /// <summary>A task of <paramref name="reviewer" /> on which they had sent the Hero layout back, with <paramref name="rights" /> on it, and the Teaser is missing.</summary>
    private static TaskDetail SentBackTo(PersonSummary reviewer, ExpectedRights rights) =>
        Bare(HERO_ITEM with { State = ExpectedState.SentBack, Rights = rights, DeliverableId = 21, Approver = ExpectedApproverView.From(reviewer), ApproverNow = null }, VIDEO_ITEM) with { Assignee = reviewer, Review = ReviewOf(SentBack(reviewer)) };

    /// <summary>A task on which the Hero layout, reviewed as <paramref name="deliverable" />, is Not needed beside <paramref name="others" />.</summary>
    private static TaskDetail Dismissed(DeliverableView deliverable, params ExpectedDeliverableView[] others) =>
        Bare([HERO_ITEM with { State = ExpectedState.NotNeeded, Rights = new ExpectedRights { CanPutBack = true }, DeliverableId = 21, NotNeededReason = "Gone" }, .. others]) with { Review = ReviewOf(deliverable) with { CanChange = true } };

    private static WorkReviewView ReviewOf(params DeliverableView[] deliverables) => WorkReviewView.Empty.With(deliverables);

    private static ReviewRoundView Round(params VerdictView[] verdicts) => new(1, OMAR, ASKED_AT, verdicts);

    /// <summary>A Deliverable that waits for Huda.</summary>
    private static DeliverableView Asked(long id, string name) => new(id, name, false, ApprovalRule.All, ReviewOutcome.Pending, false, 0, 1, [new ReviewerView(HUDA)], [HUDA], [Round()], IsPending: true);

    private static PullRequestView Pull(PullRequestState state) => new("https://github.com/northwind/store/pull/512", "northwind/store", 512, "New banner", state, false, "omar-dev", ASKED_AT, null, "banner", "main", new PullRequestSize(148, 32, 6), false, false, true, [], ReviewDecision.ReviewRequired, [], ASKED_AT);

    private static TaskDetail Bare(params ExpectedDeliverableView[] items) => DefaultServerAnswers.BARE_TASK_DETAIL with { CanEdit = true, Status = WorkStatus.InProgress, Expected = new ExpectedDeliverablesView(items, CanAdd: false) };

    private void Offer(ReviewRequestOptions options) => Server.Answer<IReviewService, ReviewRequestOptions>(service => service.GetRequestOptionsAsync(0, default), options);

    private void Answer(TaskDetail detail) => Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), detail);

    private IRenderedComponent<TaskPane> OpenPane(TaskDetail detail, PersonSummary? reader = null)
    {
        Answer(detail);
        PersonSummary me = reader ?? OMAR;
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters
            .Add(component => component.TaskId, TASK)
            .AddCascadingValue(new SignedInPerson(me.Id, me.Name, IsWorkspaceAdmin: false, HasLetterShortcuts: false)));
        pane.WaitForElement(".task-properties");
        return WaitUntilEditable(pane);
    }

    /// <summary><paramref name="text" /> without the marks that keep a typed name's direction to itself, and with single spaces.</summary>
    private static string Plain(string text) => string.Join(' ', text.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
