using Hasana.Domain.Rules;

namespace Hasana.Infrastructure.Rules;

/// <summary>Things of one kind that Rules may name, by their ids.</summary>
internal sealed record NamedThings(RuleThing Thing, IReadOnlyCollection<long> Ids)
{
    /// <summary>Whether <paramref name="use" /> names one of them.</summary>
    public bool Include(RuleUse use) => use.Part.Thing == Thing && Ids.Contains(use.Part.Id);
}
