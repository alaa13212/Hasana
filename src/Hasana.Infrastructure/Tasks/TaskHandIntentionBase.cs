using Hasana.Application.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>An intention to move a task between teams, people or Intake.</summary>
internal abstract record TaskHandIntentionBase
{
    internal sealed record Assign(AssignTaskForm Form) : TaskHandIntentionBase;

    internal sealed record Claim(long TaskId) : TaskHandIntentionBase;

    internal sealed record Forward(SendToTeamForm Form) : TaskHandIntentionBase;

    internal sealed record HandOff(SendToTeamForm Form) : TaskHandIntentionBase;

    internal sealed record Return(ReturnTaskForm Form) : TaskHandIntentionBase;
}
