using Hasana.Domain.People;

namespace Hasana.Infrastructure.People;

/// <summary>The Rule that makes a change, who made the change that started it, and whether a day that came started it instead.</summary>
internal sealed record RuleMark(long RuleId, Maker SetOffBy, bool IsStartedByDay);
