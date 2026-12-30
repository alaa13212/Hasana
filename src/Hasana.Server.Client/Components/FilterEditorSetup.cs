using Hasana.Application.Filtering;
using Hasana.Application.Rules;

namespace Hasana.Server.Client.Components;

/// <summary>
///     What every group and condition of the filter builder offers: the values to pick from, whether the page shows one project, and what the
///     filter narrows.
/// </summary>
/// <param name="HasReader">Whether a condition may compare with whoever reads.</param>
public sealed record FilterEditorSetup(FilterChoices Choices, bool IsInProject, FilterOf Of = FilterOf.Tasks, bool HasReader = true)
{
    /// <summary>The Template roles a condition on a person or team may name whoever fills; empty but in a Rule of a project template.</summary>
    public IReadOnlyList<FilterChoice> Roles { get; init; } = [];

    /// <summary>The conditions and groups a refusal found unfinished, marked until they are finished; empty for none.</summary>
    public UnfinishedConditions Refused { get; init; } = UnfinishedConditions.NONE;

    /// <summary>The fields a condition can be on, the built-in ones first.</summary>
    public IReadOnlyList<FilterFieldOption> Fields =>
        Of == FilterOf.Projects
            ? FilterFields.FieldsOf(FilterOf.Projects).Select(built => new FilterFieldOption(built)).ToList()
            :
            [
                .. FilterFields.FieldsOf(FilterOf.Tasks).Where(built => built != (IsInProject ? FilterField.Project : FilterField.Section)).Select(built => new FilterFieldOption(built)),
                .. Choices.Fields.Select(custom => new FilterFieldOption(FilterField.CustomField, custom.Name, custom.Kind)),
            ];

    /// <summary>Whether <paramref name="condition" /> was refused for missing what it compares with and still does.</summary>
    public bool IsMarked(FilterCondition condition) => Refused.Conditions.Contains(condition) && !RuleFilter.IsComplete(condition);

    /// <summary>Whether <paramref name="group" /> was refused for being empty and still is.</summary>
    public bool IsMarked(FilterGroup group) => Refused.EmptyGroups.Contains(group) && group.IsEmpty;
}
