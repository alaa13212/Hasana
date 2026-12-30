using Hasana.Application.Rules;
using Hasana.Domain.Rules;

namespace Hasana.Infrastructure.Rules;

/// <summary>Reads what Rules did in the days their runs are kept, as the caller may see it.</summary>
internal interface IRuleRunReader
{
    /// <summary>What each Rule of <paramref name="holder" /> did, by Rule id; a Rule without a run, stopped ones included, is left out.</summary>
    Task<IReadOnlyDictionary<long, RecentRuns>> ReadRecentAsync(RuleHolder holder, CancellationToken cancellationToken);

    /// <summary>The newest runs of a Rule of <paramref name="holder" />. A task the caller may not read is told without its name, and its actions without what they do or the Branches it took.</summary>
    Task<RuleRunList> ReadAsync(RuleRunsQuery query, RuleHolder holder, CancellationToken cancellationToken);
}
