using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Deletion;

namespace Hasana.Domain.Comments;

/// <summary>The words of a comment, which its author can change.</summary>
public abstract class WrittenCommentBase : DeletableBase
{
    /// <summary>The comment as Markdown, kept as written but for the names in its mentions, the boxes of its checklists and unknown picture sizes.</summary>
    [StringLength(Comment.MAX_BODY_LENGTH)] public string Body { get; private set; } = string.Empty;

    /// <summary>When its author last changed its words; null when they never did.</summary>
    public DateTimeOffset? EditedAt { get; private set; }

    public void Write(StoredText body) => Body = body.Value;

    /// <summary>Puts <paramref name="body" /> in place of what it said, at <paramref name="now" />; nothing when it says the same.</summary>
    public void Edit(StoredText body, DateTimeOffset now)
    {
        if (body.Value == Body)
            return;

        Write(body);
        EditedAt = now;
    }
}
