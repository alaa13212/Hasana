using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Comments;
using Hasana.Domain.Deletion;
using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Projects;

/// <summary>A comment on a Status update, written as Rich text with Mentions, which its author can delete and restore and a workspace admin can restore.</summary>
[Index(nameof(StatusUpdateId), nameof(CreatedAt))]
public sealed class StatusUpdateComment : DeletableBase, IWrittenComment, IWorkRecord
{
    public long Id { get; set; }

    public long StatusUpdateId { get; set; }

    public long AuthorId { get; set; }

    /// <summary>Whether the author's agent wrote the comment for them.</summary>
    public bool IsByAgent { get; set; }

    /// <summary>The comment as Markdown, kept as written but for the names in its mentions, the boxes of its checklists and unknown picture sizes.</summary>
    [StringLength(Comment.MAX_BODY_LENGTH)] public string Body { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>When its author last changed its words; null when they never did.</summary>
    public DateTimeOffset? EditedAt { get; private set; }

    public StatusUpdate StatusUpdate { get; set; } = null!;

    public Person Author { get; set; } = null!;

    long? IWrittenComment.AuthorId => AuthorId;

    ActorKind IWrittenComment.AuthorKind => Maker.Of(AuthorId, IsByAgent).Kind;

    Person IWrittenComment.Author => Author;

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
