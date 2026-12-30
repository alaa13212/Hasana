using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>
///     A Review type a task offers the caller, with the defaults asking with it starts from. <c>TeamName</c> names its team only when
///     another offered type shares its name, <c>ReviewerId</c> or <c>TeamId</c> is its default reviewer, and <c>IsPending</c> says that the
///     task's deliverable of this type still waits, and <c>DeliverableKindId</c> is the kind it preselects.
/// </summary>
public sealed record OfferedReviewType(
    long Id,
    ReviewKind Kind,
    string Name,
    string? TeamName,
    long? ReviewerId,
    long? TeamId,
    DateOnly DueDate,
    ApprovalRule Rule,
    int? ApprovalsAsked,
    bool IsRequired,
    bool IsPending,
    long? DeliverableKindId = null)
{
    /// <summary>The offer of <paramref name="type" /> with the <paramref name="defaults" /> a task makes of it.</summary>
    public static OfferedReviewType From(ReviewType type, OfferedDefaults defaults) => new(type.Id, type.Kind, type.Name, defaults.TeamName, defaults.ReviewerId, defaults.TeamId,
        defaults.DueDate, type.Rule, type.ApprovalsAsked, type.IsRequired, defaults.IsPending, defaults.DeliverableKindId);
}

/// <summary>What a task makes of a Review type's defaults, each as <see cref="OfferedReviewType" /> names it.</summary>
public readonly record struct OfferedDefaults(string? TeamName, long? ReviewerId, long? TeamId, DateOnly DueDate, bool IsPending, long? DeliverableKindId);
