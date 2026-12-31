using Hasana.Application.Refusals;
using Hasana.Domain.Reviews;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>The words for an Expected deliverable's name, read from <see cref="Strings" />.</summary>
public static class ExpectedDeliverableStringExtensions
{
    /// <summary>What an Expected deliverable goes by, with Hasana's words for one with no name of its own or its team's.</summary>
    public static string ExpectedName(this IStringLocalizer<Strings> localizer, ExpectedDeliverableName name) =>
        name.Name ?? (name.Carries is { } carries ? localizer.KindName(carries, string.Empty) : localizer["ExpectedDeliverable"]);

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
