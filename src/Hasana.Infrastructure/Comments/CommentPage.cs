using Hasana.Application.Comments;

namespace Hasana.Infrastructure.Comments;

/// <summary>Some comments of a task, the newest first, and how many it has in all.</summary>
internal sealed record CommentPage(IReadOnlyList<CommentView> Comments, int Total);

/// <summary>Which comments a page holds: how many newer ones come before it, and how many it has at most.</summary>
internal readonly record struct CommentSlice(int Offset, int Count);
