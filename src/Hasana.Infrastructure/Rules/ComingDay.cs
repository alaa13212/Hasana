using Hasana.Domain.Rules;

namespace Hasana.Infrastructure.Rules;

/// <summary>The <paramref name="Day" /> a Rule starts on for a date of a task, with the <paramref name="Run" /> to keep of it.</summary>
internal sealed record ComingDay(Rule Rule, DateOnly Day, RuleDateRun Run)
{
    /// <summary>Whether <paramref name="done" /> is the same run, made before.</summary>
    public bool IsRunAs(RuleDateRun done) =>
        (done.RuleId, done.TaskId, done.Date, done.On, done.Offset, done.Unit) == (Run.RuleId, Run.TaskId, Run.Date, Run.On, Run.Offset, Run.Unit);
}
