using Hasana.Domain.Comments;

namespace Hasana.Infrastructure.Inbox;

/// <summary>The people and teams newly mentioned in a Status update of the goal with <paramref name="GoalId" />.</summary>
/// <param name="ToldId">The id of the person whom another notice of the same change tells already; null for none.</param>
internal readonly record struct GoalStatusUpdateMentions(long GoalId, IReadOnlyList<MentionLink> Mentioned, long? ToldId);
