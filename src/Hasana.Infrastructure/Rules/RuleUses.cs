using Hasana.Application.Filtering;
using Hasana.Application.Rules;
using Hasana.Domain.Comments;
using Hasana.Domain.Rules;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Rules;

/// <summary>Lists what Rules name.</summary>
internal static class RuleUses
{
    /// <summary>Everything <paramref name="rule" />, read with its actions and seats, names, step by step.</summary>
    public static IReadOnlyList<RuleUse> Of(Rule rule, CancellationToken cancellationToken) =>
    [
        .. InTrigger(rule),
        .. (RuleFilter.Read(rule.ConditionsText)?.AllConditions() ?? []).SelectMany(condition => InCondition(condition, rule.ProjectId)).Distinct(),
        .. rule.Actions.OrderBy(action => action.Position).SelectMany(action => InAction(action, rule, cancellationToken).Distinct()),
    ];

    private static IEnumerable<RuleUse> InTrigger(Rule rule)
    {
        RuleTrigger trigger = rule.Trigger;
        RuleUse any = new(rule.ProjectId, RulePart.Of(RuleStepKind.Trigger));
        return
        [
            .. any.Each(RuleThing.Section, [trigger.SectionId]).Select(use => use with { WithinId = rule.ProjectId }),
            .. any.Each(RuleThing.Person, [trigger.PersonId]),
            .. any.Each(RuleThing.Team, [trigger.TeamId]),
            .. any.Each(RuleThing.Field, [trigger.FieldId]),
            .. any.Each(RuleThing.Option, [trigger.OptionId]).Select(use => use with { WithinId = trigger.FieldId }),
            .. any.Each(RuleThing.Tag, [trigger.TagId]),
        ];
    }

    private static IEnumerable<RuleUse> InCondition(FilterCondition condition, long projectId)
    {
        RuleUse any = new(projectId, RulePart.Of(RuleStepKind.Conditions));
        if (condition.Field != FilterField.CustomField)
        {
            return ThingOf(FilterFields.ShapeOf(condition).ValueType) is { } thing
                ? any.Each(thing, condition.NamedIds().Select(id => (long?)id)).Select(use => use with { WithinId = thing == RuleThing.Section ? projectId : null })
                : [];
        }

        IEnumerable<RuleUse> field = any.Each(RuleThing.Field, [condition.FieldId ?? 0]).Select(use => use with { WrittenName = condition.CustomName });
        return condition.OptionIds is null
            ? field
            : field.Concat(condition.Values.SelectMany(value => any.Each(RuleThing.Option, [condition.OptionIdOf(value) ?? 0]).Select(use => use with { WithinId = condition.FieldId, WrittenName = value })));
    }

    private static IEnumerable<RuleUse> InAction(RuleAction action, Rule rule, CancellationToken cancellationToken)
    {
        RuleEffect effect = action.Effect;
        RuleUse any = new(rule.ProjectId, RulePart.Of(RuleStepKind.Action, action.Position));
        IReadOnlyList<RuleNewTask> tasks = effect.NewTasks?.Tasks ?? [];
        IReadOnlyList<MentionLink> mentions = effect.Comment?.Mentions(cancellationToken) ?? [];
        return
        [
            .. any.Each(RuleThing.Project, [effect.ProjectId]),
            .. any.Each(RuleThing.Section, [effect.SectionId]).Select(use => use with { WithinId = effect.ProjectId ?? rule.ProjectId }),
            .. any.Each(RuleThing.Field, [effect.FieldId]),
            .. any.Each(RuleThing.Option, [effect.Value?.OptionId]).Select(use => use with { WithinId = effect.FieldId }),
            .. any.Each(RuleThing.Tag, [effect.TagId]),
            .. any.Each(RuleThing.Person, tasks.Select(task => task.PersonId).Prepend(effect.PersonId))
                .Select(use => use with { IsAssigned = true, SeatTeamId = rule.Seats.Find(seat => seat.PersonId == use.Part.Id)?.TeamId }),
            .. any.Each(RuleThing.Team, tasks.Select(task => task.TeamId).Prepend(effect.TeamId)),
            .. any.Each(RuleThing.Person, effect.People?.Ids.Select(id => (long?)id) ?? []),
            .. any.Each(RuleThing.Person, IdsOf(mentions, MentionKind.Person)),
            .. any.Each(RuleThing.Team, IdsOf(mentions, MentionKind.Team)),
        ];
    }

    private static IEnumerable<long?> IdsOf(IReadOnlyList<MentionLink> mentions, MentionKind kind) => mentions.Where(mention => mention.Kind == kind).Select(mention => (long?)mention.Id);

    private static RuleThing? ThingOf(FilterValueType type) => type switch
    {
        FilterValueType.Person => RuleThing.Person,
        FilterValueType.Team => RuleThing.Team,
        FilterValueType.Project => RuleThing.Project,
        FilterValueType.Section => RuleThing.Section,
        FilterValueType.Tag => RuleThing.Tag,
        FilterValueType.Task => RuleThing.Task,
        _ => null,
    };
}
