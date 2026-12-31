using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Domain.Positions;
using Hasana.Domain.Reviews;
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
        List<WrittenBranch> branches = Written(form.Branches);
        rule.Branches = RuleBranches.Of(branches.Select(written => written.Branch).ToList());
        rule.Actions = form.Actions.Select(action => RuleAction.Of(action.ToEffect()!.Value, branchPosition: null))
            .Concat(branches.SelectMany(written => written.Form.Actions.Select(action => RuleAction.Of(action.ToEffect()!.Value, written.Branch.Position)))).ToList();
        PositionedList.Number(rule.Actions);
    }

    /// <summary>A Rule that narrows its tasks as <paramref name="form" /> says and does nothing.</summary>
    public static Rule ToRuleWithoutActions(this RuleForm form) =>
        new() { Holder = form.Holder, ConditionsText = FilterAddress.Write(form.Conditions), Branches = RuleBranches.Of(Written(form.Branches).Select(written => written.Branch).ToList()) };

    /// <summary>The ids of the projects the conditions and actions of <paramref name="rule" /> name.</summary>
    public static IEnumerable<long> ProjectIds(this RuleForm rule) =>
        rule.AllConditions().SelectMany(conditions => conditions.NamedIds(FilterValueType.Project)).Concat(rule.AllActions.Select(action => action.ProjectId).OfType<long>());

    /// <summary>The Expected deliverables of <paramref name="effects" /> that name a kind or an approver none of <paramref name="held" /> does, each without those that one does.</summary>
    public static IReadOnlyList<ExpectedDeliverableValues> ExpectedBut(this IEnumerable<RuleEffect> effects, IEnumerable<RuleEffect> held)
    {
        List<ExpectedDeliverableValues> kept = held.SelectMany(effect => effect.Expected?.Items ?? []).ToList();
        (HashSet<long?> kindIds, HashSet<ExpectedApprover?> approvers) = (kept.Select(item => item.KindId).ToHashSet(), kept.Select(item => item.Approver).ToHashSet());
        return effects.SelectMany(effect => effect.Expected?.Items ?? [])
            .Select(item => item with { KindId = kindIds.Contains(item.KindId) ? null : item.KindId, Approver = approvers.Contains(item.Approver) ? null : item.Approver })
            .Where(item => item is not { KindId: null, Approver: null }).ToList();
    }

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
        RuleThing.DeliverableKind => Refusal.UnknownDeliverableKind,
        _ => throw new InvalidOperationException($"No trigger or action names a {fault.Part.Thing}."),
    };

    /// <summary>The Branches of <paramref name="set" />, with all in them, read from the top.</summary>
    private static List<WrittenBranch> Written(IEnumerable<RuleBranchForm> set)
    {
        List<WrittenBranch> written = [];
        Add(set, null);
        return written;

        void Add(IEnumerable<RuleBranchForm> branches, int? parentPosition)
        {
            foreach (RuleBranchForm form in branches)
            {
                int position = written.Count + 1;
                written.Add(new WrittenBranch(form, new RuleBranch(position, parentPosition, form.IsOtherwise ? null : FilterAddress.Write(form.Conditions))
                {
                    Id = written.Exists(other => other.Branch.Id == form.Id) ? Guid.NewGuid() : form.Id,
                }));
                Add(form.Branches, position);
            }
        }
    }

    /// <summary>A Branch and the answers it is written from.</summary>
    private readonly record struct WrittenBranch(RuleBranchForm Form, RuleBranch Branch);
}
