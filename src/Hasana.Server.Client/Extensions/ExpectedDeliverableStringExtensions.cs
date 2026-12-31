using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Domain.Reviews;
using Hasana.Server.Client.Localisation;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>The words for what a Deliverable or an Expected deliverable goes by, and for who approves one, read from <see cref="Strings" />.</summary>
public static class ExpectedDeliverableStringExtensions
{
    /// <summary>What an Expected deliverable goes by, with Hasana's words for one with no name of its own or its team's.</summary>
    public static string ExpectedName(this IStringLocalizer<Strings> localizer, ExpectedDeliverableName name) =>
        name.Name ?? (name.Carries is { } carries ? localizer.KindName(carries, string.Empty) : localizer["ExpectedDeliverable"]);

    /// <summary>What heads a Deliverable among those of its review: its name, or else its kind, or else its place.</summary>
    public static string Heading(this IStringLocalizer<Strings> localizer, DeliverableHeading heading) =>
        heading.GoesBy is { Name: null, Carries: null } ? localizer["DeliverableNumber", heading.Number!] : heading.Numbered(localizer.ExpectedName(heading.GoesBy));

    /// <summary>What tells the Deliverable with <paramref name="deliverableId" /> from others of <paramref name="review" />; empty for one without a name that is alone.</summary>
    public static string TellingHeading(this IStringLocalizer<Strings> localizer, WorkReviewView review, long deliverableId) =>
        review.HeadingOf(deliverableId) is { IsTelling: true } heading ? localizer.Heading(heading) : string.Empty;

    /// <summary>Who approves an Expected deliverable of a template or Rule, <paramref name="approver" />.</summary>
    public static RenderFragment ApproverInTemplate(this IStringLocalizer<Strings> localizer, ExpectedApproverView approver) => approver.Who.Kind switch
    {
        ExpectedApproverKind.Asker => localizer.WithUserText("AskerApprovesIt"),
        ExpectedApproverKind.Role => localizer.WithUserText("RoleApprovesIt", approver.Name),
        ExpectedApproverKind.Somebody => localizer.WithUserText("ApproverPickedAtHandOver"),
        _ => localizer.WithUserText("ApprovesIt", approver.Name),
    };

    /// <summary>Who approves an Expected deliverable of a task that names <paramref name="approver" />: the person or team <paramref name="now" />, or whom the one who hands it over picks when that is null.</summary>
    public static RenderFragment ApproverNow(this IStringLocalizer<Strings> localizer, ExpectedApproverView approver, ExpectedApproverView? now) => now is null
        ? localizer.WithUserText("ApproverPickedAtHandOver")
        : localizer.WithUserText(approver.Who == ExpectedApprover.ASKER ? "AskerNowApprovesIt" : "ApprovesIt", now.Name);

    /// <summary>Why words about an Expected deliverable that stands as <paramref name="state" /> by now can no longer be sent; null for one that is gone.</summary>
    public static string ExpectedEnding(this IStringLocalizer<Strings> localizer, ExpectedState? state) => state switch
    {
        ExpectedState.Missing or ExpectedState.SentBack => localizer["ExpectedPutBackMeanwhile"],
        ExpectedState.InReview => localizer.Name(Refusal.ExpectedDeliverableInReview),
        ExpectedState.Delivered => localizer.Name(Refusal.ExpectedDeliverableHandedOver),
        ExpectedState.NotNeeded => localizer.Name(Refusal.ExpectedDeliverableNotNeeded),
        null => localizer.Name(Refusal.UnknownExpectedDeliverable),
        _ => throw new ArgumentOutOfRangeException(nameof(state)),
    };
}
