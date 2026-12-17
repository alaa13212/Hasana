using Hasana.Application.Refusals;
using Hasana.Domain.Comments;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Comments;

/// <summary>What is stored of a comment's text.</summary>
internal static class CommentText
{
    /// <summary>
    ///     <paramref name="typed" /> without the names in its mentions; refuses with <see cref="Refusal.CommentTooLong" /> when that is
    ///     too long.
    /// </summary>
    public static string StoredOf(string typed)
    {
        string stored = typed.WithoutMentionNames().Trim();
        return stored.Length <= Comment.MAX_BODY_LENGTH ? stored : throw new RefusedException(Refusal.CommentTooLong);
    }
}
