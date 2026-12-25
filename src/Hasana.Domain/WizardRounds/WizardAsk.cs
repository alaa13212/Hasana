using System.ComponentModel.DataAnnotations.Schema;
using Hasana.Domain.People;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.WizardRounds;

/// <summary>A person asked to answer a Wizard round.</summary>
[PrimaryKey(nameof(RoundId), nameof(PersonId))]
[Index(nameof(PersonId))]
[Index(nameof(TaskId))]
public sealed class WizardAsk : ITaskScoped
{
    /// <summary>The id of the attachment that is the round.</summary>
    public long RoundId { get; set; }

    public long PersonId { get; set; }

    public long TaskId { get; set; }

    /// <summary>The id of whoever named the person.</summary>
    public long AskedById { get; set; }

    /// <summary>Whether the Agent of whoever named the person did it for them.</summary>
    public bool IsByAgent { get; set; }

    /// <summary>Whether the person was told of it; false until the round's file may be opened while the round is open.</summary>
    public bool IsTold { get; set; }

    /// <summary>When the person was last asked: as they were named, or as the round came back to them.</summary>
    public DateTimeOffset AskedAt { get; set; }

    public TaskWizardRound Round { get; set; } = null!;

    public TaskItem Task { get; set; } = null!;

    public Person Person { get; set; } = null!;

    [ForeignKey(nameof(AskedById))] public Person AskedBy { get; set; } = null!;
}
