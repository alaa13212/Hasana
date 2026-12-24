using Hasana.Domain.People;

namespace Hasana.Infrastructure.People;

/// <summary>The Rule that makes a change, and who made the change that started it.</summary>
internal sealed record RuleMark(long RuleId, Maker SetOffBy);
