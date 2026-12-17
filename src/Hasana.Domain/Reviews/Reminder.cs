using Hasana.Domain.Inbox;

namespace Hasana.Domain.Reviews;

/// <summary>A reminder of a review or decision date, for a person or else for a team's leads and Dispatchers.</summary>
public readonly record struct Reminder(NoticeKind Kind, long AuthorId, long? PersonId = null, long? TeamId = null);
