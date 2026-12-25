using Hasana.Application.Rules;

namespace Hasana.Infrastructure.Rules;

/// <summary>Queues Rules to run.</summary>
internal interface IRuleQueue
{
    /// <summary>
    ///     Queues a <see cref="RunRules" /> for each task of <paramref name="starts" />, set off by <paramref name="cause" />: the Rules of the project that owns the
    ///     task first and those of the Intake it waits in last, those of each in their order.
    /// </summary>
    Task AddAsync(IReadOnlyCollection<RuleStart> starts, RuleCause cause, CancellationToken cancellationToken);
}
