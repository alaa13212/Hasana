using Hasana.Application.Extensions;
using Hasana.Application.Filtering;
using Hasana.Application.Rules;
using Hasana.Application.Search;
using Hasana.Domain.Reviews;
using Hasana.Domain.Rules;

namespace Hasana.Application.Agents;

/// <summary>What something a Rule names by its id is called, or was before it went; <c>Name</c> is null for what is private and for what is gone when its name is not known or the agent's person may not know it.</summary>
/// <param name="IsPrivate">Whether the thing is still there and the agent's person may not read it.</param>
public sealed record AgentRuleName(RuleThing Thing, long Id, string? Name, bool IsPrivate)
{
    /// <summary>What the steps of <paramref name="rule" /> name, each once, as far as <paramref name="rules" />, which it is one of, tell.</summary>
    public static IReadOnlyList<AgentRuleName> ListOf(RuleView rule, ProjectRules rules)
    {
        RuleChoices choices = rules.Choices.For(rule);
        return EachOnce(ThingsIn(rule.Trigger).Concat(rule.ActionsInside().SelectMany(ThingsIn)).Select(named => Of(named, choices))
            .Concat(rule.AllConditions().SelectMany(conditions => InConditions(conditions, new KnownNames(choices, rules.ConditionNames)))));
    }

    /// <summary>What the actions of <paramref name="run" /> and the Branches its task took name, each once, as far as <paramref name="readout" /> tells.</summary>
    public static IReadOnlyList<AgentRuleName> ListOf(RuleRunView run, AgentRuleRunReadout readout) =>
        EachOnce(run.Actions.Select(action => action.Effect).OfType<RuleEffect>().SelectMany(ThingsIn).Select(named => Of(named, readout.Choices))
            .Concat((run.Route?.Taken ?? []).Select(step => step.Conditions).OfType<FilterGroup>().SelectMany(conditions => InConditions(conditions, new KnownNames(readout.Choices, readout.ConditionNames)))));

    /// <summary>Each thing <paramref name="names" /> name once, with its name where one of them has it.</summary>
    private static IReadOnlyList<AgentRuleName> EachOnce(IEnumerable<AgentRuleName> names) =>
        names.OrderBy(named => named.Name is null).DistinctBy(named => (named.Thing, named.Id)).OrderBy(named => named.Thing).ThenBy(named => named.Id).ToList();

    private static IEnumerable<AgentRuleName> InConditions(FilterGroup conditions, KnownNames known)
    {
        foreach (FilterValueType type in FilterFields.NamedTypes)
        {
            if (RuleThings.NamedBy(type) is not { } thing)
                continue;

            foreach (long id in conditions.NamedIds(type))
            {
                RuleFault? fault = known.Choices.FaultWith(thing, id);
                string? name = fault is null ? known.Names.NameOf(type, id) : fault.Name;
                yield return new AgentRuleName(thing, id, name, name is null && fault is null && !IsKnownToAll(thing));
            }
        }

        foreach (long roleId in conditions.AllConditions().SelectMany(condition => condition.NamedRoleIds()))
            yield return Of(new NamedThing(RuleThing.Role, roleId), known.Choices);
    }

    private static AgentRuleName Of(NamedThing named, RuleChoices choices)
    {
        (RuleThing thing, long id) = (named.Thing, named.Id);
        if (choices.FaultWith(thing, id) is { } fault)
            return new AgentRuleName(thing, id, fault.Name, false);

        string? name = thing switch
        {
            RuleThing.Section => choices.Sections.NameOf(id) ?? choices.Projects.SelectMany(project => project.Sections).NameOf(id),
            RuleThing.Person => choices.People.NameOf(id),
            RuleThing.Team => choices.Teams.NameOf(id),
            RuleThing.Field => choices.Fields.NameOf(id),
            RuleThing.Option => choices.Fields.SelectMany(field => field.Options).NameOf(id),
            RuleThing.Tag => choices.Tags.NameOf(id),
            RuleThing.Project => choices.Projects.NameOf(id),
            RuleThing.Role => choices.Roles.NameOf(id),
            RuleThing.Form => choices.Forms.NameOf(id),
            RuleThing.DeliverableKind => choices.Kinds.FirstOrDefault(kind => kind.Id == id) is { } kind ? kind.Name.Length > 0 ? kind.Name : kind.Carries.ToString() : null,
            _ => null,
        };
        return new AgentRuleName(thing, id, name, name is null && IsOutOfSight(named, choices));
    }

