using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Attachments;
using Hasana.Domain.People;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Comments;

/// <summary>A comment on a task, written as Rich text, which its author can delete and restore.</summary>
[Index(nameof(TaskId), nameof(CreatedAt))]
public sealed class Comment : ITaskScoped
{
    public const int MAX_BODY_LENGTH = 20_000;

    public long Id { get; set; }

    public long TaskId { get; set; }

    public long AuthorId { get; set; }

    /// <summary>Whether the author's agent wrote the comment for them.</summary>
    public bool IsByAgent { get; set; }

    /// <summary>The comment as Markdown, kept as written.</summary>
    [StringLength(MAX_BODY_LENGTH)] public string Body { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>When the comment was deleted; null while it stands.</summary>
    public DateTimeOffset? DeletedAt { get; set; }

    /// <summary>The id of the person who deleted the comment; null while it stands.</summary>
    public long? DeletedById { get; set; }

    public TaskItem Task { get; set; } = null!;

    public Person Author { get; set; } = null!;

    public Person? DeletedBy { get; set; }

    public List<Mention> Mentions { get; set; } = [];

    public List<Attachment> Attachments { get; set; } = [];

    /// <summary>Whether the comment is deleted.</summary>
    public bool IsDeleted => DeletedAt is not null;

    /// <summary>Deletes the comment as the person with <paramref name="personId" /> at <paramref name="now" />.</summary>
    public void Delete(long personId, DateTimeOffset now)
    {
        DeletedAt = now;
        DeletedById = personId;
    }

    /// <summary>Brings a deleted comment back.</summary>
    public void Restore()
    {
        DeletedAt = null;
        DeletedById = null;
    }
}
