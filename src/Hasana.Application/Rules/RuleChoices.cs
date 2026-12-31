using System.Text.Json.Serialization;
using Hasana.Application.Filtering;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.TaskTemplates;
using Hasana.Application.Tasks;
using Hasana.Domain.People;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Rules;

/// <summary>What the Rules of a project, an Intake or a person name and the reader may see, or everything one of them may name.</summary>
/// <param name="Sections">The sections of the project or the person, in their order; none for an Intake.</param>
/// <param name="Fields">The project's Custom fields, in their order; for an Intake or a person those of every project the reader may read.</param>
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

    /// <summary>The projects of the same team, or for an Intake of its team, that a task can be added to or made in, by name, the Rules' own among them.</summary>
    public IReadOnlyList<RuleProject> Projects { get; init; } = [];

    /// <summary>The Forms of the project, by name, those that take no answers now among them.</summary>
    public IReadOnlyList<FilterChoice> Forms { get; init; } = [];

    /// <summary>The kinds of the Expected deliverables that Rules add.</summary>
    public IReadOnlyList<DeliverableKindSummary> Kinds { get; init; } = [];

    /// <summary>What an Expected deliverable that a Rule adds is picked from; nothing while nothing is offered.</summary>
    public ExpectedDeliverableOptions Expected { get; init; } = ExpectedDeliverableOptions.NONE;

    /// <summary>The Template roles of the project template the Rule belongs to, in their order; empty for a Rule of a project.</summary>
    public IReadOnlyList<FilterChoice> Roles { get; init; } = [];

    /// <summary>The names of the projects of <see cref="Fields" /> for an Intake or a person, by the id of the field; empty for a project.</summary>
    public IReadOnlyDictionary<long, string> FieldProjects { get; init; } = new Dictionary<long, string>();

    /// <summary>Whether the Rules belong to an Intake.</summary>
    public bool IsOfIntake { get; init; }

    /// <summary>Whether the Rules belong to a person.</summary>
    public bool IsOfPerson { get; init; }

    /// <summary>Whether the Rules belong to one project, whose Custom fields and Tags are all they name.</summary>
    [JsonIgnore]
    public bool IsOfProject => !IsOfIntake && !IsOfPerson;

    /// <summary>The start of each comment the Rules add.</summary>
    public IReadOnlyList<RuleCommentExcerpt> Comments { get; init; } = [];

    /// <summary>What the Rule they are read for names and cannot use; empty for no one Rule.</summary>
    [JsonIgnore]
    public IReadOnlyList<RuleFault> Faults { get; init; } = [];

    /// <summary>What <paramref name="template" />, read with its sections, Tags, roles and Forms, has for its Rules to name.</summary>
    public static RuleChoices In(ProjectTemplate template, TemplateRuleChoicesReadout readout)
    {
        TemplateOwnLists own = TemplateOwnLists.From(template, readout.Fields);
        IReadOnlyList<RuleSection> sections = RuleSection.ListOf(template);
        return NONE with
        {
            Sections = sections,
            Fields = own.Fields,
            Tags = own.Tags,
            Roles = own.Roles,
            Forms = FilterChoice.FormsOf(template),
            Projects = [RuleProject.From(template, sections)],
            Assignees = readout.Assignees,
            Expected = readout.Expected,
        };
    }

    /// <summary>What the Rules of a project, an Intake or a person can choose from or name.</summary>
    public static RuleChoices From(RuleChoicesReadout readout) =>
        new(readout.Sections, readout.People, readout.Teams, readout.Fields, readout.Tags)
        {
            Forms = readout.Forms,
            Projects = readout.Projects,
            Assignees = readout.Assignees,
            Expected = readout.Expected,
            IsOfIntake = readout.Holder.IsIntake,
            IsOfPerson = readout.Holder.IsPerson,
            FieldProjects = readout.FieldProjects,
        };

    /// <summary>What the actions of Rules name.</summary>
    public static RuleChoices From(RuleNamesReadout readout) => NONE with
    {
        People = readout.People,
        Teams = readout.Teams,
        Fields = readout.Fields,
        Tags = readout.Tags,
        Projects = readout.Projects,
        Kinds = readout.Kinds,
        Comments = readout.Comments,
    };

    /// <summary>The <paramref name="people" />, by name, and <paramref name="teams" /> alone.</summary>
    public static RuleChoices Of(IEnumerable<Person> people, IReadOnlyList<FilterChoice> teams) => NONE with { People = PersonSummary.ByName(people), Teams = teams };

    /// <summary>These, read for <paramref name="rule" />.</summary>
    public RuleChoices For(RuleView rule) => WithFaults(rule.Faults);

    /// <summary>These with <paramref name="faults" /> as all that the Rule cannot use.</summary>
    public RuleChoices WithFaults(IReadOnlyList<RuleFault> faults) => this with { Faults = faults };

    /// <summary>The fault the Rule has with the <paramref name="thing" /> with <paramref name="id" />; null for none.</summary>
    public RuleFault? FaultWith(RuleThing thing, long? id) => Faults.FirstOrDefault(fault => fault.Part.Thing == thing && fault.Part.Id == id);

    /// <summary>These with everything <paramref name="other" /> names but its sections, its assignees and what it offers for Expected deliverables.</summary>
    public RuleChoices With(RuleChoices other) => this with
    {
        People = People.UnionBy(other.People, person => person.Id).ToList(),
        Teams = Teams.UnionBy(other.Teams, team => team.Id).ToList(),
        Fields = Fields.UnionBy(other.Fields, field => field.Id).ToList(),
        Tags = Tags.UnionBy(other.Tags, tag => tag.Id).ToList(),
        Projects = Projects.UnionBy(other.Projects, project => project.Id).ToList(),
        Kinds = Kinds.UnionBy(other.Kinds, kind => kind.Id).ToList(),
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

        if (trigger.RoleId is { } roleId && Roles.All(role => role.Id != roleId))
            return Refusal.UnknownTemplateRole;

        if (trigger.TagId is { } tagId && Tags.All(tag => tag.Id != tagId))
            return Refusal.UnknownTag;

        if (trigger.FormId is { } formId && Forms.All(form => form.Id != formId))
            return Refusal.UnknownForm;

        if (trigger.FieldId is not { } fieldId)
            return null;

        if (Fields.FirstOrDefault(field => field.Id == fieldId) is not { } named)
            return Refusal.UnknownField;

        return trigger.OptionId is { } optionId && named.Options.All(option => option.Id != optionId) ? Refusal.UnknownOption : null;
    }
}

