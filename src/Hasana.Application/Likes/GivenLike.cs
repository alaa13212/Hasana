namespace Hasana.Application.Likes;

/// <summary>A Like as it is read: the id of the thing liked, and the person who gave it.</summary>
public sealed record GivenLike(long ItemId, long PersonId, string Name);
