using Bunit;
using Hasana.Application.Decisions;
using Hasana.Application.MyWork;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>What a task says of reviewers and deciders who can no longer answer, who stand in for others, or who may not read it yet.</summary>
public sealed class ReviewersWhoCannotReviewScreenTests : LocalisedContextBase
{
    private const long TASK = 21;
    private const long DELIVERABLE = 5;
    private const long DECISION = 7;

    private static readonly DateTimeOffset ASKED = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly PersonSummary MONA = new(8, "Mona Al-Saud", "mona@alnoor.example");
    private static readonly PersonSummary OMAR = DefaultServerAnswers.OMAR;
    private static readonly PersonSummary SARA = DefaultServerAnswers.SARA;

    private static DecisionRequestView Open =>
        new(DECISION, 3, true, true, true, false, [new(1, MONA, SARA, "Which vendor do we book?", string.Empty, new(new DateOnly(2026, 12, 3), 2), [], ASKED, null, string.Empty)]);

    private static WorkReviewView Stalled => ReviewOf(Deliverable(ReviewOutcome.Pending) with
    {
        IsStalled = true,
        Reviewers = [new ReviewerView(OMAR, IsRequired: true) { StandsInFor = [MONA] }, new ReviewerView(SARA) { IsDeactivated = true }],
        WaitingOn = [OMAR],
    });

    public ReviewersWhoCannotReviewScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
    }

    [Theory]
    [InlineData("en", "Deactivated", "Stands in for Mona Al-Saud", "This cannot go on until you ask somebody else.", "Waiting for Mona Al-Saud to ask somebody else.")]
    [InlineData("ar", "معطَّل", "ينوب عن Mona Al-Saud", "لا يمكن المتابعة حتى تطلب من شخص آخر.", "بانتظار أن يطلب Mona Al-Saud من شخص آخر.")]
    public void A_review_that_needs_a_deactivated_person_marks_them_and_says_whose_move_it_is(string code, string deactivated, string standsIn, string move, string waiting)
    {
        UseLanguage(code);
        Reviewed(Stalled with { CanChange = true });
        IRenderedComponent<TaskPane> pane = Show();

        Assert.Contains(deactivated, pane.Find($"#reviewer-{DELIVERABLE}-{SARA.Id}").TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain(deactivated, pane.Find($"#reviewer-{DELIVERABLE}-{OMAR.Id}").TextContent, StringComparison.Ordinal);
        Assert.Contains(standsIn, pane.Find($"#reviewer-{DELIVERABLE}-{OMAR.Id}").TextContent, StringComparison.Ordinal);
        Assert.Single(pane.FindComponents<VerdictBadge>());
        Assert.Equal(move, pane.Find($"#deliverable-stalled-{DELIVERABLE}").TextContent.Trim());
        AssertFitsAPhone(pane);

        Reviewed(Stalled);
        Assert.Equal(waiting, Show().Find($"#deliverable-stalled-{DELIVERABLE}").TextContent.Trim());
    }

    [Theory]
    [InlineData("en", "Waiting for somebody else to be asked.")]
    [InlineData("ar", "بانتظار أن يُطلب من شخص آخر.")]
    public void A_stall_names_no_deactivated_Author_as_the_one_to_ask(string code, string words)
    {
        UseLanguage(code);
        Reviewed(ReviewOf(Stalled.Deliverables[0] with { IsAuthorDeactivated = true }));
        Assert.Equal(words, Show().Find($"#deliverable-stalled-{DELIVERABLE}").TextContent.Trim());

        Decided(Open with { IsStalled = true, IsAuthorDeactivated = true });
        Assert.Equal(words, Show().Find($"#decision-stalled-{DECISION}").TextContent.Trim());
    }

    [Theory]
    [InlineData("en", "Waiting for Mona Al-Saud to ask somebody else.", "Waiting for one of the leads (Mona Al-Saud, Omar Salem) to ask somebody else.")]
    [InlineData("ar", "بانتظار أن يطلب Mona Al-Saud من شخص آخر.", "بانتظار أن يطلب أحد القادة (Mona Al-Saud، Omar Salem) من شخص آخر.")]
    public void A_stall_whose_Author_is_deactivated_names_the_leads_who_have_the_move(string code, string one, string several)
    {
        UseLanguage(code);
        DeliverableView stalled = Stalled.Deliverables[0] with { IsAuthorDeactivated = true, StallLeads = [MONA] };
        Reviewed(ReviewOf(stalled) with { CanChange = true });
        IRenderedComponent<TaskPane> pane = Show();
        Assert.Equal(one, pane.Find($"#deliverable-stalled-{DELIVERABLE}").TextContent.Trim());
        AssertFitsAPhone(pane);

        Decided(Open with { IsStalled = true, IsAuthorDeactivated = true, CanChange = true, StallLeads = [MONA, OMAR] });
        Assert.Equal(several, Show().Find($"#decision-stalled-{DECISION}").TextContent.Trim());
    }

    [Fact]
    public void A_stall_whose_Author_is_deactivated_is_the_move_of_the_leads_alone_while_there_are_any()
    {
        TaskDetail task = DefaultServerAnswers.SETUP_TASK_DETAIL with { Status = WorkStatus.InReview, Assignee = SARA, Review = Of([OMAR]) };
        Assert.Equal((true, false), (task.IsMoveOf(OMAR.Id), task.IsMoveOf(SARA.Id)));
        Assert.True((task with { Review = Of([]) }).IsMoveOf(SARA.Id));

        TaskDetail deciding = task with { Review = null, Status = WorkStatus.AwaitingDecision, DecisionRequests = [Open with { IsStalled = true, IsAuthorDeactivated = true, CanChange = true, StallLeads = [OMAR] }] };
        Assert.Equal((true, false), (deciding.IsMoveOf(OMAR.Id), deciding.IsMoveOf(SARA.Id)));

        WorkReviewView Of(IReadOnlyList<PersonSummary> askers) => ReviewOf(Stalled.Deliverables[0] with { IsAuthorDeactivated = true, StallLeads = askers }) with { CanChange = true };
    }

    [Fact]
    public void Changing_what_is_stalled_stands_out_only_for_those_who_have_the_move()
    {
        UseLanguage("en");
        Offer(new ReviewRequestOptions([OMAR], [], [], [], []));
        Assert.Equal((true, true), (IsReviewOutstanding(DefaultServerAnswers.ADMIN.Id), IsDecisionOutstanding(DefaultServerAnswers.ADMIN.Id)));
        Assert.Equal((false, false), (IsReviewOutstanding(OMAR.Id), IsDecisionOutstanding(OMAR.Id)));

        bool IsReviewOutstanding(long leadId)
        {
            Reviewed(ReviewOf(Stalled.Deliverables[0] with { IsAuthorDeactivated = true, StallLeads = [OMAR with { Id = leadId }] }) with { CanChange = true });
            return ShowToAdmin().Find("#change-review-open").ClassList.Contains("btn-primary");
        }

        bool IsDecisionOutstanding(long leadId)
        {
            Decided(Open with { IsStalled = true, IsAuthorDeactivated = true, CanChange = true, StallLeads = [OMAR with { Id = leadId }] });
            return ShowToAdmin().Find($"#change-decision-{DECISION}-open").ClassList.Contains("btn-primary");
        }

        IRenderedComponent<TaskPane> ShowToAdmin() => RenderSignedIn<TaskPane>(DefaultServerAnswers.ADMIN, parameters => parameters.Add(pane => pane.TaskId, TASK));
    }

    [Fact]
    public void A_stall_somebody_else_takes_over_settles_no_decision_the_person_owes()
    {
        TaskDetail stalled = DefaultServerAnswers.SETUP_TASK_DETAIL with { DecisionRequests = [Open with { IsStalled = true, CanChange = true }] };
        TaskDetail owed = stalled with { DecisionRequests = [Open with { CanAnswer = true }] };
        TaskDetail settled = stalled with { DecisionRequests = [Open] };

        Assert.Empty(RowChange.From(new MadeChange<TaskDetail>(stalled, settled, Task.CompletedTask)).Settled);
        Assert.Equal([OwedKind.Decision], RowChange.From(new MadeChange<TaskDetail>(owed, settled, Task.CompletedTask)).Settled);
    }

    [Fact]
    public void A_lead_who_asks_somebody_else_or_cancels_settles_the_stalled_ask_on_their_own_row()
    {
        DeliverableView left = Stalled.Deliverables[0] with { IsAuthorDeactivated = true, StallLeads = [OMAR] };
        TaskDetail stalled = DefaultServerAnswers.SETUP_TASK_DETAIL with { Review = ReviewOf(left) with { CanChange = true } };
        TaskDetail deciding = stalled with { Review = null, DecisionRequests = [Open with { IsStalled = true, IsAuthorDeactivated = true, StallLeads = [OMAR] }] };

        Assert.Equal([OwedKind.StalledAsk], SettledBy(stalled, stalled with { Review = ReviewOf(left with { IsStalled = false }) }));
        Assert.Equal([OwedKind.StalledAsk], SettledBy(stalled, stalled with { Review = stalled.Review!.Cancelled(OMAR) }));
        Assert.Equal([OwedKind.StalledAsk], SettledBy(deciding, deciding with { DecisionRequests = [Open] }));
        Assert.Empty(SettledBy(stalled with { DecisionRequests = deciding.DecisionRequests }, deciding));

        static IReadOnlyList<OwedKind> SettledBy(TaskDetail before, TaskDetail after) => RowChange.From(new MadeChange<TaskDetail>(before, after, Task.CompletedTask)).Settled;
    }

    [Theory]
    [InlineData("en", "Not asked again, can no longer review: \u2068Sara Nasser\u2069", "Required, but can no longer review: \u2068Mona Al-Saud\u2069", "Earlier approvals still count")]
    [InlineData("ar", "لن يُطلب منهم مجددًا، إذ لم يعد بإمكانهم المراجعة: \u2068Sara Nasser\u2069", "مراجعون إلزاميون لم يعد بإمكانهم المراجعة: \u2068Mona Al-Saud\u2069", "تبقى الموافقات السابقة محسوبة")]
    public void Asking_again_names_who_is_left_out_and_asks_only_the_others(string code, string leftOut, string unable, string approvals)
    {
        UseLanguage(code);
        OfferedReviewType type = new(8, ReviewKind.WorkReview, "Art check", null, OMAR.Id, null, new DateOnly(2026, 12, 18), ApprovalRule.All, null, false, false);
        Offer(new ReviewRequestOptions([OMAR], [], [], [type], []) { UnableRequired = [MONA] });
        WorkReviewView sentBack = ReviewOf(Deliverable(ReviewOutcome.ChangesRequested) with
        {
            TypeId = type.Id,
            Rule = ApprovalRule.AtLeast,
            ApprovalsAsked = 2,
            CanResubmit = true,
            Reviewers = [new ReviewerView(OMAR), new ReviewerView(SARA, Verdict.Approve) { IsDeactivated = true }],
            LeftOut = [SARA],
            UnableRequired = [MONA],
        }) with
        { ShouldCountEarlierApprovals = true };
        Reviewed(sentBack);
        IRenderedComponent<TaskPane> pane = Show();

        Assert.Empty(pane.FindAll("#review-unable-required"));
        Assert.Equal([approvals, unable, leftOut], pane.FindAll($"#ask-again-{DELIVERABLE} .field-hint").Select(hint => hint.TextContent.Trim()));
        AssertFitsAPhone(pane);

        IRenderedComponent<RequestApproval> ask = Render<RequestApproval>(parameters => parameters.AddTask(DefaultServerAnswers.SETUP_TASK_DETAIL with { CanEdit = true, Review = sentBack }));
        ask.Find($"#ask-type-{type.Id}").Click();
        Assert.Equal((approvals, leftOut, unable), (ask.Find("#next-round-typed-approvals").TextContent, ask.Find("#next-round-typed-left-out").TextContent, ask.Find("#review-unable-0").TextContent.Trim()));
        Assert.Empty(ask.FindAll("#next-round-typed-unable"));
        ask.Find("#request-approval-form").Submit();
        DeliverableForm sent = Assert.Single(Assert.Single(Server.Sent<IReviewService, RequestApprovalForm>(service => service.RequestApprovalAsync(default!, default))).Deliverables);
        Assert.Equal([OMAR.Id], sent.ReviewerIds);
        Assert.Equal(1, sent.ApprovalsAsked);
    }

    [Fact]
    public void An_Author_who_can_no_longer_review_is_not_named_as_missing_on_their_own_submission()
    {
        UseLanguage("en");
        Offer(new ReviewRequestOptions([OMAR], [], [], [], []) { UnableRequired = [MONA] });
        Reviewed(ReviewOf(Deliverable(ReviewOutcome.Pending)) with { CanChange = true });
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find("#change-review-open").Click();

        Assert.Empty(pane.FindAll("#review-unable-0"));
        Assert.Equal([MONA], new ReviewRequestOptions([], [], [], [], []) { UnableRequired = [MONA] }.UnableOn(DELIVERABLE, [SARA.Id]));
    }

    [Fact]
    public void The_task_waits_for_whoever_can_ask_somebody_in_place_of_a_deactivated_reviewer()
    {
        TaskDetail task = DefaultServerAnswers.SETUP_TASK_DETAIL with { Status = WorkStatus.InReview, Review = Stalled };

        Assert.False(task.IsReviewAwaited(SARA.Id));
        Assert.True((task with { Review = Stalled with { CanChange = true } }).IsReviewAwaited(MONA.Id));
    }

    [Theory]
    [InlineData("en", "Deactivated: \u2068Sara Nasser\u2069. Ask somebody else.")]
    [InlineData("ar", "حسابات معطَّلة: \u2068Sara Nasser\u2069. اطلب من شخص آخر.")]
    public void Editing_a_stalled_request_leaves_the_deactivated_person_out_and_a_refusal_names_who_it_is_for(string code, string refusal)
    {
        UseLanguage(code);
        Reviewed(Stalled with { CanChange = true });
        TaskCompletionSource<object?> changing = Server.Hold<IReviewService>(service => service.ChangeRequestAsync(default!, default));
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find("#change-review-open").Click();
        pane.Find("#change-review-form").Submit();

        Assert.Equal([OMAR.Id], Assert.Single(Assert.Single(Server.Sent<IReviewService, RequestApprovalForm>(service => service.ChangeRequestAsync(default!, default))).Deliverables).ReviewerIds);
        changing.SetException(new PeopleRefusedException(new PeopleRefusal(Refusal.AskedPersonDeactivated, [SARA.Name])));
        pane.WaitForAssertion(() => Assert.Contains(refusal, pane.Find("#task-review").TextContent, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("en", "Required, but can no longer review: \u2068Mona Al-Saud\u2069")]
    [InlineData("ar", "مراجعون إلزاميون لم يعد بإمكانهم المراجعة: \u2068Mona Al-Saud\u2069")]
    public void A_Required_reviewer_who_can_no_longer_review_is_named_on_the_request_and_as_it_is_made(string code, string words)
    {
        UseLanguage(code);
        Offer(new ReviewRequestOptions([OMAR, SARA], [], [], [], []) { UnableRequired = [MONA] });
        IRenderedComponent<TaskPane> asking = Show();
        asking.Find("#request-approval-open").Click();
        Assert.Equal(words, asking.Find("#review-unable-0").TextContent.Trim());
        AssertFitsAPhone(asking);

        Reviewed(ReviewOf(Deliverable(ReviewOutcome.Pending) with { IsPending = true, UnableRequired = [MONA] }));
        Assert.Equal(words, Show().Find("#review-unable-required").TextContent.Trim());
    }

    [Theory]
    [InlineData("en", "Will be able to see this task")]
    [InlineData("ar", "سيتمكن من رؤية هذه المهمة")]
    public void A_person_who_may_not_read_the_task_says_so_in_the_picker_and_once_chosen(string code, string note)
    {
        UseLanguage(code);
        Offer(new ReviewRequestOptions([OMAR, SARA], [], [], [], []) { OutsiderIds = [SARA.Id] });
        IRenderedComponent<TaskPane> pane = Show();
        pane.Find("#request-approval-open").Click();
        pane.Find("#review-reviewers-0").Click();

        Assert.Equal([false, true], pane.FindAll("#review-reviewers-0-options .picker-option").Select(option => option.TextContent.Contains(note, StringComparison.Ordinal)));
        Assert.Empty(pane.FindAll(".asked-party-note"));
        pane.Find("#review-reviewers-0").Click();
        pane.Pick("review-reviewers-0", 1);

        Assert.Equal(note, pane.Find(".asked-party-note").TextContent);
        AssertFitsAPhone(pane);
    }

    [Fact]
    public void A_decider_who_may_not_read_the_task_says_so_once_chosen()
    {
        UseLanguage("en");
        Offer(new ReviewRequestOptions([OMAR, SARA], [], [], [], []) { OutsiderIds = [SARA.Id] });
        Decided(Open with { CanChange = true });

        Assert.Equal("Will be able to see this task", Show().Find($"#change-decision-{DECISION} .asked-party-note").TextContent);
    }

    [Fact]
    public void A_review_nobody_can_take_over_has_no_button_to_hand_it_on()
    {
        UseLanguage("en");
        Server.Answer<IReviewService, IReadOnlyList<PersonSummary>>(service => service.GetHandCandidatesAsync(0, 0, default), Array.Empty<PersonSummary>());
        Reviewed(ReviewOf(Deliverable(ReviewOutcome.Pending) with { CanHand = true, CanDecline = true }));

        IRenderedComponent<TaskPane> pane = Show();

        Assert.NotEmpty(pane.FindAll($"#decline-review-{DELIVERABLE}-open"));
        Assert.Empty(pane.FindAll($"#hand-review-{DELIVERABLE}"));
    }

    [Theory]
    [InlineData("en", true, "Earlier approvals still count")]
    [InlineData("en", false, "Everybody is asked anew")]
    [InlineData("ar", true, "تبقى الموافقات السابقة محسوبة")]
    [InlineData("ar", false, "تُطلب الموافقة من الجميع من جديد")]
    public void Asking_again_says_whether_earlier_approvals_count(string code, bool shouldCount, string words)
    {
        UseLanguage(code);
        Reviewed(ReviewOf(Deliverable(ReviewOutcome.ChangesRequested) with { CanResubmit = true }) with { ShouldCountEarlierApprovals = shouldCount });
        Assert.Equal(words, Show().Find($"#ask-again-{DELIVERABLE} .field-hint").TextContent);

        Reviewed(ReviewOf(Deliverable(ReviewOutcome.Approved) with { CanResubmit = true }) with { ShouldCountEarlierApprovals = shouldCount });
        IRenderedComponent<TaskPane> approved = Show();
        approved.Find($"#resubmit-review-dialog-{DELIVERABLE}-open").Click();
        Assert.Equal(words, approved.Find($"#resubmit-review-dialog-{DELIVERABLE} .field-hint").TextContent);
    }

    [Theory]
    [InlineData("en", "Deactivated", "This cannot go on until you ask somebody else.")]
    [InlineData("ar", "معطَّل", "لا يمكن المتابعة حتى تطلب من شخص آخر.")]
    public void A_decision_asked_of_a_deactivated_person_marks_them_and_asks_for_somebody_else(string code, string deactivated, string move)
    {
        UseLanguage(code);
        Offer(new ReviewRequestOptions([OMAR], [], [], [], []));
        Decided(Open with { IsStalled = true, CanChange = true });

        IRenderedComponent<TaskPane> pane = Show();

        Assert.Contains(deactivated, pane.Find($"#decision-{DECISION}").TextContent, StringComparison.Ordinal);
        Assert.Equal(move, pane.Find($"#decision-stalled-{DECISION}").TextContent.Trim());
        AssertFitsAPhone(pane);
    }

    private static DeliverableView Deliverable(ReviewOutcome outcome) =>
        new(DELIVERABLE, string.Empty, false, ApprovalRule.All, outcome, false, 0, 2, [new ReviewerView(OMAR), new ReviewerView(SARA)], [OMAR, SARA], [new ReviewRoundView(1, MONA, ASKED, [])]);

    private static WorkReviewView ReviewOf(DeliverableView deliverable) => new(deliverable.Outcome, false, [deliverable]);

    private void Offer(ReviewRequestOptions options) => Server.Answer<IReviewService, ReviewRequestOptions>(service => service.GetRequestOptionsAsync(0, default), options);

    private void Reviewed(WorkReviewView review) => Answer(DefaultServerAnswers.SETUP_TASK_DETAIL with { Status = WorkStatus.InReview, Review = review });

    private void Decided(DecisionRequestView decision) => Answer(DefaultServerAnswers.SETUP_TASK_DETAIL with { DecisionRequests = [decision] });

    private void Answer(TaskDetail detail) => Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), detail);

    private IRenderedComponent<TaskPane> Show() => Render<TaskPane>(parameters => parameters.Add(pane => pane.TaskId, TASK));
}
