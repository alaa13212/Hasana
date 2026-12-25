using Hasana.Application.Filtering;
using Hasana.Domain.Rules;

namespace Hasana.Infrastructure.Rules;

/// <summary>Conditions of a Rule that is yet to be saved.</summary>
/// <param name="Conditions">The filter a task must pass; null for none.</param>
/// <param name="CanRunOnSubtasks">Whether the Rule runs on subtasks too, as the Rule itself says.</param>
internal readonly record struct ConditionsWanted(RuleHolder Holder, FilterGroup? Conditions, bool CanRunOnSubtasks);
