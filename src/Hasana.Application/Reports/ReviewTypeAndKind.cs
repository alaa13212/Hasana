using System.Text.Json.Serialization;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reports;

/// <summary>
///     The Review type of a review or decision and the kind of its Deliverable, by name. Empty names stand for none, and an empty <paramref name="KindName" />
///     with <paramref name="Carries" /> for a built-in kind that keeps Hasana's name.
/// </summary>
public sealed record ReviewTypeAndKind(ReviewKind Kind, string TypeName, string KindName, DeliverableCarries? Carries)
{
    /// <summary>What it shares with those whose names differ only in case, whatever a named kind carries.</summary>
    [JsonIgnore]
    public ReviewTypeAndKind Folded => new(Kind, TypeName.ToLowerInvariant(), KindName.ToLowerInvariant(), KindName.Length == 0 ? Carries : null);
}
