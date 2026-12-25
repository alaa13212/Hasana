using Hasana.Domain.Rules;

namespace Hasana.Infrastructure.Rules;

/// <summary>What a Rule, read with its project, does to one task.</summary>
internal readonly record struct RuleDeed(Rule Rule, RuleEffect Effect, long TaskId);
