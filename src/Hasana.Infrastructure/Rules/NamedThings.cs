using Hasana.Domain.Rules;

namespace Hasana.Infrastructure.Rules;

/// <summary>Things of one kind that Rules may name, by their ids.</summary>
internal sealed record NamedThings(RuleThing Thing, IReadOnlyCollection<long> Ids)
{
    /// <summary>Whether <paramref name="naming" /> is of one of them.</summary>
    public bool Include(RuleNaming naming) => naming.Thing == Thing && Ids.Contains(naming.ThingId);
}
