using System.ComponentModel.DataAnnotations;
using Hasana.Domain.People;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Reviews;

/// <summary>One thing the asking side of a task wants handed over at the least.</summary>
[Index(nameof(TaskId))]
public sealed class ExpectedDeliverable : ITaskScoped
{
    public const int MAX_NAME_LENGTH = Deliverable.MAX_NAME_LENGTH;

    public const int MAX_NOTE_LENGTH = 500;

    /// <summary>The most one task lists.</summary>
    public const int MAX_PER_TASK = 20;

    public long Id { get; set; }

    public long TaskId { get; set; }

    /// <summary>The id of the kind of deliverable expected; null for none.</summary>
    public long? KindId { get; set; }

    /// <summary>Empty when it goes by the name of its kind.</summary>
    [StringLength(MAX_NAME_LENGTH)] public string Name { get; set; } = string.Empty;

    [StringLength(MAX_NOTE_LENGTH)] public string Note { get; set; } = string.Empty;

    /// <summary>The id of the person who is to approve it; null for nobody or a team.</summary>
    public long? ApproverId { get; set; }

    /// <summary>The id of the team that is to approve it; null for nobody or a person.</summary>
    public long? ApproverTeamId { get; set; }

    public TaskItem Task { get; set; } = null!;

    public DeliverableKind? Kind { get; set; }

    public Person? Approver { get; set; }

    public Team? ApproverTeam { get; set; }
}
