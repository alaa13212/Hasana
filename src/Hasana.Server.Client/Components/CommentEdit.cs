using Hasana.Application.Comments;

namespace Hasana.Server.Client.Components;

/// <summary>The new words of a comment.</summary>
public sealed record CommentEdit(long CommentId, WrittenWords Words)
{
    /// <summary>What sending it asks.</summary>
    public EditCommentForm ToForm() => new() { CommentId = CommentId, Body = Words.Markdown };
}
