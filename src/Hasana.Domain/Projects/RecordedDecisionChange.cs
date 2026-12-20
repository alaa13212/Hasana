using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Attachments;
using Hasana.Domain.Names;
using Hasana.Domain.People;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Projects;

/// <summary>One entry in a Recorded decision's history: who changed it, how and when, with what it said before an edit.</summary>
[Index(nameof(DecisionId))]
public sealed class RecordedDecisionChange : IWorkRecord
{
    /// <summary>The room for the names in <see cref="FromDeciders" />.</summary>
    public const int MAX_NAMES_LENGTH = 10_000;

    public long Id { get; set; }

    public long DecisionId { get; set; }

    public RecordedDecisionChangeKind Kind { get; set; }

    public long ActorId { get; set; }

    /// <summary>Whether the actor's agent made the change for them.</summary>
    public bool IsByAgent { get; set; }

    public DateTimeOffset At { get; set; }

    /// <summary>What was decided before an <see cref="RecordedDecisionChangeKind.Edited" /> entry; null otherwise.</summary>
    [StringLength(DisplayName.MAX_LENGTH)] public string? FromWhat { get; set; }

    /// <summary>Why, as stored, before an <see cref="RecordedDecisionChangeKind.Edited" /> entry; null otherwise.</summary>
    [StringLength(TaskItem.MAX_DESCRIPTION_LENGTH)] public string? FromWhy { get; set; }

    /// <summary>The date decided before an <see cref="RecordedDecisionChangeKind.Edited" /> entry; null otherwise.</summary>
    public DateOnly? FromDecidedOn { get; set; }

    /// <summary>The names of who decided before an <see cref="RecordedDecisionChangeKind.Edited" /> entry, one a line; null otherwise.</summary>
    [StringLength(MAX_NAMES_LENGTH)] public string? FromDeciders { get; set; }

    /// <summary>The name of the attachment an attachment entry adds or takes off; null otherwise.</summary>
    [StringLength(Attachment.MAX_NAME_LENGTH)] public string? AttachmentName { get; set; }

    public RecordedDecision Decision { get; set; } = null!;

    public Person Actor { get; set; } = null!;
}
