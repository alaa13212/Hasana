using Bunit;
using Hasana.Application.Reviews;
using Hasana.Application.Teams;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Components;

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
        Server.Answer<ITeamService>(service => service.SaveReviewTypeAsync(default!, default));
        IRenderedComponent<ReviewTypesSection> section = Render<ReviewTypesSection>(parameters => parameters
            .Add(component => component.TeamId, TEAM)
            .Add(component => component.CanEdit, true)
            .Add(component => component.Types, new[] { Type((4, TEAM, "Art")), Type((5, 1, "Studio")) }));

        Assert.Equal(heading, section.Find("h2").TextContent);
        Assert.NotNull(section.Find("#edit-review-type-4"));
        Assert.Empty(section.FindAll("#edit-review-type-5"));
        Assert.Equal(from, section.Find("#review-type-5 .text-muted:last-child").TextContent.Trim());

        section.Find("#new-review-type-fields-name").Change("Brand check");
        section.Find("#new-review-type-form").Submit();

        ReviewTypeForm sent = Assert.Single(Server.CallsTo<ITeamService>(service => service.SaveReviewTypeAsync(default!, default))).Argument<ReviewTypeForm>();
        Assert.Equal((TEAM, (long?)null, "Brand check"), (sent.TeamId, sent.Id, sent.Name));
        AssertFitsAPhone(section);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Each_offered_type_has_a_button_and_asks_with_its_defaults(string code)
    {
        UseLanguage(code);
        Server.Answer<IReviewService, ReviewRequestOptions>(service => service.GetRequestOptionsAsync(0, default),
            new ReviewRequestOptions([DefaultServerAnswers.SAAD], [], [], [ART_CHECK]));
        IRenderedComponent<RequestApproval> ask = Render<RequestApproval>(parameters => parameters.Add(component => component.Detail, DefaultServerAnswers.SETUP_TASK_DETAIL with { CanEdit = true }));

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
    public void A_typed_verdict_uses_the_types_words_and_drops_a_hidden_Reject(string code)
    {
        UseLanguage(code);

        IRenderedComponent<GiveVerdict> verdict = Render<GiveVerdict>(parameters => parameters
            .Add(component => component.TaskId, 21)
            .Add(component => component.DeliverableId, 5)
            .Add(component => component.Round, 1)
            .Add(component => component.Names, new VerdictNames { Approve = "Ship it", RequestChanges = "Again", IsRejectHidden = true }));

        string?[] choices = verdict.FindAll("input[type=radio]").Select(chip => chip.GetAttribute("aria-label")).ToArray();
        Assert.Equal(3, choices.Length);
        Assert.Equal(["Ship it", "Again"], choices.Take(2));
        Assert.Empty(verdict.FindAll("#verdict-choice-5-Reject"));
    }

    private static ReviewTypeView Type((long Id, long TeamId, string TeamName) owned) => new(owned.Id, owned.TeamId, owned.TeamName, ReviewKind.WorkReview,
        $"{owned.TeamName} check", VerdictNames.Standard, DefaultReviewer.PersonBefore, 2, ApprovalRule.All, null, false);
}
