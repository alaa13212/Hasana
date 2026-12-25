using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Hasana.Domain.Attachments;
using Hasana.Domain.Comments;
using Hasana.Domain.Forms;
using Hasana.Domain.People;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Drafts;

/// <summary>
///     What one person is writing and has not posted or sent yet, kept for them alone: a comment on a task, or the answers to a form. A person has at most one on a task and one of a form.
/// </summary>
[Index(nameof(AuthorId), nameof(TaskId), IsUnique = true)]
[Index(nameof(AuthorId), nameof(FormId), IsUnique = true)]
[Index(nameof(TaskId))]
[Index(nameof(FormId))]
public sealed class Draft
{
    public const int MAX_TEXT_LENGTH = TaskItem.MAX_DESCRIPTION_LENGTH;

    public long Id { get; set; }

    public long AuthorId { get; set; }

    /// <summary>The id of the task the comment is on; null for the answers to a form.</summary>
    public long? TaskId { get; set; }

    /// <summary>The id of the form the answers are to; null for a comment.</summary>
    public long? FormId { get; set; }

    /// <summary>The text as Markdown, kept as typed but for the names in its mentions, the boxes of its checklists and unknown picture sizes.</summary>
    [StringLength(MAX_TEXT_LENGTH)] public string Text { get; private set; } = string.Empty;

    /// <summary>The answers to the form as JSON; null for a comment.</summary>
    [Column(TypeName = "json")]
    public string? Answers { get; set; }

    /// <summary>Whether the task was already closed when the draft was started.</summary>
    public bool IsTaskClosedAtStart { get; set; }

    /// <summary>How many times it was saved.</summary>
    public long Version { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>The links on the draft.</summary>
    public List<DraftLink> Links { get; set; } = [];

    public Person Author { get; set; } = null!;

    public TaskItem? Task { get; set; }

    public Form? Form { get; set; }

    /// <summary>The files uploaded for the draft.</summary>
    public List<Attachment> Attachments { get; set; } = [];

    public void Write(StoredText text) => Text = text.Value;
}
