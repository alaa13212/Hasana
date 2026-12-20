using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Projects;

/// <summary>A task a Recorded decision is about, whose Task pane shows the decision.</summary>
[PrimaryKey(nameof(DecisionId), nameof(TaskId))]
[Index(nameof(TaskId))]
public sealed class RecordedDecisionTask : IWorkRecord
{
    public long DecisionId { get; set; }

    public long TaskId { get; set; }

    public RecordedDecision Decision { get; set; } = null!;

    public TaskItem Task { get; set; } = null!;
}
