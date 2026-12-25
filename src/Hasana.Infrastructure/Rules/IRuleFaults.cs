using Hasana.Application.Rules;
using Hasana.Domain.Rules;
using Hasana.Domain.Visibility;

namespace Hasana.Infrastructure.Rules;

/// <summary>Finds what Rules name and cannot use.</summary>
internal interface IRuleFaults
{
    /// <summary>
    ///     The faults of each of <paramref name="rules" />, read with their actions and seats, in the order of their steps. A deleted project or task and what a project of others lost
    ///     are named only when <paramref name="reader" /> may read them, never for null.
    /// </summary>
    Task<IReadOnlyDictionary<Rule, IReadOnlyList<RuleFault>>> ReadAsync(IReadOnlyCollection<Rule> rules, ReadScope? reader, CancellationToken cancellationToken);
}
