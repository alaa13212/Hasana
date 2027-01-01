using Hasana.Application.Filtering;
using Hasana.Application.Search;
using Hasana.Domain.Extensions;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>The fields a filter offers and the values each can be compared with, in words.</summary>
public static class FilterValuesText
{
    /// <summary>What the field of <paramref name="condition" /> is called among <paramref name="choices" />.</summary>
    public static string FieldText(this IStringLocalizer<Strings> localizer, FilterCondition condition, FilterChoices choices) =>
        condition is { IsHidden: true, Field: FilterField.CustomField, CustomName: null } ? localizer["RuleSomethingPrivate"] : localizer.FieldText(FilterFieldOption.Of(condition), choices);

    /// <summary>What <paramref name="option" /> is called among <paramref name="choices" />.</summary>
    public static string FieldText(this IStringLocalizer<Strings> localizer, FilterFieldOption option, FilterChoices choices)
    {
        if (option.Field != FilterField.CustomField)
            return localizer.Name(option.Field);

        if (option.CustomName is not { } name)
            return localizer["RuleSomethingRemoved"];

        bool isShared = choices.Fields.Count(field => string.Equals(field.Name, name, StringComparison.OrdinalIgnoreCase)) > 1;
        return isShared && option.CustomKind is { } kind ? localizer.OptionText(new OptionWords("FilterFieldOfKind", name), localizer.Name(kind)) : name;
    }

    /// <summary>The values <paramref name="condition" /> can be compared with, as <paramref name="setup" /> offers them; none for a field that takes words, a number, a duration, a date or a task.</summary>
    public static IReadOnlyList<ChecklistItem> ValuesOf(this IStringLocalizer<Strings> localizer, FilterCondition condition, FilterEditorSetup setup)
    {
        FilterChoices choices = setup.Choices;
        FilterValueType type = FilterFields.ShapeOf(condition).ValueType;
        IReadOnlyList<ChecklistItem> none = FilterFields.KindOf(condition) == FilterFieldKind.Choice ? [localizer.NoneItem(type)] : [];
        return type switch
        {
            FilterValueType.Status => localizer.Named<WorkStatus>(),
            FilterValueType.ReviewState => localizer.Named<ReviewState>(),
            FilterValueType.DueVersusRequested => localizer.Named<DueVersusRequested>(),
            FilterValueType.ExpectedOutcome => localizer.Named<ExpectedOutcome>(),
            FilterValueType.ProjectKind => localizer.Named<ProjectKind>(),
            FilterValueType.StatusUpdateValue => [.. none, .. localizer.Named<StatusUpdateValue>()],
            FilterValueType.Person => [.. localizer.Standing(type, setup), .. none, .. choices.People.Select(person => new ChecklistItem(person.Id.ToInvariantString(), person.Name))],
            FilterValueType.Team => [.. localizer.Standing(type, setup), .. none, .. Of(choices.Teams.Where(IsListed))],
            FilterValueType.Project => [.. none, .. Of(choices.Projects.Where(IsListed))],
            FilterValueType.Section => [.. none, .. Of(choices.Sections)],
            FilterValueType.Form => [.. none, .. Of(choices.Forms)],
            FilterValueType.Tag => [.. none, .. choices.Tags.Select(tag => new ChecklistItem(tag.Id.ToInvariantString(), tag.Name))],
            FilterValueType.Option =>
            [
                .. none,
                .. choices.Fields.FirstOrDefault(custom => custom.Kind == condition.CustomKind && string.Equals(custom.Name, condition.CustomName, StringComparison.OrdinalIgnoreCase))?
                    .Options.Select(option => new ChecklistItem(option, option)) ?? [],
            ],
            _ => [],
        };

        bool IsListed(FilterChoice choice) => choice is { IsRetired: false, IsArchived: false } || condition.Values.Contains(choice.Id.ToInvariantString());
    }

    /// <summary>The choice of having none of a field of <paramref name="type" />.</summary>
    public static ChecklistItem NoneItem(this IStringLocalizer<Strings> localizer, FilterValueType type) => new(FilterPickExtensions.NONE_KEY, localizer.Name(TypedConditions.NoneOf(type)));

    /// <summary>What <paramref name="words" /> says as plain text.</summary>
    public static string PlainOf(this IStringLocalizer<Strings> localizer, ConditionWords words) =>
        $"{(words.IsFieldTyped ? words.Field.Isolated() : words.Field)}{words.Words}{localizer.ListOf(words.Values.Select(value => value.Text))}";

    /// <summary>The values that stand for whoever reads and for whoever fills a Template role.</summary>
    private static IEnumerable<ChecklistItem> Standing(this IStringLocalizer<Strings> localizer, FilterValueType type, FilterEditorSetup setup) =>
    [
        .. setup.HasReader && (type != FilterValueType.Team || setup.HasMyTeams) ? [new ChecklistItem(FilterValues.ME, localizer.Me(type))] : Array.Empty<ChecklistItem>(),
        .. setup.Roles.Select(role => new ChecklistItem(FilterValues.OfRole(role.Id), localizer.OptionText(new OptionWords("RoleAsAssignee", role.Name)))),
    ];

    private static List<ChecklistItem> Of(IEnumerable<FilterChoice> choices) => choices.Select(choice => new ChecklistItem(choice.Id.ToInvariantString(), choice.Name)).ToList();

    private static List<ChecklistItem> Named<T>(this IStringLocalizer<Strings> localizer) where T : struct, Enum =>
        Enum.GetValues<T>().Select(value => new ChecklistItem(value.ToString(), localizer.Name(value))).ToList();
}
