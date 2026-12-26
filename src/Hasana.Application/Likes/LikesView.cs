using System.Text.Json.Serialization;

namespace Hasana.Application.Likes;

/// <summary>The Likes of one thing: the names of those who gave them, in order, and whether the reader is one of them. Two are equal when they hold the same names in the same order.</summary>
public sealed record LikesView(IReadOnlyList<string> Names, bool IsLiked)
{
    /// <summary>No Likes.</summary>
    public static readonly LikesView NONE = new([], IsLiked: false);

    [JsonIgnore]
    public int Count => Names.Count;

    /// <summary>The Likes <paramref name="given" /> to one thing, as the person with <paramref name="readerId" /> sees them.</summary>
    public static LikesView Of(IEnumerable<GivenLike> given, long? readerId)
    {
        List<GivenLike> ordered = given.OrderBy(like => like.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(like => like.PersonId).ToList();
        return ordered.Count == 0 ? NONE : new LikesView(ordered.Select(like => like.Name).ToList(), ordered.Any(like => like.PersonId == readerId));
    }

    /// <summary>These Likes once the reader, called <paramref name="name" />, gave theirs or took it back, as <paramref name="isLiked" /> says.</summary>
    public LikesView With(string name, bool isLiked)
    {
        if (isLiked == IsLiked)
            return this;

        List<string> names = [.. Names];
        if (isLiked)
            names.Add(name);
        else
            names.Remove(name);

        return new LikesView(names.Order(StringComparer.CurrentCultureIgnoreCase).ToList(), isLiked);
    }

    public bool Equals(LikesView? other) => other is not null && IsLiked == other.IsLiked && Names.SequenceEqual(other.Names);

    public override int GetHashCode() => HashCode.Combine(IsLiked, Names.Count);
}
