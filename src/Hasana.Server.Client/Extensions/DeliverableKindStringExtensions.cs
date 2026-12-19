using Hasana.Domain.Reviews;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>The words for a deliverable kind's name, read from <see cref="Strings" />.</summary>
public static class DeliverableKindStringExtensions
{
    /// <summary>The team's own name for a kind that carries <paramref name="carries" />, or Hasana's where it kept none.</summary>
    public static string KindName(this IStringLocalizer<Strings> localizer, DeliverableCarries carries, string name) => localizer.WordOr(name, $"DeliverableKindName{carries}");
}
