using Hasana.Application.People;

namespace Hasana.Application.Comments;

/// <summary>A comment as a task's pane shows it, with its Markdown and its HTML.</summary>
/// <param name="IsDeleted">Whether the author deleted it; only its author sees a deleted comment.</param>
/// <param name="IsOwn">Whether the caller wrote it, and so may delete or restore it.</param>
public sealed record CommentView(long Id, PersonSummary Author, string Body, string BodyHtml, DateTimeOffset CreatedAt, bool IsDeleted, bool IsOwn);
