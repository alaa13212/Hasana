using Hasana.Application.Activity;
using Hasana.Application.Comments;
using Hasana.Application.Decisions;
using Hasana.Application.Tasks;

namespace Hasana.Application.DeviceCopies;

/// <summary>What a device stores of a task: what the task pane shows of it without a connection.</summary>
public sealed record CopiedTask
{
    public required TaskDetail Task { get; init; }

    public required IReadOnlyList<CommentView> Comments { get; init; }

    public required LatestTaskActivity<ActivityView> Activity { get; init; }

    public required IReadOnlyList<RecordedDecisionSummary> RecordedDecisions { get; init; }
}
