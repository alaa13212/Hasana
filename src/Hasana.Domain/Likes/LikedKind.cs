namespace Hasana.Domain.Likes;

/// <summary>What a Like is given to.</summary>
public enum LikedKind
{
    Task,

    /// <summary>A comment on a task.</summary>
    Comment,

    /// <summary>A Status update of a project.</summary>
    StatusUpdate,

    /// <summary>A Status update of a goal.</summary>
    GoalStatusUpdate,
}
