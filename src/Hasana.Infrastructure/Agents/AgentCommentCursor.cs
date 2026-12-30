using System.Globalization;
using Hasana.Application.Refusals;
using Hasana.Infrastructure.Comments;

namespace Hasana.Infrastructure.Agents;

/// <summary>The cursor an agent sends back for older comments of a task: the position of the last comment it was given.</summary>
internal static class AgentCommentCursor
{
    private const char SEPARATOR = '-';

    public static string Write(CommentPosition position) => string.Create(CultureInfo.InvariantCulture, $"{position.PostedAt.UtcTicks}{SEPARATOR}{position.Id}");

    /// <summary>The position <paramref name="cursor" /> names, null for the newest comments; refuses with <see cref="Refusal.InvalidAgentPage" />.</summary>
    public static CommentPosition? Read(string? cursor)
    {
        if (string.IsNullOrEmpty(cursor))
            return null;

        return cursor.Split(SEPARATOR) is [{ } posted, { } comment]
               && long.TryParse(posted, NumberStyles.None, CultureInfo.InvariantCulture, out long ticks) && ticks <= DateTimeOffset.MaxValue.UtcTicks
               && long.TryParse(comment, NumberStyles.None, CultureInfo.InvariantCulture, out long id)
            ? new CommentPosition(new DateTimeOffset(ticks, TimeSpan.Zero), id)
            : throw new RefusedException(Refusal.InvalidAgentPage);
    }
}
