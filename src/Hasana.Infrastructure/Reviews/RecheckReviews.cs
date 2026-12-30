namespace Hasana.Infrastructure.Reviews;

/// <summary>A queued look at the open reviews and Decision requests that ask a person who was deactivated or reactivated.</summary>
internal sealed record RecheckReviews(long PersonId);
