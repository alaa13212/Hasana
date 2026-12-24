using Hasana.Application.Rules;

namespace Hasana.Infrastructure.People;

/// <summary>The Rule that makes a change, and what set it off.</summary>
internal sealed record RuleMark(long RuleId, RuleCause Cause);
