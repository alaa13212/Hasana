namespace Hasana.Domain.Likes;

/// <summary>One person's Like of one thing.</summary>
public interface ILike
{
    /// <summary>The id of the person who gave it.</summary>
    long PersonId { get; }
}
