using Bunit;
using Hasana.Application.Activity;
using Hasana.Application.Decisions;
using Hasana.Application.People;
using Hasana.Application.SignIn;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Activity;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Tests.Extensions;

namespace Hasana.Server.Client.Tests;

public sealed class ReviewTypeScreenTests : LocalisedContextBase
{
    private const long TEAM = 2;

    private static readonly OfferedReviewType ART_CHECK = new(8, ReviewKind.WorkReview, "Art check", null, 2, null, new DateOnly(2026, 12, 18), ApprovalRule.AnyOne, null, false, false);

    [Theory]
    [InlineData("en", "Review types", "From Studio")]
    [InlineData("ar", "أنواع المراجعة", "من Studio")]
    public void A_lead_adds_types_and_sees_inherited_ones_read_only(string code, string heading, string from)
    {
        UseLanguage(code);
        List<ReviewTypeForm> saved = [];
        IRenderedComponent<ReviewTypesSection> section = Render<ReviewTypesSection>(parameters => parameters
            .Add(component => component.TeamId, TEAM)
            .Add(component => component.CanEdit, true)
            .Add(component => component.Types, new[] { Type((4, TEAM, "Art")), Type((5, 1, "Studio")) })
            .Add(component => component.Save, form =>
            {
                saved.Add(form);
                return Task.CompletedTask;
            }));

        Assert.Equal(heading, section.Find("h2").TextContent);
        Assert.NotNull(section.Find("#edit-review-type-4"));
        Assert.Empty(section.FindAll("#edit-review-type-5"));
        Assert.Equal(from, section.Find("#review-type-5 .text-muted:last-child").TextContent.Trim());

        section.Find("#new-review-type-fields-name").Change("Brand check");
        section.Find("#new-review-type-form").Submit();

        ReviewTypeForm sent = Assert.Single(saved);
        Assert.Equal((TEAM, (long?)null, "Brand check"), (sent.TeamId, sent.Id, sent.Name));
        AssertFitsAPhone(section);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Each_offered_type_has_a_button_and_asks_with_its_defaults(string code)
    {
        UseLanguage(code);
        Server.Answer<IReviewService, ReviewRequestOptions>(service => service.GetRequestOptionsAsync(0, default),
            new ReviewRequestOptions([DefaultServerAnswers.SAAD], [], [], [ART_CHECK], []));
        IRenderedComponent<RequestApproval> ask = Render<RequestApproval>(parameters => parameters.AddTask(DefaultServerAnswers.SETUP_TASK_DETAIL with { CanEdit = true }));

        Assert.Equal("Art check", ask.Find("#ask-type-8").TextContent.Trim());
        ask.Find("#ask-type-8").Click();
        ask.Find("#request-approval-form").Submit();

        DeliverableForm sent = Assert.Single(Assert.Single(Server.CallsTo<IReviewService>(service => service.RequestApprovalAsync(default!, default)))
            .Argument<RequestApprovalForm>().Deliverables);
        Assert.Equal((8L, ApprovalRule.AnyOne, ART_CHECK.DueDate), (sent.TypeId, sent.Rule, sent.DueDate));
        Assert.Equal([2L], sent.ReviewerIds);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_Decision_type_with_nobody_before_the_assignee_names_no_decider(string code)
    {
        UseLanguage(code);
        OfferedReviewType budget = new(9, ReviewKind.DecisionRequest, "Budget call", null, null, null, new DateOnly(2026, 12, 18), ApprovalRule.All, null, true, false);
        Server.Answer<IReviewService, ReviewRequestOptions>(service => service.GetRequestOptionsAsync(0, default),
            new ReviewRequestOptions([DefaultServerAnswers.SAAD], [], [], [budget], []) { SuggestedId = DefaultServerAnswers.SAAD.Id });
        IRenderedComponent<RequestApproval> ask = Render<RequestApproval>(parameters => parameters.AddTask(DefaultServerAnswers.SETUP_TASK_DETAIL with { CanEdit = true }));

        ask.Find("#ask-type-9").Click();
        ask.Find("#decision-question").Change("Spend it?");
        ask.Find("#request-approval-form").Submit();

        Assert.Empty(Server.CallsTo<IDecisionRequestService>(service => service.AskAsync(default!, default)));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_waiting_typed_review_shows_its_types_name_as_the_status(string code)
    {
        UseLanguage(code);

        IRenderedComponent<StatusBadge> waiting = Render<StatusBadge>(parameters => parameters.Add(badge => badge.Status, WorkStatus.InReview).Add(badge => badge.TypeName, "Art check"));
        IRenderedComponent<StatusBadge> moved = Render<StatusBadge>(parameters => parameters.Add(badge => badge.Status, WorkStatus.InProgress).Add(badge => badge.TypeName, "Art check"));

        Assert.Equal("Art check", waiting.Find(".status-badge").TextContent.Trim());
        Assert.Equal("InReview", waiting.Find(".status-badge").GetAttribute("data-status"));
        Assert.DoesNotContain("Art check", moved.Markup);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Every_place_that_shows_a_status_shows_the_types_name(string code)
    {
        UseLanguage(code);
        TaskRow row = new(21, "Sketch", WorkStatus.InReview, 0, null, true, StatusName: "Art check");

        string[] shown =
        [
            Render<TaskCard>(parameters => parameters.Add(card => card.Task, row)).Markup,
            Render<TaskRowCells>(parameters => parameters.Add(cells => cells.Task, row)).Markup,
        ];

        Assert.All(shown, markup => Assert.Contains("Art check", markup));
        Assert.All(shown, markup => Assert.DoesNotContain("StatusName", markup));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_typed_verdict_uses_the_types_words_and_drops_a_hidden_Reject(string code)
    {
        UseLanguage(code);

        IRenderedComponent<GiveVerdict> verdict = Render<GiveVerdict>(parameters => parameters
            .Add(component => component.TaskId, 21)
            .Add(component => component.DeliverableId, 5)
            .Add(component => component.Round, 1)
            .Add(component => component.Names, new VerdictNames { Approve = "Ship it", RequestChanges = "Again", IsRejectHidden = true }));

        string[] choices = verdict.FindAll("button").Select(button => button.TextContent.Trim()).ToArray();
        Assert.Equal(3, choices.Length);
        Assert.Equal(["Ship it", "Again"], choices.Take(2));
        Assert.Empty(verdict.FindAll("#verdict-5-Reject"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_Decision_type_asks_with_its_defaults_under_its_name_and_starts_without_a_question(string code)
    {
        UseLanguage(code);
        OfferedReviewType budget = new(9, ReviewKind.DecisionRequest, "Budget call", "Art", 2, null, new DateOnly(2026, 12, 18), ApprovalRule.All, null, true, false);
        Server.Answer<IReviewService, ReviewRequestOptions>(service => service.GetRequestOptionsAsync(0, default),
            new ReviewRequestOptions([DefaultServerAnswers.SAAD], [], [], [budget], []));
        IRenderedComponent<RequestApproval> ask = Render<RequestApproval>(parameters => parameters.AddTask(DefaultServerAnswers.SETUP_TASK_DETAIL with { CanEdit = true }));

        ask.Find("#ask-type-9").Click();
        Assert.StartsWith("Budget call", ask.Find("#request-type-name").TextContent, StringComparison.Ordinal);
        ask.Find("#request-approval-form").Submit();
        Assert.Empty(Server.CallsTo<IDecisionRequestService>(service => service.AskAsync(default!, default)));
        ask.Find("#decision-question").Change("May we spend it?");
        ask.Find("#request-approval-form").Submit();

        DecisionRequestForm sent = Assert.Single(Server.CallsTo<IDecisionRequestService>(service => service.AskAsync(default!, default))).Argument<DecisionRequestForm>();
        Assert.Equal((9L, "May we spend it?", 2L, true, budget.DueDate), (sent.TypeId, sent.Question, sent.DeciderId, sent.IsRequired, sent.AnswerBy));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void The_change_list_and_the_history_write_types_and_returns(string code)
    {
        UseLanguage(code);
        string[] record = new ReviewTypeRecord("Budget call", ReviewKind.DecisionRequest, VerdictNames.Standard, DefaultReviewer.Team, 3, ApprovalRule.All, null, true, new DecisionNames { RevisionAsked = "Rework", Declined = "Never" }).ToValues();

        IRenderedComponent<TeamPolicyChangeList> list = Render<TeamPolicyChangeList>(parameters => parameters
            .Add(component => component.Changes, new[] { new PolicyChange { Policy = TeamPolicy.ReviewTypes, To = record, ChangedBy = "Lina Haddad" } }));
        IRenderedComponent<ActivitySentence> returned = Render<ActivitySentence>(parameters => parameters.Add(component => component.Entry,
            new ActivityView(DefaultServerAnswers.SAAD.AsActor(), DateTimeOffset.UnixEpoch, ActivityKind.ReturnedOnApprovalToIntake, null, "Art", null)));

        Assert.Contains("Rework", list.Markup);
        Assert.Contains("Never", list.Markup);
        Assert.Contains("Art", returned.Markup);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Dialogs_after_a_return_prefill_no_seat_of_the_person_asking(string code)
    {
        UseLanguage(code);
        SignedInPerson me = new(DefaultServerAnswers.OMAR.Id, DefaultServerAnswers.OMAR.Name, false, HasLetterShortcuts: true);
        Server.Answer<IReviewService, ReviewRequestOptions>(service => service.GetRequestOptionsAsync(0, default),
            new ReviewRequestOptions([DefaultServerAnswers.SAAD], [DefaultServerAnswers.OMAR], [], [ART_CHECK], []));
        TaskDetail detail = Asked(DefaultServerAnswers.OMAR, DefaultServerAnswers.SAAD);
        IRenderedComponent<RequestApproval> ask = Render<RequestApproval>(parameters => parameters.AddCascadingValue(me).AddTask(detail));
        IRenderedComponent<TaskReview> review = Render<TaskReview>(parameters => parameters.AddCascadingValue(me).AddTask(detail));

        ask.Find("#ask-type-8").Click();
        ask.Find("#request-approval-form").Submit();
        review.Find("#change-review-open").Click();
        review.Find("#change-review-form").Submit();

        Assert.Equal([DefaultServerAnswers.SAAD.Id], Assert.Single(Server.Sent<IReviewService, RequestApprovalForm>(service => service.RequestApprovalAsync(default!, default))).Deliverables[0].ReviewerIds);
        Assert.Equal([DefaultServerAnswers.SAAD.Id], Assert.Single(Server.Sent<IReviewService, RequestApprovalForm>(service => service.ChangeRequestAsync(default!, default))).Deliverables[0].ReviewerIds);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Asking_a_type_again_shows_a_kept_reviewer_who_can_be_taken_off(string code)
    {
        UseLanguage(code);
        Server.Answer<IReviewService, ReviewRequestOptions>(service => service.GetRequestOptionsAsync(0, default),
            new ReviewRequestOptions([DefaultServerAnswers.SAAD], [], [], [ART_CHECK], []));
        IRenderedComponent<RequestApproval> ask = Render<RequestApproval>(parameters => parameters.AddTask(Asked(DefaultServerAnswers.OMAR, DefaultServerAnswers.SAAD)));

        ask.Find("#ask-type-8").Click();

        Assert.NotNull(ask.Find($"#review-reviewers-0-remove-{DefaultServerAnswers.OMAR.Id}"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Changing_a_request_names_a_waiting_deliverable_by_its_type_and_offers_an_added_one_none(string code)
    {
        UseLanguage(code);
        Server.Answer<IReviewService, ReviewRequestOptions>(service => service.GetRequestOptionsAsync(0, default),
            new ReviewRequestOptions([DefaultServerAnswers.SAAD], [], [], [ART_CHECK with { IsPending = true }, ART_CHECK with { Id = 9, Name = "Sound check" }], []));
        IRenderedComponent<TaskReview> review = Render<TaskReview>(parameters => parameters.AddTask(Asked(DefaultServerAnswers.SAAD)));

        review.Find("#change-review-open").Click();
        review.Find("#add-deliverable").Click();

        Assert.Contains("Art check", review.Find("#deliverable-fields-0").TextContent, StringComparison.Ordinal);
        Assert.NotNull(review.Find("#review-name-1"));
        Assert.Empty(review.FindAll("select[id^=review-type-]"));
    }

    private static TaskDetail Asked(params PersonSummary[] reviewers) => DefaultServerAnswers.SETUP_TASK_DETAIL with
    {
        CanEdit = true,
        Review = new WorkReviewView(ReviewOutcome.Approved, false,
        [
            new DeliverableView(5, "Art check", false, ApprovalRule.All, ReviewOutcome.Approved, false, 1, 1,
                reviewers.Select(person => new ReviewerView(person)).ToList(), [],
                [new ReviewRoundView(1, DefaultServerAnswers.SARA, DateTimeOffset.UnixEpoch, [])], TypeId: 8),
        ], true),
    };

    private static ReviewTypeView Type((long Id, long TeamId, string TeamName) owned) => new(owned.Id, owned.TeamId, owned.TeamName, ReviewKind.WorkReview,
        $"{owned.TeamName} check", VerdictNames.Standard, DefaultReviewer.PersonBefore, 2, ApprovalRule.All, null, false, DecisionNames.Standard);
}
