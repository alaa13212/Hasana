using System.Text.Json.Serialization;
using Hasana.Application.Filtering;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Rules;

namespace Hasana.Application.Rules;

/// <summary>What a project's Rules name and the reader may see, or everything one of them may name.</summary>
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

    /// <summary>Where a task goes that a Rule assigns to a person, for those of <see cref="People" /> it can go to.</summary>
    public IReadOnlyList<RuleAssignee> Assignees { get; init; } = [];

    /// <summary>The projects of the same team that a task can be added to or made in, by name, the Rules' own among them.</summary>
    public IReadOnlyList<RuleProject> Projects { get; init; } = [];

    /// <summary>The start of each comment the Rules add.</summary>
    public IReadOnlyList<RuleCommentExcerpt> Comments { get; init; } = [];

    /// <summary>What the Rule they are read for names and cannot use; empty for no one Rule.</summary>
    [JsonIgnore]
    public IReadOnlyList<RuleFault> Faults { get; init; } = [];

    /// <summary>These, read for <paramref name="rule" />.</summary>
    public RuleChoices For(RuleView rule) => this with { Faults = rule.Faults };

    /// <summary>The fault the Rule has with the <paramref name="thing" /> with <paramref name="id" />; null for none.</summary>
    public RuleFault? FaultWith(RuleThing thing, long? id) => Faults.FirstOrDefault(fault => fault.Part.Thing == thing && fault.Part.Id == id);

    /// <summary>These with everything <paramref name="other" /> names but its sections and assignees.</summary>
    public RuleChoices With(RuleChoices other) => this with
    {
        People = People.UnionBy(other.People, person => person.Id).ToList(),
        Teams = Teams.UnionBy(other.Teams, team => team.Id).ToList(),
        Fields = Fields.UnionBy(other.Fields, field => field.Id).ToList(),
        Tags = Tags.UnionBy(other.Tags, tag => tag.Id).ToList(),
        Projects = Projects.UnionBy(other.Projects, project => project.Id).ToList(),
        Comments = Comments.UnionBy(other.Comments, comment => comment.Comment).ToList(),
    };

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
