using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>
///     A Review type a task offers the caller, with the defaults asking with it starts from. <c>TeamName</c> names its team only when
///     another offered type shares its name, <c>ReviewerId</c> or <c>TeamId</c> is its default reviewer, and <c>IsPending</c> says that the
///     task's deliverable of this type still waits.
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
    bool IsPending);
