using Hasana.Application.Filtering;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Rules;

namespace Hasana.Application.Rules;

/// <summary>What a project's Rules name and the reader may see, and, for whoever changes them, everything they may name.</summary>
/// <param name="Sections">The project's sections, in their order.</param>
/// <param name="Fields">The project's Custom fields, in their order.</param>
public sealed record RuleChoices(
    IReadOnlyList<RuleSection> Sections,
    IReadOnlyList<PersonSummary> People,
    IReadOnlyList<FilterChoice> Teams,
    IReadOnlyList<CustomFieldSummary> Fields,
    IReadOnlyList<TagSummary> Tags)
{
    /// <summary>Nothing to choose.</summary>
    public static readonly RuleChoices NONE = new([], [], [], [], []);

    /// <summary>Why <paramref name="trigger" /> names something that is not here; null when everything is.</summary>
    public Refusal? FaultOf(RuleTrigger trigger)
    {
        if (trigger.SectionId is { } sectionId && Sections.All(section => section.Id != sectionId))
            return Refusal.UnknownSection;

        if (trigger.PersonId is { } personId && People.All(person => person.Id != personId))
            return Refusal.UnknownPerson;

        if (trigger.TeamId is { } teamId && Teams.All(team => team.Id != teamId))
            return Refusal.UnknownTeam;

        if (trigger.TagId is { } tagId && Tags.All(tag => tag.Id != tagId))
            return Refusal.UnknownTag;

        if (trigger.FieldId is not { } fieldId)
            return null;

        if (Fields.FirstOrDefault(field => field.Id == fieldId) is not { } named)
            return Refusal.UnknownField;

        return trigger.OptionId is { } optionId && named.Options.All(option => option.Id != optionId) ? Refusal.UnknownOption : null;
    }
}
