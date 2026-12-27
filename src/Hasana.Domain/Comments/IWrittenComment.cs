using Hasana.Domain.People;

namespace Hasana.Domain.Comments;

/// <summary>A comment on a task or on a Status update.</summary>
public interface IWrittenComment
{
    long Id { get; }

    /// <summary>The id of the person who wrote it, or whose agent did; null when no person wrote it, or Asana did not name who did.</summary>
    long? AuthorId { get; }

    ActorKind AuthorKind { get; }

    DateTimeOffset CreatedAt { get; }

    /// <summary>When its author last changed its words; null when they never did.</summary>
    DateTimeOffset? EditedAt { get; }

    Person? Author { get; }

    /// <summary>When it was deleted; null while it stands.</summary>
    DateTimeOffset? DeletedAt { get; }

    /// <summary>Whether it is deleted.</summary>
    bool IsDeleted { get; }
}