/// <summary>
///     What the triggers of Rules name, or everything they may name, the sections of the project or the person, none for an Intake, whom their actions can assign tasks to, and
///     the names of the projects of the fields for an Intake or a person, by the id of the field; empty for a project.
/// </summary>
public readonly record struct RuleChoicesReadout(
    IReadOnlyList<RuleSection> Sections,
    IReadOnlyList<PersonSummary> People,
    IReadOnlyList<FilterChoice> Teams,
    IReadOnlyList<CustomFieldSummary> Fields,
    IReadOnlyList<TagSummary> Tags,
    IReadOnlyList<FilterChoice> Forms,
    IReadOnlyList<RuleProject> Projects,
    IReadOnlyList<RuleAssignee> Assignees,
    RuleHolder Holder,
    IReadOnlyDictionary<long, string> FieldProjects)
{
    /// <summary>What an Expected deliverable is picked from; nothing while nothing is offered.</summary>
    public ExpectedDeliverableOptions Expected { get; init; } = ExpectedDeliverableOptions.NONE;
}

/// <summary>The Custom fields of a project template, and whom its Rules can assign tasks to.</summary>
public readonly record struct TemplateRuleChoicesReadout(IReadOnlyList<CustomField> Fields, IReadOnlyList<RuleAssignee> Assignees)
{
    /// <summary>What an Expected deliverable is picked from; nothing while nothing is offered.</summary>
    public ExpectedDeliverableOptions Expected { get; init; } = ExpectedDeliverableOptions.NONE;
}

/// <summary>What the actions of Rules name, as far as the reader may see it, and the start of the comments they add.</summary>
public readonly record struct RuleNamesReadout(
    IReadOnlyList<PersonSummary> People,
    IReadOnlyList<FilterChoice> Teams,
    IReadOnlyList<CustomFieldSummary> Fields,
    IReadOnlyList<TagSummary> Tags,
    IReadOnlyList<RuleProject> Projects,
    IReadOnlyList<DeliverableKindSummary> Kinds,
    IReadOnlyList<RuleCommentExcerpt> Comments);
