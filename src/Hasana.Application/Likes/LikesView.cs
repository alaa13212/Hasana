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

    /// <summary>These Likes with that of the reader, named <paramref name="reader" />, given or taken back.</summary>
    public LikesView Toggled(string reader)
    {
        if (!IsLiked)
            return new LikesView([.. Names, reader], IsLiked: true);

        List<string> names = Names.ToList();
        names.Remove(reader);
        return new LikesView(names, IsLiked: false);
    }

    public bool Equals(LikesView? other) => other is not null && IsLiked == other.IsLiked && Names.SequenceEqual(other.Names);

    public override int GetHashCode() => HashCode.Combine(IsLiked, Names.Count);
}
