using Hasana.Domain.Comments;

namespace Hasana.Infrastructure.Tasks;

/// <summary>A task, by its id, and what a text on it mentions.</summary>
internal readonly record struct MentioningTask(long TaskId, IReadOnlyList<MentionLink> Mentions);
