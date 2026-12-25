using Hasana.Domain.Rules;

namespace Hasana.Infrastructure.Rules;

/// <summary>A Rule that starts for a task its project lists or that waits in its Intake.</summary>
internal readonly record struct RuleStart(long TaskId, Rule Rule)
{
    /// <summary>The run for a date of the task whose day came; null for a Rule a change started.</summary>
    public RuleDateRun? DateRun { get; init; }
}
