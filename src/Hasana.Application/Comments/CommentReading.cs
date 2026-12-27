using Hasana.Application.Likes;

namespace Hasana.Application.Comments;

/// <summary>How a comment is read: its body rendered as HTML, and the id of the person reading it.</summary>
public readonly record struct CommentReading(string BodyHtml, long CallerId)
{
    /// <summary>The Likes of the comment; null for a comment that takes none.</summary>
    public LikesView? Likes { get; init; }

    /// <summary>The comment as Markdown to edit, with the current names in its mentions.</summary>
    public string Markdown { get; init; } = string.Empty;

    /// <summary>Whether the reader may know by name the Rule that added the comment.</summary>
    public bool IsRuleKnown { get; init; }

    /// <summary>Whether a Rule added the comment and the reader works on the projects of its team.</summary>
    public bool IsOfTheirRule { get; init; }
}
