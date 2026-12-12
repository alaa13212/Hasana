using Hasana.Application.Attachments;
using Hasana.Application.People;

namespace Hasana.Application.Comments;

/// <summary>A comment as a task's pane shows it, with its Markdown, HTML and, unless it is deleted, attachments.</summary>
/// <param name="IsDeleted">Whether the author deleted it; only its author sees a deleted comment.</param>
/// <param name="IsOwn">Whether the caller wrote it, and so may delete or restore it.</param>
public sealed record CommentView(long Id, PersonSummary Author, string Body, string BodyHtml, DateTimeOffset CreatedAt, bool IsDeleted, bool IsOwn, IReadOnlyList<AttachmentView>? Attachments = null);
