using Hasana.Domain.Activity;

namespace Hasana.Domain.Reviews;

/// <summary>An attachment added to or removed from a deliverable's current round, and when.</summary>
public readonly record struct RoundAttachmentChange(ActivityChange Entry, DateTimeOffset At);
