namespace Hasana.Application.Deletion;

/// <summary>What a deleted item is.</summary>
public enum DeletedKind
{
    Task,

    Project,

    Goal,

    Attachment,

    Comment,

    /// <summary>A comment on a Status update.</summary>
    StatusUpdateComment,
}
