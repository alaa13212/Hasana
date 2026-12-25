using Hasana.Domain.Rules;

namespace Hasana.Infrastructure.Rules;

/// <summary>Things of one kind that Rules may name, by their ids.</summary>
internal sealed record NamedThings(RuleThing Thing, IReadOnlyCollection<long> Ids);
