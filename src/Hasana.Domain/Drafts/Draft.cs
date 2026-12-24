using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Attachments;
using Hasana.Domain.Comments;
using Hasana.Domain.People;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Drafts;

/// <summary>Text one person typed on a task and has not saved or posted yet, kept for them alone; a person has at most one of each kind on a task.</summary>
[Index(nameof(AuthorId), nameof(TaskId), nameof(Kind), IsUnique = true)]
[Index(nameof(TaskId))]
public sealed class Draft
{
    public const int MAX_TEXT_LENGTH = TaskItem.MAX_DESCRIPTION_LENGTH;

    public long Id { get; set; }

    public long AuthorId { get; set; }

    public long TaskId { get; set; }

    public DraftKind Kind { get; set; }

    /// <summary>The text as Markdown, kept as typed but for the names in its mentions, the boxes of its checklists and unknown picture sizes.</summary>
    [StringLength(MAX_TEXT_LENGTH)] public string Text { get; private set; } = string.Empty;

    /// <summary>The task's description when the draft was started, which a description draft is compared with; empty for a comment draft.</summary>
    [StringLength(MAX_TEXT_LENGTH)] public string BasedOn { get; set; } = string.Empty;

    /// <summary>Whether the task was already closed when the draft was started.</summary>
    public bool IsTaskClosedAtStart { get; set; }

    /// <summary>How many times it was saved.</summary>
    public long Version { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>The links on a comment draft.</summary>
    public List<DraftLink> Links { get; set; } = [];

    public Person Author { get; set; } = null!;

    public TaskItem Task { get; set; } = null!;

    /// <summary>The files uploaded for a comment draft.</summary>
    public List<Attachment> Attachments { get; set; } = [];

    public void Write(StoredText text) => Text = text.Value;
}
