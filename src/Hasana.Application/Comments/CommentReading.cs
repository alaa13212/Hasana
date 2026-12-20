namespace Hasana.Application.Comments;

/// <summary>How a comment is read: its body rendered as HTML, and the id of the person reading it.</summary>
public readonly record struct CommentReading(string BodyHtml, long CallerId);
