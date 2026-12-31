using Hasana.Application.Extensions;
using Hasana.Application.Reviews;
using Hasana.Application.Rules;
using Hasana.Domain.Reviews;
using Hasana.Domain.Rules;
using Hasana.Server.Client.Localisation;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>The words for the Expected deliverables that a Rule adds.</summary>
public static class RuleExpectedText
{
    /// <summary>How <paramref name="item" /> shows while the Rule is changed, what it names told as removed or private when <paramref name="choices" /> lack it.</summary>
    public static ExpectedDeliverableView ViewOf(this IStringLocalizer<Strings> localizer, RuleExpectedForm item, RuleChoices choices) => ExpectedDeliverableView.InRule(item.ToValues(),
        (item.KindId is { } kindId ? KindOf(kindId, choices) ?? DeliverableKindSummary.Unknown(kindId, localizer.KindWords(kindId, choices).Plain(localizer)) : null,
        item.Approver is { } approver ? localizer.ApproverOf(approver, choices) : null));

    /// <summary>What a tried task would get from the action of <paramref name="addition" />, or why it would get nothing.</summary>
    public static RenderFragment Tried(this IStringLocalizer<Strings> localizer, RuleTrialAddition addition) => (addition switch
    {
        { SkippedFor: { } reason } => new RulePhrase("RuleTrySkips", new RulePhrase(localizer.ReasonOf(reason).Name)),
        { Added.Count: 0, HasLeftOut: true } => new RulePhrase("RuleTryAddsNoneFull", ExpectedDeliverable.MAX_PER_TASK),
        { Added.Count: 0 } => new RulePhrase("RuleTryAddsNone"),
        { HasLeftOut: true } => new RulePhrase("RuleTryAddsSome", localizer.NamesOf(addition), ExpectedDeliverable.MAX_PER_TASK),
        _ => new RulePhrase("RuleTryAdds", localizer.NamesOf(addition)),
    }).Shown(localizer);

    /// <summary>The words for <paramref name="item" />: what it goes by, its kind and who approves it.</summary>
    internal static RulePhrase ExpectedPhrase(this IStringLocalizer<Strings> localizer, ExpectedDeliverableValues item, RuleChoices choices)
    {
        RulePhrase? kind = item.KindId is { } kindId ? localizer.KindWords(kindId, choices) : null;
        List<object> details = new();
        if (kind is not null && item.Name.Length > 0)
            details.Add(kind);

        if (item.Approver is { } approver)
            details.Add(ApproverPhrase(approver, choices));

        RulePhrase name = item.Name.Length > 0 || kind is null ? new RulePhrase("RuleQuoted", item.Name) : kind;
        return details.Count == 0 ? name : new RulePhrase("RuleNewTaskWith", name, RuleActionText.Joined(details));
    }

    private static object NamesOf(this IStringLocalizer<Strings> localizer, RuleTrialAddition addition) =>
        RuleActionText.Joined(addition.Added.Select(name => new RulePhrase("RuleQuoted", localizer.ExpectedName(name))));

    private static DeliverableKindSummary? KindOf(long kindId, RuleChoices choices) => choices.FaultWith(RuleThing.DeliverableKind, kindId) is not null
        ? null
        : choices.Kinds.Concat(choices.Expected.Kinds.Select(DeliverableKindSummary.From)).FirstOrDefault(kind => kind.Id == kindId);

    private static RulePhrase KindWords(this IStringLocalizer<Strings> localizer, long kindId, RuleChoices choices) =>
        KindOf(kindId, choices) is { } kind ? new RulePhrase("RuleQuoted", localizer.KindName(kind.Carries, kind.Name))
        : choices.FaultWith(RuleThing.DeliverableKind, kindId)?.Told() ?? new RulePhrase("RuleSomethingPrivate");

    private static ExpectedApproverView ApproverOf(this IStringLocalizer<Strings> localizer, ExpectedApprover approver, RuleChoices choices)
    {
        if (GoneOf(approver, choices) is { } gone)
            return ExpectedApproverView.Gone(approver, gone.Name ?? localizer["RuleSomethingRemoved"]);

        return choices.Expected.Find(approver) ?? ExpectedApproverView.Known(approver, NameOf(approver, choices) ?? (approver.Id is null ? string.Empty : localizer["RuleSomethingPrivate"]));
    }

    private static RulePhrase ApproverPhrase(ExpectedApprover approver, RuleChoices choices) => approver.Kind switch
    {
        ExpectedApproverKind.Asker => new RulePhrase("RuleExpectedApprovedByAsker"),
        ExpectedApproverKind.Somebody => new RulePhrase("ApproverPickedAtHandOver"),
        _ => new RulePhrase("RuleExpectedApprovedBy", approver.Kind switch
        {
            _ when GoneOf(approver, choices) is { } gone => gone.Told(),
            ExpectedApproverKind.Team => RuleText.TeamName(approver.Id, choices),
            ExpectedApproverKind.Role => RuleText.RoleName(approver.Id!.Value, choices),
            _ => NameOf(approver, choices) ?? (object)new RulePhrase("RuleSomethingRemoved"),
        }),
    };

    private static string? NameOf(ExpectedApprover approver, RuleChoices choices) => approver.Kind switch
    {
        ExpectedApproverKind.Person => choices.Expected.Find(approver)?.Name ?? choices.People.NameOf(approver.Id),
        ExpectedApproverKind.Team => choices.Teams.NameOf(approver.Id),
        ExpectedApproverKind.Role => choices.Roles.NameOf(approver.Id),
        _ => null,
    };

    /// <summary>Why the Rule cannot have <paramref name="approver" /> approve; null when it can. That a person cannot be assigned tasks is no reason.</summary>
    private static RuleFault? GoneOf(ExpectedApprover approver, RuleChoices choices) => approver.Kind switch
    {
        ExpectedApproverKind.Person => choices.FaultWith(RuleThing.Person, approver.Id) is { Reason: not (RuleFaultReason.LeftTeam or RuleFaultReason.Retired) } gone ? gone : null,
        ExpectedApproverKind.Team => choices.FaultWith(RuleThing.Team, approver.Id),
        ExpectedApproverKind.Role => choices.FaultWith(RuleThing.Role, approver.Id),
        _ => null,
    };
}
