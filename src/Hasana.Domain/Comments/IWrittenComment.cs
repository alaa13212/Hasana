using Hasana.Domain.People;

namespace Hasana.Domain.Comments;

/// <summary>A comment a person writes, on a task or on a Status update.</summary>
public interface IWrittenComment
{
    long Id { get; }

    long AuthorId { get; }

    /// <summary>Whether the author's agent wrote the comment for them.</summary>
    bool IsByAgent { get; }

    DateTimeOffset CreatedAt { get; }

    Person Author { get; }

    /// <summary>When it was deleted; null while it stands.</summary>
    DateTimeOffset? DeletedAt { get; }

    /// <summary>Whether it is deleted.</summary>
    bool IsDeleted { get; }
}
