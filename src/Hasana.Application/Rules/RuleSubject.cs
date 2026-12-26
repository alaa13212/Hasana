using Hasana.Domain.Rules;

namespace Hasana.Application.Rules;

/// <summary>A Custom field or Tag whose change on a task started the Rule with <paramref name="RuleId" />.</summary>
public readonly record struct RuleSubject(long RuleId, RuleThing Thing, long ThingId);
