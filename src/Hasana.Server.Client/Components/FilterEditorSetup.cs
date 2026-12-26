using Hasana.Application.Filtering;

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

    /// <summary>The fields a condition can be on, the built-in ones first.</summary>
    public IReadOnlyList<FilterFieldOption> Fields =>
        Of == FilterOf.Projects
            ? FilterFields.FieldsOf(FilterOf.Projects).Select(built => new FilterFieldOption(built)).ToList()
            :
            [
                .. FilterFields.FieldsOf(FilterOf.Tasks).Where(built => built != (IsInProject ? FilterField.Project : FilterField.Section)).Select(built => new FilterFieldOption(built)),
                .. Choices.Fields.Select(custom => new FilterFieldOption(FilterField.CustomField, custom.Name, custom.Kind)),
            ];
}
