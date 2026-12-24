using Hasana.Domain.Rules;

namespace Hasana.Infrastructure.Rules;

/// <summary>The date of a task a Rule counts from, and the day it starts on.</summary>
internal readonly record struct RuleTiming(RuleDate Date, RuleDay Day);
