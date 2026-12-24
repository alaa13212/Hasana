using Hasana.Domain.People;

namespace Hasana.Application.Rules;

/// <summary>The job that runs the Rules a change to a task started.</summary>
/// <param name="RuleIds">The Rules, in the order they run.</param>
/// <param name="SetOffBy">Who made the change.</param>
public sealed record RunRules(long TaskId, long[] RuleIds, Maker SetOffBy);
