using Hasana.Application.Rules;
using Hasana.Domain.Rules;

namespace Hasana.Infrastructure.Rules;

/// <summary>A Rule that starts for a task its project lists, that waits in its Intake or that is on its person's My Tasks.</summary>
internal readonly record struct RuleStart(long TaskId, Rule Rule)
{
    /// <summary>The run for a date of the task whose day came; null for a Rule a change started.</summary>
    public RuleDateRun? DateRun { get; init; }

    /// <summary>The Custom fields and Tags whose change started it, for a Rule of a person; null for none.</summary>
    public IReadOnlyList<RuleSubject>? Subjects { get; init; }
}