    /// <summary>Whether <paramref name="named" />, which has no name, is in a project the reader may not read; what the Rules' own project had is gone.</summary>
    private static bool IsOutOfSight(NamedThing named, RuleChoices choices) => named.Thing switch
    {
        RuleThing.Project => true,
        RuleThing.Section => named.WithinId is { } projectId && choices.Projects.NameOf(projectId) is null,
        RuleThing.Option => choices.IsOfIntake && choices.Fields.NameOf(named.WithinId) is null,
        _ => choices.IsOfIntake && !IsKnownToAll(named.Thing),
    };

    private static bool IsKnownToAll(RuleThing thing) => thing is RuleThing.Person or RuleThing.Team or RuleThing.Role or RuleThing.DeliverableKind;

    private static IEnumerable<NamedThing> ThingsIn(RuleTrigger trigger) =>
    [
        .. NamedThing.Each(RuleThing.Section, trigger.SectionId),
        .. NamedThing.Each(RuleThing.Person, trigger.PersonId),
        .. NamedThing.Each(RuleThing.Team, trigger.TeamId),
        .. NamedThing.Each(RuleThing.Role, trigger.RoleId),
        .. NamedThing.Each(RuleThing.Field, trigger.FieldId),
        .. NamedThing.Each(RuleThing.Option, trigger.OptionId).Select(option => option with { WithinId = trigger.FieldId }),
        .. NamedThing.Each(RuleThing.Tag, trigger.TagId),
        .. NamedThing.Each(RuleThing.Form, trigger.FormId),
    ];

    private static IEnumerable<NamedThing> ThingsIn(RuleEffect effect)
    {
        IReadOnlyList<RuleNewTask> tasks = effect.NewTasks?.Tasks ?? [];
        IReadOnlyList<ExpectedDeliverableValues> expected = effect.Expected?.Items ?? [];
        return
        [
            .. NamedThing.Each(RuleThing.Project, effect.ProjectId),
            .. NamedThing.Each(RuleThing.Section, effect.SectionId).Select(section => section with { WithinId = effect.ProjectId }),
            .. NamedThing.Each(RuleThing.Field, effect.FieldId),
            .. NamedThing.Each(RuleThing.Option, effect.Value?.OptionId).Select(option => option with { WithinId = effect.FieldId }),
            .. NamedThing.Each(RuleThing.Tag, effect.TagId),
            .. NamedThing.Each(RuleThing.Person, [effect.PersonId, .. effect.People?.Ids ?? [], .. tasks.Select(task => task.PersonId), .. expected.Select(item => item.Approver?.PersonId)]),
            .. NamedThing.Each(RuleThing.Team, [effect.TeamId, .. tasks.Select(task => task.TeamId), .. expected.Select(item => item.Approver?.TeamId)]),
            .. NamedThing.Each(RuleThing.Role, [.. effect.RoleIds]),
            .. NamedThing.Each(RuleThing.DeliverableKind, [.. expected.Select(item => item.KindId)]),
        ];
    }

    /// <summary>What names the things steps use, and what conditions ask for.</summary>
    private readonly record struct KnownNames(RuleChoices Choices, SearchNames Names);

    /// <summary>A thing a step names.</summary>
    private readonly record struct NamedThing(RuleThing Thing, long Id)
    {
        /// <summary>The id of the project a section is in, or of the Custom field an option is of; null for any other thing and for a section of the Rules' own project.</summary>
        public long? WithinId { get; init; }

        /// <summary>The <paramref name="thing" /> with each of <paramref name="ids" />, none for null.</summary>
        public static IEnumerable<NamedThing> Each(RuleThing thing, params long?[] ids) => ids.OfType<long>().Select(id => new NamedThing(thing, id));
    }
}
