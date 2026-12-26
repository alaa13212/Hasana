using Hasana.Application.Search;

namespace Hasana.Application.Rules;

/// <summary>What is read of the Rules of a project, project template, Intake or person: whether the caller changes them, what they may name, each of them in order, and what their conditions name.</summary>
public readonly record struct ProjectRulesReadout(bool CanChange, RuleChoices Choices, IReadOnlyList<RuleView> Rules, SearchNames ConditionNames);
