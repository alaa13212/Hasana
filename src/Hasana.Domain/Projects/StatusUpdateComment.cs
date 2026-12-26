using Hasana.Domain.Comments;
using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Projects;

/// <summary>A comment on a Status update, written as Rich text with Mentions, which its author can delete and restore and a workspace admin can restore.</summary>
[Index(nameof(StatusUpdateId), nameof(CreatedAt))]
public sealed class StatusUpdateComment : WrittenCommentBase, IWrittenComment, IWorkRecord
{
    public long Id { get; set; }

    public long StatusUpdateId { get; set; }

    public long AuthorId { get; set; }

    /// <summary>Whether the author's agent wrote the comment for them.</summary>
    public bool IsByAgent { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public StatusUpdate StatusUpdate { get; set; } = null!;

    public Person Author { get; set; } = null!;

    long? IWrittenComment.AuthorId => AuthorId;

    ActorKind IWrittenComment.AuthorKind => Maker.Of(AuthorId, IsByAgent).Kind;

    Person IWrittenComment.Author => Author;
}
