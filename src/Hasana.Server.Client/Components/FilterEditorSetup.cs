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
    /// <summary>The most asked for fields, in the order the filter menu lists them.</summary>
    private static readonly IReadOnlyList<FilterField> COMMON =
    [
        FilterField.Assignee, FilterField.Status, FilterField.DueDate, FilterField.Late, FilterField.Section, FilterField.Project, FilterField.Tag,
    ];

    /// <summary>The Template roles a condition on a person or team may name whoever fills; empty but in a Rule of a project template.</summary>
    public IReadOnlyList<FilterChoice> Roles { get; init; } = [];

    /// <summary>The fields a page offers, in its order; null for every one of what the filter narrows.</summary>
    public IReadOnlyList<FilterField>? Offered { get; init; }

    /// <summary>Whether a condition on a team may name the teams of whoever reads.</summary>
    public bool HasMyTeams { get; init; } = true;

    /// <summary>How many the page would show with a condition in place of what the filter asks of its field; null where that is not known.</summary>
    public Func<FilterCondition, int>? CountOf { get; init; }

    /// <summary>The conditions and groups a refusal found unfinished, marked until they are finished; empty for none.</summary>
    public UnfinishedConditions Refused { get; init; } = UnfinishedConditions.NONE;

    /// <summary>The fields a condition can be on, the built-in ones first.</summary>
    public IReadOnlyList<FilterFieldOption> Fields =>
        Of == FilterOf.Projects
            ? (Offered ?? FilterFields.FieldsOf(FilterOf.Projects)).Select(built => new FilterFieldOption(built)).ToList()
            :
            [
                .. FilterFields.FieldsOf(FilterOf.Tasks).Where(built => built != (IsInProject ? FilterField.Project : FilterField.Section)).Select(built => new FilterFieldOption(built)),
                .. Choices.Fields.Select(custom => new FilterFieldOption(FilterField.CustomField, custom.Name, custom.Kind)),
            ];

    /// <summary>The fields as the filter menu lists them, those of one heading together.</summary>
    public IReadOnlyList<FilterFieldOption> MenuFields =>
        Of == FilterOf.Projects ? Fields : Fields.OrderBy(option => FilterFieldLook.Of(option).Group).ThenBy(option => COMMON.Index().FirstOrDefault(common => common.Item == option.Field).Index).ToList();

    /// <summary>Whether the value of <paramref name="key" /> is a person who has nothing to do with the project the page shows, for a <paramref name="condition" /> on people.</summary>
    public bool IsFromElsewhere(FilterCondition condition, string key) =>
        Choices.ProjectPersonIds is { } near && FilterFields.ShapeOf(condition).ValueType == FilterValueType.Person && long.TryParse(key, out long id) && !near.Contains(id);

    /// <summary>Whether <paramref name="condition" /> was refused for missing what it compares with and still does.</summary>
    public bool IsMarked(FilterCondition condition) => Refused.Conditions.Contains(condition) && !RuleFilter.IsComplete(condition);

    /// <summary>Whether <paramref name="group" /> was refused for being empty and still is.</summary>
    public bool IsMarked(FilterGroup group) => Refused.EmptyGroups.Contains(group) && group.IsEmpty;
}
