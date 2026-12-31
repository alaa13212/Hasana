using Hasana.Application.Filtering;
using Hasana.Application.Rules;
using Hasana.Domain.Comments;
using Hasana.Domain.Reviews;
using Hasana.Domain.Rules;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Rules;

/// <summary>Lists what Rules name.</summary>
internal static class RuleUses
{
    /// <summary>Everything <paramref name="rule" />, read with its actions and seats, names, step by step.</summary>
    public static IReadOnlyList<RuleUse> Of(Rule rule, CancellationToken cancellationToken)
    {
        RuleFilters filters = RuleFilters.Of(rule);
        return
        [
            .. InTrigger(rule),
            .. InConditions(filters.OnlyIf, new RuleUse(rule.Holder, RulePart.Of(RuleStepKind.Conditions))),
            .. filters.OfBranches.OrderBy(branch => branch.Key).SelectMany(branch => InConditions(branch.Value, new RuleUse(rule.Holder, RulePart.OfBranch(branch.Key)))),
            .. rule.Actions.OrderBy(action => action.Position).SelectMany(action => InAction(action, rule, cancellationToken).Distinct()),
        ];
    }

    /// <summary>Each thing with an id that <paramref name="rule" />, read with its actions and seats, names, with whether its trigger or a condition, one of a Branch included, does.</summary>
    public static IReadOnlyDictionary<(RuleThing Thing, long Id), bool> ThingsOf(Rule rule, CancellationToken cancellationToken) =>
        Of(rule, cancellationToken).Where(use => use.Part.Id != 0).GroupBy(use => (use.Part.Thing, use.Part.Id), use => use.Part.Step != RuleStepKind.Action)
            .ToDictionary(named => named.Key, named => named.Contains(true));

    /// <summary>The Custom fields that conditions of <paramref name="rule" /> and its Branches ask for by name; none for one of a project.</summary>
    public static IReadOnlyCollection<NamedField> FieldNamesOf(Rule rule) => rule.Holder.IsProject ? [] : FieldNamesOf(FilterGroup.Together(RuleFilters.Of(rule).All));

    /// <summary>The Custom fields that <paramref name="conditions" /> of a Rule of an Intake or a person ask for by name.</summary>
    public static IReadOnlyCollection<NamedField> FieldNamesOf(FilterGroup conditions) =>
        conditions.AllConditions().Where(condition => condition is { Field: FilterField.CustomField, CustomName: not null, CustomKind: not null })
            .Select(condition => new NamedField(condition.CustomName!, condition.CustomKind!.Value)).ToHashSet();

    private static IEnumerable<RuleUse> InTrigger(Rule rule)
    {
        RuleTrigger trigger = rule.Trigger;
        RuleUse any = new(rule.Holder, RulePart.Of(RuleStepKind.Trigger));
        return
        [
            .. any.Each(RuleThing.Section, [trigger.SectionId]).Select(use => use with { WithinId = rule.Holder.ProjectId }),
            .. any.Each(RuleThing.Person, [trigger.PersonId]),
            .. any.Each(RuleThing.Team, [trigger.TeamId]),
            .. any.Each(RuleThing.Role, [trigger.RoleId]),
            .. any.Each(RuleThing.Field, [trigger.FieldId]),
            .. any.Each(RuleThing.Option, [trigger.OptionId]).Select(use => use with { WithinId = trigger.FieldId }),
            .. any.Each(RuleThing.Tag, [trigger.TagId]),
            .. any.Each(RuleThing.Form, [trigger.FormId]),
        ];
    }

    private static IEnumerable<RuleUse> InConditions(FilterGroup? conditions, RuleUse any) => (conditions?.AllConditions() ?? []).SelectMany(condition => InCondition(condition, any)).Distinct();

    private static IEnumerable<RuleUse> InCondition(FilterCondition condition, RuleUse any)
    {
        RuleHolder holder = any.Holder;
        if (condition.Field != FilterField.CustomField)
        {
            return RuleThings.NamedBy(FilterFields.ShapeOf(condition).ValueType) is { } thing
                ? any.Each(thing, condition.NamedIds().Select(id => (long?)id)).Select(use => use with { WithinId = thing == RuleThing.Section ? holder.ProjectId : null })
                    .Concat(any.Each(RuleThing.Role, condition.NamedRoleIds().Select(id => (long?)id)))
                : [];
        }

        if (!holder.IsProject)
            return any.Each(RuleThing.Field, [0]).Select(use => use with { WrittenName = condition.CustomName, WrittenKind = condition.CustomKind });

        IEnumerable<RuleUse> field = any.Each(RuleThing.Field, [condition.FieldId ?? 0]).Select(use => use with { WrittenName = condition.CustomName });
        return condition.OptionIds is null
            ? field
            : field.Concat(condition.Values.SelectMany(value => any.Each(RuleThing.Option, [condition.OptionIdOf(value) ?? 0]).Select(use => use with { WithinId = condition.FieldId, WrittenName = value })));
    }

    private static IEnumerable<RuleUse> InAction(RuleAction action, Rule rule, CancellationToken cancellationToken)
    {
        RuleEffect effect = action.Effect;
        RuleUse any = new(rule.Holder, RulePart.Of(RuleStepKind.Action, action.Position));
        IReadOnlyList<RuleNewTask> tasks = effect.NewTasks?.Tasks ?? [];
        IReadOnlyList<ExpectedDeliverableValues> expected = effect.Expected?.Items ?? [];
        IReadOnlyList<MentionLink> mentions = effect.Comment?.Mentions(cancellationToken) ?? [];
        return
        [
            .. any.Each(RuleThing.Project, [effect.ProjectId]),
            .. rule.Holder.IsPerson
                ? any.Each(RuleThing.MyTaskSection, [effect.SectionId])
                : any.Each(RuleThing.Section, [effect.SectionId]).Select(use => use with { WithinId = effect.ProjectId ?? rule.Holder.ProjectId }),
            .. any.Each(RuleThing.Field, [effect.FieldId]),
            .. any.Each(RuleThing.Option, [effect.Value?.OptionId]).Select(use => use with { WithinId = effect.FieldId }),
            .. any.Each(RuleThing.Tag, [effect.TagId]),
            .. any.Each(RuleThing.Person, tasks.Select(task => task.PersonId).Prepend(effect.PersonId))
                .Select(use => use with { IsAssigned = true, Seat = rule.Seats.Find(seat => seat.PersonId == use.Part.Id) }),
            .. any.Each(RuleThing.Team, tasks.Select(task => task.TeamId).Prepend(effect.TeamId)),
            .. any.Each(RuleThing.Role, effect.RoleIds.Select(id => (long?)id)),
            .. any.Each(RuleThing.Person, effect.People?.Ids.Select(id => (long?)id) ?? []),
            .. any.Each(RuleThing.Person, expected.Select(item => item.Approver?.PersonId)),
            .. any.Each(RuleThing.Team, expected.Select(item => item.Approver?.TeamId)),
            .. any.Each(RuleThing.DeliverableKind, expected.Select(item => item.KindId)),
            .. any.Each(RuleThing.Person, IdsOf(mentions, MentionKind.Person)),
            .. any.Each(RuleThing.Team, IdsOf(mentions, MentionKind.Team)),
        ];
    }

    private static IEnumerable<long?> IdsOf(IReadOnlyList<MentionLink> mentions, MentionKind kind) => mentions.Where(mention => mention.Kind == kind).Select(mention => (long?)mention.Id);
}
