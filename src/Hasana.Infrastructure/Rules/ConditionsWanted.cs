using Hasana.Application.Filtering;

namespace Hasana.Infrastructure.Rules;

/// <summary>Conditions of a Rule that is yet to be saved.</summary>
/// <param name="Conditions">The filter a task must pass; null for none.</param>
/// <param name="CanRunOnSubtasks">Whether the Rule runs on the subtasks of the project's tasks too.</param>
internal readonly record struct ConditionsWanted(long ProjectId, FilterGroup? Conditions, bool CanRunOnSubtasks);
