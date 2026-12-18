using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Comments;

/// <summary>A person's like of a comment, kept for a later phase and shown nowhere yet.</summary>
[PrimaryKey(nameof(CommentId), nameof(PersonId))]
[Index(nameof(PersonId))]
public sealed class CommentLike : IWorkRecord
{
    public long CommentId { get; set; }

    public long PersonId { get; set; }

    public Comment Comment { get; set; } = null!;

    public Person Person { get; set; } = null!;
}
