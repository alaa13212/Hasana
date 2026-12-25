using Hasana.Domain.Rules;

namespace Hasana.Infrastructure.Rules;

/// <summary>A Rule and where it names what was asked for.</summary>
internal sealed record RuleUser(Rule Rule, IReadOnlyList<RuleUse> Uses);
