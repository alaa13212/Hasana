using Hasana.Application.Refusals;
using Hasana.Domain.Rules;

namespace Hasana.Infrastructure.Rules;

/// <summary>Tests tasks against the conditions of Rules, and checks the conditions a Rule is given.</summary>
internal interface IRuleConditions
{
    /// <summary>
    ///     Whether the task with <paramref name="taskId" /> passes the conditions of <paramref name="rule" /> now, read with the rights of the Actor at hand; false when one of them
    ///     names something that is gone.
    /// </summary>
    Task<bool> AreMetAsync(Rule rule, long taskId, CancellationToken cancellationToken);

    /// <summary>How many open tasks a Rule of <paramref name="wanted" /> would be about now, counting those the caller may read.</summary>
    Task<int> CountOpenAsync(ConditionsWanted wanted, CancellationToken cancellationToken);

    /// <summary>
    ///     Refuses with <see cref="Refusal.IncompleteRule" /> conditions with something left to choose, and with <see cref="Refusal.InvalidFilter" /> those that ask for the reader, or
    ///     name something that is gone or the caller may not read.
    /// </summary>
    Task RequireKnownAsync(ConditionsWanted wanted, CancellationToken cancellationToken);
}
