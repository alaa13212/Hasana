using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Comments;
using Hasana.Domain.People;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Attachments;

/// <summary>A stored file or a link to an outside service on a task, one of its comments or a round of one of its reviews.</summary>
[Index(nameof(TaskId))]
[Index(nameof(StorageKey))]
public sealed class Attachment : ITaskScoped
{
    public const int MAX_NAME_LENGTH = 255;

    public const int MAX_URL_LENGTH = 2000;

    /// <summary>The length of a <see cref="StorageKey" />.</summary>
    public const int STORAGE_KEY_LENGTH = 32;

    public long Id { get; set; }

    public long TaskId { get; set; }

    /// <summary>The comment it is on; null when it is on the task or a round, or while its comment is not posted.</summary>
    public long? CommentId { get; set; }

    /// <summary>The round of a deliverable it is on; null otherwise.</summary>
    public long? ReviewRoundId { get; set; }

    /// <summary>The round of a Decision request it is on; null otherwise.</summary>
    public long? DecisionRoundId { get; set; }

    /// <summary>Whether it was uploaded for a comment that is not posted yet, which only whoever uploaded it reads.</summary>
    public bool IsDraft { get; set; }

    /// <summary>The file's name or the link's title.</summary>
    [StringLength(MAX_NAME_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>The address of a link; null for a file.</summary>
    [StringLength(MAX_URL_LENGTH)] public string? Url { get; set; }

    /// <summary>The opaque id a file is stored under; null for a link.</summary>
    [StringLength(STORAGE_KEY_LENGTH)] public string? StorageKey { get; set; }

    /// <summary>The size of a file in bytes; 0 for a link.</summary>
    public long Size { get; set; }

    public long AddedById { get; set; }

    public DateTimeOffset AddedAt { get; set; }

    public TaskItem Task { get; set; } = null!;

    public Comment? Comment { get; set; }

    public ReviewRound? ReviewRound { get; set; }

    public DecisionRound? DecisionRound { get; set; }

    /// <summary>When the attachment was taken off; null while it stands.</summary>
    public DateTimeOffset? DeletedAt { get; set; }

    /// <summary>The id of the person who took the attachment off; null while it stands.</summary>
    public long? DeletedById { get; set; }

    public Person AddedBy { get; set; } = null!;

    public Person? DeletedBy { get; set; }

    /// <summary>Whether the attachment was taken off.</summary>
    public bool IsDeleted => DeletedAt is not null;

    /// <summary>Takes the attachment off as the person with <paramref name="personId" /> at <paramref name="now" />.</summary>
    public void Delete(long personId, DateTimeOffset now)
    {
        DeletedAt = now;
        DeletedById = personId;
    }

    /// <summary>Puts a deleted attachment back.</summary>
    public void Restore()
    {
        DeletedAt = null;
        DeletedById = null;
    }
}
