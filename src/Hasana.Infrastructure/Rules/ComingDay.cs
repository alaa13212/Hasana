using Hasana.Domain.Rules;

namespace Hasana.Infrastructure.Rules;

/// <summary>The <paramref name="Day" /> a Rule starts on for a date of a task, with the <paramref name="Run" /> to keep of it.</summary>
internal sealed record ComingDay(Rule Rule, DateOnly Day, RuleDateRun Run)
{
    /// <summary>Since when the task was given to the person whose Rule it is, or they were asked for the answer; the earliest time for any other Rule.</summary>
    public DateTimeOffset HeldSince { get; init; }
}
