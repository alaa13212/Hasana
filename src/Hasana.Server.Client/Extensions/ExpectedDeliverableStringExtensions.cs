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
}
