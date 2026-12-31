using Bunit;
using Hasana.Application.Decisions;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Forms;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Localisation;
using Hasana.Server.Client.Shortcuts;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Tests;

/// <summary>How the form that asks for an approval follows its deliverables, and a review someone else requests while it is open.</summary>
public sealed class RequestApprovalFormTests : LocalisedContextBase
{
    private const long TASK = DefaultServerAnswers.SETUP_TASK;

    private static readonly OfferedReviewType ART_CHECK = new(8, ReviewKind.WorkReview, "Art check", null, 2, null, new DateOnly(2026, 12, 18), ApprovalRule.AnyOne, null, false, false);

    private static readonly DeliverableKindView LINK_KIND = new(32, 5, "Brand", string.Empty, DeliverableCarries.Link, string.Empty, DeliverableIcon.Link, IsOffered: true, IsBuiltIn: true);

    private static TaskDetail Reviewed => DefaultServerAnswers.SETUP_TASK_DETAIL with
    {
        CanEdit = true,
        Review = new WorkReviewView(ReviewOutcome.Approved, false,
        [
            new DeliverableView(5, string.Empty, false, ApprovalRule.All, ReviewOutcome.Approved, false, 1, 1, [new ReviewerView(DefaultServerAnswers.OMAR)], [],
                [new ReviewRoundView(1, DefaultServerAnswers.SARA, DateTimeOffset.UnixEpoch, [])]),
        ]),
    };

    private readonly StubBrowserElements _elements = new();
    private readonly StubChangeFeed _changes = new();

    private IReadOnlyList<RequestApprovalForm> Requested => Server.Sent<IReviewService, RequestApprovalForm>(service => service.RequestApprovalAsync(default!, default));

