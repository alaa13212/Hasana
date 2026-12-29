using Hasana.Application.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>An intention to move a task between teams, people or Intake.</summary>
internal abstract record TaskHandIntentionBase
{
    internal sealed record Claim(long TaskId) : TaskHandIntentionBase
    {
        /// <summary>The Due date the task gets; null for the one it gets with none named.</summary>
        public DateOnly? DueDate { get; init; }
    }

    internal sealed record Forward(SendToTeamForm Form) : TaskHandIntentionBase;

    internal sealed record HandOff(SendToTeamForm Form) : TaskHandIntentionBase;

    internal sealed record Return(ReturnTaskForm Form) : TaskHandIntentionBase;
}
