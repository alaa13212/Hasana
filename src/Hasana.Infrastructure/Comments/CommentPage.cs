using Hasana.Application.Comments;

namespace Hasana.Infrastructure.Comments;

/// <summary>Some comments of a task, the newest first, where the older ones begin, null when there are none, and how many it has in all.</summary>
internal sealed record CommentPage(IReadOnlyList<CommentView> Comments, CommentPosition? Next, int Total);

/// <summary>Which comments a page holds: those older than <paramref name="Before" />, or the newest when it is null, and how many it has at most.</summary>
internal readonly record struct CommentSlice(CommentPosition? Before, int Count);
