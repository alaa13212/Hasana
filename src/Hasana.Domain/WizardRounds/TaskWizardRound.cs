using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Hasana.Domain.Attachments;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.WizardRounds;

/// <summary>What Hasana keeps of a Wizard round beside its file, from when someone is first asked to answer it, finishes it or closes it.</summary>
[Index(nameof(TaskId))]
public sealed class TaskWizardRound : ITaskScoped
{
    public const int MAX_TITLE_LENGTH = TaskItem.MAX_NAME_LENGTH;

    /// <summary>The id of the attachment that is the round.</summary>
    [Key, ForeignKey(nameof(Attachment))] public long AttachmentId { get; set; }

    public long TaskId { get; set; }

    /// <summary>The title the file gives the round, cut to <see cref="MAX_TITLE_LENGTH" />.</summary>
    [StringLength(MAX_TITLE_LENGTH)] public string Title { get; set; } = string.Empty;

    /// <summary>When someone closed the round by hand; null while nobody has.</summary>
    public DateTimeOffset? ClosedAt { get; set; }

    /// <summary>Everyone asked to answer it.</summary>
    public List<WizardAsk> Asks { get; set; } = [];

    public Attachment Attachment { get; set; } = null!;

    public TaskItem Task { get; set; } = null!;
}