    public RequestApprovalFormTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton<IChangeFeed>(_changes);
    }

    [Theory]
    [InlineData("en", "Keep at least one deliverable that is not optional.")]
    [InlineData("ar", "أبقِ مُخرَجًا واحدًا على الأقل غير اختياري.")]
    public void A_request_whose_deliverables_are_all_optional_says_so_beside_the_toggles(string code, string message)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = OpenWithTwo();
        pane.Find("#review-optional-0").Change(true);
        Assert.Empty(pane.FindAll("#review-optional-refusal"));
        pane.Find("#review-optional-1").Change(true);
        pane.Find("#request-approval-form").Submit();

        Assert.Equal(message, pane.Find("#deliverable-fields-1 > #review-optional-refusal").TextContent);
        Assert.Empty(Requested);

        pane.Find("#review-optional-0").Change(false);
        Assert.Empty(pane.FindAll("#review-optional-refusal"));
        pane.Find("#request-approval-form").Submit();
        Assert.Equal([false, true], Assert.Single(Requested).Deliverables.Select(part => part.IsOptional));
    }

    [Fact]
    public void The_deliverable_left_alone_becomes_required_and_takes_the_focus()
    {
        IRenderedComponent<TaskPane> pane = OpenWithTwo();
        pane.Find("#review-optional-1").Change(true);

        pane.Find("#remove-deliverable-0").Click();

        Assert.Equal("poster", pane.Find("#deliverable-fields-0 > .asked-part-band").TextContent.Trim());
        Assert.Equal("deliverable-fields-0", _elements.Focused[^1]);
        Assert.Equal("poster", pane.Find("#review-name-0").GetAttribute("value"));
        Assert.Empty(pane.FindAll("#review-optional-0, #remove-deliverable-0, #deliverables-hint"));
        pane.Find("#request-approval-form").Submit();
        Assert.False(Assert.Single(Assert.Single(Requested).Deliverables).IsOptional);
    }

    [Theory]
    [InlineData("en", "Deliverable 1", "Deliverable name (optional)")]
    [InlineData("ar", "المُخرَج 1", "اسم المُخرَج (اختياري)")]
    public void A_deliverable_keeps_its_card_and_words_as_a_second_comes_and_goes(string code, string place, string name)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = Open();
        AssertAlone(place);
        pane.Find("#review-name-0").Change("video");

        pane.Find("#add-deliverable").Click();
        Assert.Equal("video", pane.Find("#deliverable-fields-0-title").TextContent);
        Assert.Equal("video", pane.Find("#review-name-0").GetAttribute("value"));
        Assert.Equal(name, pane.Find("label[for=review-name-0]").TextContent);
        Assert.NotEmpty(pane.FindAll("#remove-deliverable-0"));
        Assert.NotEmpty(pane.FindAll("#review-optional-0"));

        pane.Find("#remove-deliverable-1").Click();
        AssertAlone("video");
        Assert.Equal("video", pane.Find("#review-name-0").GetAttribute("value"));
        AssertFitsAPhone(pane);

        void AssertAlone(string title)
        {
            Assert.Equal(title, pane.Find("#deliverable-fields-0 > .asked-part-band > h4").TextContent);
            Assert.Equal("deliverable-fields-0-title", pane.Find("#deliverable-fields-0").GetAttribute("aria-labelledby"));
            Assert.Equal(name, pane.Find("label[for=review-name-0]").TextContent);
            Assert.Empty(pane.FindAll("#remove-deliverable-0, #review-optional-0"));
        }
    }

    [Theory]
    [InlineData("en", "Link", "Deliverable 2", "Deliverable name (optional)", "Remove Link 2")]
    [InlineData("ar", "رابط", "المُخرَج 2", "اسم المُخرَج (اختياري)", "إزالة رابط 2")]
    public async Task Deliverables_of_one_kind_without_a_name_are_numbered_and_sent(string code, string link, string second, string name, string remove)
    {
        UseLanguage(code);
        OfferLinks();
        IRenderedComponent<TaskPane> pane = Open();
        await pane.Find("#review-kind-0").ChangeAsync("1");
        Assert.Equal([link], TitlesOf(pane));

        await pane.Find("#add-deliverable").ClickAsync();
        Assert.Equal([link, second], TitlesOf(pane));
        await pane.Find("#review-kind-1").ChangeAsync("1");
        await pane.Find("#add-deliverable").ClickAsync();
        await pane.Find("#review-kind-2").ChangeAsync("1");

        Assert.Equal([link, $"{link} 2", $"{link} 3"], TitlesOf(pane));
        Assert.Equal([name, name, name], pane.FindAll("label[for^=review-name-]").Select(label => label.TextContent));
        Assert.Equal(remove, pane.Find("#remove-deliverable-1").GetAttribute("aria-label")!.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty));
        AssertFitsAPhone(pane);
        await pane.Find("#remove-deliverable-1").ClickAsync();
        Assert.Equal([link, $"{link} 2"], TitlesOf(pane));

        foreach (int index in new[] { 0, 1 })
        {
            await pane.Find($"#review-link-{index}").ChangeAsync($"https://drive.example/{index}");
            pane.Pick($"review-reviewers-{index}", 1);
        }

        await pane.Find("#request-approval-form").SubmitAsync();
        Assert.Equal([string.Empty, string.Empty], Assert.Single(Requested).Deliverables.Select(part => part.Name));
    }

    [Fact]
    public async Task A_changed_request_is_numbered_as_the_review_it_makes()
    {
        UseLanguage("en");
        OfferLinks();
        DeliverableView link = Reviewed.Review!.Deliverables[0] with { Kind = DeliverableKindSummary.From(LINK_KIND), Outcome = ReviewOutcome.Pending, IsPending = true };
        Answer(Reviewed with { Status = WorkStatus.InReview, Review = Reviewed.Review with { Outcome = ReviewOutcome.Pending, CanChange = true, Deliverables = [link, link with { Id = 6 }] } });
        IRenderedComponent<TaskPane> pane = Show();
        Assert.Equal(["Link", "Link 2"], pane.FindAll(".deliverable-head > h4").Select(title => title.TextContent));

        await pane.Find("#change-review-open").ClickAsync();
        Assert.Equal(["Link", "Link 2"], TitlesOf(pane));

        await pane.Find("#remove-deliverable-0").ClickAsync();
        Assert.Equal(["Link"], TitlesOf(pane));
    }

    [Fact]
    public void One_deliverable_is_sent_without_a_name()
    {
        IRenderedComponent<TaskPane> pane = Open();
        pane.Pick("review-reviewers-0", 1);

        pane.Find("#request-approval-form").Submit();

        Assert.Empty(Assert.Single(Assert.Single(Requested).Deliverables).Name);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_deliverable_asked_with_a_Review_type_is_on_a_card_named_after_it(string code)
    {
        UseLanguage(code);
        OfferTypes(ART_CHECK);
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find("#ask-type-8").Click();

        Assert.Equal("Art check", pane.Find("#deliverable-fields-0 > .asked-part-band").TextContent.Trim());
        Assert.Empty(pane.FindAll("#review-name-0, #remove-deliverable-0, #review-optional-0, #add-deliverable"));
        AssertFitsAPhone(pane);
    }

    [Fact]
    public void Removing_the_last_deliverable_of_several_moves_focus_to_the_Add_button()
    {
        IRenderedComponent<TaskPane> pane = OpenWithTwo();

        pane.Find("#remove-deliverable-1").Click();

        Assert.Equal("add-deliverable", _elements.Focused[^1]);
    }

    [Theory]
    [InlineData("en", "A review was already requested")]
    [InlineData("ar", "سبق أن طُلبت مراجعة")]
    public async Task An_open_approval_request_keeps_its_words_but_cannot_be_sent_once_a_review_was_requested(string code, string notice)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = Open();
        pane.Find("#review-note").Change("Look at the colours");
        Assert.Empty(pane.FindAll("#request-taken"));

        Answer(Reviewed);
        await pane.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Task, TASK)));

        pane.WaitForAssertion(() => Assert.StartsWith(notice, pane.Find("#request-taken").TextContent, StringComparison.Ordinal));
        Assert.Equal("Look at the colours", pane.Find("#review-note").GetAttribute("value"));
        Assert.True(pane.Find("#request-approval-submit").HasAttribute("disabled"));
        pane.Find("#request-approval-form").Submit();
        Assert.Empty(Requested);

        pane.Find("#review-kind-DecisionRequest").Change(true);
        Assert.Empty(pane.FindAll("#request-taken"));
        Assert.False(pane.Find("#request-approval-submit").HasAttribute("disabled"));
        AssertFitsAPhone(pane);
    }

    [Theory]
    [InlineData("en", "Request approval", "Ask for a decision")]
    [InlineData("ar", "طلب الموافقة", "طلب قرار")]
    public void The_button_asks_for_a_decision_once_the_task_has_a_review(string code, string approval, string decision)
    {
        UseLanguage(code);
        Assert.Equal(approval, Show().Find("#request-approval-open").TextContent.Trim());
        Answer(Reviewed);

        IRenderedComponent<TaskPane> pane = Show();

        Assert.Equal(decision, pane.Find("#request-approval-open").TextContent.Trim());
        pane.Find("#request-approval-open").Click();
        Assert.Equal(decision, pane.Find("#request-approval").GetAttribute("aria-label"));
        Assert.NotEmpty(pane.FindAll("#decision-question"));
        Assert.Empty(pane.FindAll("#request-taken"));
    }

    [Fact]
    public void The_menu_of_a_task_whose_review_waits_for_the_person_asks_for_a_decision()
    {
        UseLanguage("en");
        Answer(Reviewed with { Status = WorkStatus.InReview, Review = Reviewed.Review! with { Deliverables = [Reviewed.Review.Deliverables[0] with { CanAnswer = true, IsPending = true }] } });
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find($"#{MoreActionsMenu.ButtonIdOf(TaskPane.MENU_ID)}").Click();

        Assert.Equal("Ask for a decision", pane.Find("#request-approval-open").TextContent.Trim());
    }

    [Theory]
    [InlineData("en", "Request approval", "Ask for a decision")]
    [InlineData("ar", "طلب الموافقة", "طلب قرار")]
    public void The_button_form_menu_and_palette_ask_for_an_approval_while_a_Review_type_is_left(string code, string approval, string decision)
    {
        UseLanguage(code);
        TaskDetail waiting = Reviewed with { Status = WorkStatus.InReview, Review = Reviewed.Review! with { Deliverables = [Reviewed.Review.Deliverables[0] with { CanAnswer = true, IsPending = true }] } };
        TaskAction action = TaskAction.ALL.Single(own => own.ControlId == InlineForm<object>.OpenIdOf(RequestApproval.ID));
        OfferTypes(ART_CHECK);

        foreach ((bool isLeft, string words) in new[] { (true, approval), (false, decision) })
        {
            Answer(Reviewed with { HasReviewTypeLeft = isLeft });
            IRenderedComponent<TaskPane> pane = Open();
            Assert.Equal(words, pane.Find("#request-approval-open").TextContent.Trim());
            Assert.Equal(words, pane.Find("#request-approval").GetAttribute("aria-label"));

            Answer(waiting with { HasReviewTypeLeft = isLeft });
            IRenderedComponent<TaskPane> menu = Show();
            menu.Find($"#{MoreActionsMenu.ButtonIdOf(TaskPane.MENU_ID)}").Click();
            Assert.Equal(words, menu.Find("#request-approval-open").TextContent.Trim());

            TaskStanding standing = new(Reviewed with { HasReviewTypeLeft = isLeft }, AssigneeCandidates.NONE, null);
            Assert.Equal(words, Services.GetRequiredService<IStringLocalizer<Strings>>()[action.NameKeyOf(standing)]);
        }
    }

    [Fact]
    public void Several_deliverables_offer_no_Review_type()
    {
        OfferTypes(ART_CHECK, ART_CHECK with { Id = 9, Name = "Sound check" });

        IRenderedComponent<TaskPane> pane = OpenWithTwo();

        Assert.NotEmpty(pane.FindAll("#ask-type-8"));
        Assert.Empty(pane.FindAll("select[id^=review-type-]"));
        pane.Find("#request-approval-form").Submit();
        Assert.All(Assert.Single(Requested).Deliverables, part => Assert.Null(part.TypeId));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public async Task A_taken_approval_with_a_note_stays_within_reach_and_opens_again_once_a_decision_was_sent(string code)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = Open();
        pane.Find("#review-note").Change("Look at the colours");
        Answer(Reviewed);
        await pane.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Task, TASK)));
        pane.WaitForElement("#request-taken");

        pane.Find("#review-kind-DecisionRequest").Change(true);
        pane.Find("#review-kind-WorkReview").Change(true);
        Assert.Equal("Look at the colours", pane.Find("#review-note").GetAttribute("value"));
        Assert.True(pane.Find("#request-approval-submit").HasAttribute("disabled"));

        pane.Find("#review-kind-DecisionRequest").Change(true);
        pane.Find("#decision-question").Change("Which colours?");
        pane.Pick("decision-decider", 0);
        pane.Find("#request-approval-form").Submit();

        pane.WaitForAssertion(() => Assert.Equal("Look at the colours", pane.Find("#review-note").GetAttribute("value")));
        Assert.Equal("Which colours?", Assert.Single(Server.Sent<IDecisionRequestService, DecisionRequestForm>(service => service.AskAsync(default!, default))).Question);
        pane.WaitForAssertion(() => Assert.Equal("review-note", _elements.Focused[^1]));
        Assert.NotEmpty(pane.FindAll("#request-taken"));
        pane.Find("#review-kind-DecisionRequest").Change(true);
        Assert.True(string.IsNullOrEmpty(pane.Find("#decision-question").GetAttribute("value")));
        Assert.Empty(Requested);
    }

    [Fact]
    public async Task A_sent_request_does_not_come_back_when_a_Review_type_is_pressed_while_it_is_sent()
    {
        OfferTypes(ART_CHECK);
        TaskCompletionSource<object?> sending = Server.Hold<IDecisionRequestService>(service => service.AskAsync(default!, default));
        IRenderedComponent<TaskPane> pane = Open();
        pane.Find("#review-kind-DecisionRequest").Change(true);
        pane.Find("#decision-question").Change("Which colours?");
        pane.Pick("decision-decider", 0);
        pane.Find("#request-approval-form").Submit();

        pane.Find("#ask-type-8").Click();
        await pane.InvokeAsync(() => sending.SetResult(null));

        pane.WaitForAssertion(() => Assert.Empty(pane.FindAll("#request-approval-form")));
        pane.Find("#request-approval-open").Click();
        pane.Find("#review-kind-DecisionRequest").Change(true);
        Assert.True(string.IsNullOrEmpty(pane.Find("#decision-question").GetAttribute("value")));
    }

    [Fact]
    public async Task A_taken_approval_nothing_was_typed_in_goes_once_another_kind_is_picked()
    {
        IRenderedComponent<TaskPane> pane = Open();
        Answer(Reviewed);
        await pane.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Task, TASK)));
        pane.WaitForElement("#request-taken");

        pane.Find("#review-kind-DecisionRequest").Change(true);

        Assert.Empty(pane.FindAll("#review-kind-WorkReview"));
    }

    [Theory]
    [InlineData("en", "Pick today or a later day.")]
    [InlineData("ar", "اختر اليوم أو يومًا بعده.")]
    public async Task A_past_date_is_refused_beside_the_review_and_the_question(string code, string refused)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = Open();
        pane.Pick("review-reviewers-0", 0);
        await pane.PickDateAsync("review-due-0", new DateOnly(2020, 1, 6));
        Assert.Equal(refused, pane.Find("#review-due-0-refusal").TextContent);
        pane.Find("#request-approval-form").Submit();
        Assert.Empty(Requested);

        await pane.PickDateAsync("review-due-0", new DateOnly(2050, 1, 6));
        Assert.Empty(pane.FindAll("#review-due-0-refusal"));

        pane.Find("#review-kind-DecisionRequest").Change(true);
        await pane.PickDateAsync("decision-answer-by", new DateOnly(2020, 1, 6));
        Assert.Equal(refused, pane.Find("#decision-answer-by-refusal").TextContent);
    }

    private static IEnumerable<string> TitlesOf(IRenderedComponent<TaskPane> pane) => pane.FindAll(".asked-part-band > h4").Select(title => title.TextContent);

    private void OfferLinks() => Server.Answer<IReviewService, ReviewRequestOptions>(service => service.GetRequestOptionsAsync(0, default),
        new ReviewRequestOptions([DefaultServerAnswers.OMAR, DefaultServerAnswers.SARA], [], [], [], [LINK_KIND]));

    private void OfferTypes(params OfferedReviewType[] types) => Server.Answer<IReviewService, ReviewRequestOptions>(service => service.GetRequestOptionsAsync(0, default),
        new ReviewRequestOptions([DefaultServerAnswers.OMAR, DefaultServerAnswers.SARA], [], [], types, []));

    private void Answer(TaskDetail detail) => Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), detail);

    private IRenderedComponent<TaskPane> Show() => Render<TaskPane>(parameters => parameters.Add(pane => pane.TaskId, TASK));

    private IRenderedComponent<TaskPane> Open()
    {
        IRenderedComponent<TaskPane> pane = Show();
        pane.Find("#request-approval-open").Click();
        return pane;
    }

    /// <summary>The form open on two named deliverables, each with a reviewer.</summary>
    private IRenderedComponent<TaskPane> OpenWithTwo()
    {
        IRenderedComponent<TaskPane> pane = Open();
        pane.Find("#add-deliverable").Click();
        foreach ((int index, string name) in new[] { "video", "poster" }.Index())
        {
            pane.Find($"#review-name-{index}").Change(name);
            pane.Pick($"review-reviewers-{index}", 1);
        }

        return pane;
    }
}
