using Hasana.Domain.People;

namespace Hasana.Application.Activity;

/// <summary>What is read beside one entry of a task's activity history.</summary>
/// <param name="Target">The person the entry assigned the task to, or null when it assigns nobody.</param>
/// <param name="IsRuleKnown">Whether the reader may read the project of the Rule that made the change.</param>
public readonly record struct ActivityReadout(Person? Target, long? RevisionId, bool IsRuleKnown);
