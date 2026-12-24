using Hasana.Application.Likes;

namespace Hasana.Application.Comments;

/// <summary>How a comment is read: its body rendered as HTML, and the id of the person reading it.</summary>
public readonly record struct CommentReading(string BodyHtml, long CallerId)
{
    /// <summary>The Likes of the comment; null for a comment that takes none.</summary>
    public LikesView? Likes { get; init; }
}
