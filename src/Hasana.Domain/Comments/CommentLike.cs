using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Comments;

/// <summary>A person's like of a comment, stored hidden and shown nowhere.</summary>
[PrimaryKey(nameof(CommentId), nameof(PersonId))]
[Index(nameof(PersonId))]
public sealed class CommentLike : IWorkRecord
{
    public long CommentId { get; set; }

    public long PersonId { get; set; }

    public Comment Comment { get; set; } = null!;

    public Person Person { get; set; } = null!;
}
