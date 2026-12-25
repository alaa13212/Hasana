using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Domain.Positions;
using Hasana.Domain.Rules;

namespace Hasana.Infrastructure.Extensions;

internal static class RuleExtensions
{
    /// <summary>Makes <paramref name="rule" /> do what <paramref name="form" />, which is complete, says from <paramref name="at" /> on.</summary>
    public static void Write(this Rule rule, RuleForm form, DateTimeOffset at)
    {
        rule.Name = form.Name.Trim();
        if (form.Trigger.ToTrigger() is { } trigger && trigger != rule.Trigger)
            rule.StartOn(trigger, at);

        rule.ConditionsText = FilterAddress.Write(form.Conditions);
        rule.RunOnSubtasks(form.CanRunOnSubtasks, at);
        rule.CanBeSetOffByRules = form.CanBeSetOffByRules;
        rule.Actions = form.Actions.Select(action => RuleAction.Of(action.ToEffect()!.Value)).ToList();
        PositionedList.Number(rule.Actions);
    }

    /// <summary>The ids of the projects the conditions and actions of <paramref name="rule" /> name.</summary>
    public static IEnumerable<long> ProjectIds(this RuleForm rule) =>
        (rule.Conditions?.NamedIds(FilterValueType.Project) ?? []).Concat(rule.Actions.Select(action => action.ProjectId).OfType<long>());

    /// <summary>The refusal that says what <paramref name="fault" /> is about.</summary>
    public static Refusal ToRefusal(this RuleFault fault) => fault.Part.Thing switch
    {
        RuleThing.Person when fault.Reason == RuleFaultReason.LeftTeam => Refusal.AssigneeNotInTeam,
        RuleThing.Person or RuleThing.Team when fault.Reason == RuleFaultReason.Retired => Refusal.TeamRetired,
        RuleThing.Section => Refusal.UnknownSection,
        RuleThing.Person => Refusal.UnknownPerson,
        RuleThing.Team => Refusal.UnknownTeam,
        RuleThing.Field => Refusal.UnknownField,
        RuleThing.Option => Refusal.UnknownOption,
        RuleThing.Tag => Refusal.UnknownTag,
        RuleThing.Project => Refusal.UnknownProject,
        RuleThing.Role => Refusal.UnknownTemplateRole,
        RuleThing.Form => Refusal.UnknownForm,
        _ => throw new InvalidOperationException($"No trigger or action names a {fault.Part.Thing}."),
    };
}
