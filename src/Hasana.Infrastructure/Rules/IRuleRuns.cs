using Hasana.Application.Rules;
using Hasana.Domain.People;

namespace Hasana.Infrastructure.Rules;

/// <summary>Queues Rules to run.</summary>
internal interface IRuleRuns
{
    /// <summary>
    ///     Queues a <see cref="RunRules" /> for each task of <paramref name="starts" />, set off by <paramref name="setOffBy" />: the Rules of the project that owns the
    ///     task first, those of each project in their order.
    /// </summary>
    Task QueueAsync(IReadOnlyCollection<RuleStart> starts, Maker setOffBy, CancellationToken cancellationToken);
}
