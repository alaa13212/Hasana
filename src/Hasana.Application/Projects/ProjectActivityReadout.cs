namespace Hasana.Application.Projects;

/// <summary>What is read beside one entry of a project's activity history to show it.</summary>
/// <param name="RevisionId">The description revision the entry kept, or null when it kept none.</param>
/// <param name="IsRuleKnown">Whether the reader may read the project of the Rule that made the change.</param>
public readonly record struct ProjectActivityReadout(long? RevisionId, bool IsRuleKnown);
