namespace Hasana.Domain.Likes;

/// <summary>What a Like is given to.</summary>
public enum LikedKind
{
    Task,

    /// <summary>A comment on a task.</summary>
    Comment,

    StatusUpdate,
}
