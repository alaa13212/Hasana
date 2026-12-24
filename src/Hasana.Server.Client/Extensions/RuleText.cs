using Hasana.Application.Extensions;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Domain.Names;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Localisation;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>What starts a Rule and what it does, each as one sentence.</summary>
public static class RuleText
{
    /// <summary>The sentence for <paramref name="trigger" /> of a saved Rule, what it names told as removed or private when <paramref name="choices" /> lack it.</summary>
    public static RenderFragment Sentence(this IStringLocalizer<Strings> localizer, RuleTrigger trigger, RuleChoices choices) =>
        (trigger is { Kind: RuleTriggerKind.MovedToSection, Choice: RuleTriggerChoice.Chosen } && choices.Sections.NameOf(trigger.SectionId) is null
            ? new RulePhrase("RuleTriggerSectionRemoved")
            : localizer.Named(trigger, choices) ?? localizer.Drafted(RuleTriggerForm.From(trigger), choices)).Shown(localizer);

    /// <summary>The sentence for <paramref name="action" /> of a saved Rule, its section named from <paramref name="choices" /> or told as removed.</summary>
    public static RenderFragment Sentence(this IStringLocalizer<Strings> localizer, RuleEffect action, RuleChoices choices) =>
        (action.Kind == RuleActionKind.MoveToSection && choices.Sections.NameOf(action.SectionId) is null
            ? new RulePhrase("RuleActionSectionRemoved")
            : Drafted(RuleActionForm.From(action), choices)).Shown(localizer);

    /// <summary>The sentence for a trigger being chosen, which asks for what is still to choose.</summary>
    public static RenderFragment Draft(this IStringLocalizer<Strings> localizer, RuleTriggerForm trigger, RuleChoices choices) => localizer.Drafted(trigger, choices).Shown(localizer);

    /// <summary>The sentence for an action being chosen, which asks for what is still to choose.</summary>
    public static RenderFragment Draft(this IStringLocalizer<Strings> localizer, RuleActionForm action, RuleChoices choices) => Drafted(action, choices).Shown(localizer);

    /// <summary>A name for a Rule that says what starts it and what it does first, as far as either is chosen; empty while neither is.</summary>
    public static string NameFor(this IStringLocalizer<Strings> localizer, RuleForm rule, RuleChoices choices)
    {
        RulePhrase? trigger = rule.Trigger.IsComplete ? localizer.Drafted(rule.Trigger, choices) : null;
        RulePhrase? action = rule.Actions is [{ IsComplete: true } first, ..] ? Drafted(first, choices) : null;
        RulePhrase? name = trigger is not null && action is not null ? new RulePhrase("RuleMadeName", trigger, action) : trigger ?? action;
        return name?.Plain(localizer).CutTo(DisplayName.MAX_LENGTH) ?? string.Empty;
    }

    /// <summary>The name of a copy of the Rule called <paramref name="name" />, which is shortened when the words for a copy leave it no room.</summary>
    public static string CopyNameOf(this IStringLocalizer<Strings> localizer, string name)
    {
        int room = DisplayName.MAX_LENGTH - localizer.OptionText(new OptionWords("RuleCopyName", string.Empty)).Length;
        return localizer.OptionText(new OptionWords("RuleCopyName", name.CutTo(room)));
    }

    /// <summary>Why a run skipped an action; only that it did for null, a reason the reader may not know.</summary>
    public static string SkippedFor(this IStringLocalizer<Strings> localizer, Refusal? reason)
    {
        if (reason is not { } refusal)
            return localizer["RuleActionSkipped"];

        LocalizedString words = localizer["RuleSkipped" + refusal];
        return localizer["RuleActionSkippedFor", words.ResourceNotFound ? localizer.Name(refusal) : words.Value];
    }

    /// <summary>When the action at <paramref name="place" />, counting from 0, comes among <paramref name="count" />: "Then", numbered when there are several.</summary>
    public static string OrderOf(this IStringLocalizer<Strings> localizer, int place, int count) => count == 1 ? localizer["RuleThen"] : localizer["RuleThenNumber", place + 1];

    /// <summary>The key of the words that offer a trigger to choose.</summary>
    public static string KeyOf(RuleTriggerKind kind, RuleTriggerChoice choice) => EnumStringExtensions.KeyOf(kind) + choice;

    /// <summary>Whether the triggers of the kind are offered as one, whose choice is made beside what it names.</summary>
    public static bool HasOneEntry(this RuleTriggerKind kind) => kind is RuleTriggerKind.FieldChanged or RuleTriggerKind.DateChanged or RuleTriggerKind.DateComing;

    /// <summary>The key of the words for <paramref name="choice" /> of a change of a field or date.</summary>
    public static string ChangeKeyOf(RuleTriggerChoice choice) => "RuleChange" + choice;

    private static RulePhrase Drafted(this IStringLocalizer<Strings> localizer, RuleTriggerForm trigger, RuleChoices choices) => trigger switch
    {
        { Kind: null } => new RulePhrase("RuleTriggerToChoose"),
        { Choice: RuleTriggerChoice.Chosen, Kind: RuleTriggerKind.MovedToSection } when choices.Sections.NameOf(trigger.SectionId) is { } section => new RulePhrase("RuleTriggerMovedTo", section),
        { Choice: RuleTriggerChoice.Chosen, Status: { } status } => new RulePhrase("RuleTriggerStatusIs", Words(status)),
        { IsComplete: true } when localizer.Named(trigger.ToTrigger()!.Value, choices) is { } named => named,
        _ => new RulePhrase(KeyOf(trigger.Kind.Value, trigger.Kind.Value.HasOneEntry() ? RuleTriggerChoice.Any : trigger.Choice)),
    };

    private static RulePhrase Drafted(RuleActionForm action, RuleChoices choices) => action switch
    {
        { Kind: null } => new RulePhrase("RuleActionToChoose"),
        { Kind: RuleActionKind.MoveToSection } when choices.Sections.NameOf(action.SectionId) is { } section => new RulePhrase("RuleActionMoveTo", section),
        { Status: { } status } => new RulePhrase("RuleActionSetTo", Words(status)),
        _ => new RulePhrase(EnumStringExtensions.KeyOf(action.Kind.Value)),
    };

    /// <summary>The sentence of a trigger that names a person, team, field, Tag or date; null for another.</summary>
    private static RulePhrase? Named(this IStringLocalizer<Strings> localizer, RuleTrigger trigger, RuleChoices choices)
    {
        CustomFieldSummary? field = choices.Fields.FirstOrDefault(item => item.Id == trigger.FieldId);
        return (trigger.Kind, trigger.Choice) switch
        {
            (RuleTriggerKind.AssignedToPerson, RuleTriggerChoice.Chosen) =>
                new RulePhrase("RuleTriggerAssignedTo", (object?)choices.People.NameOf(trigger.PersonId) ?? WhyUnnamed(trigger.PersonId)),
            (RuleTriggerKind.AssignedToTeam, RuleTriggerChoice.Chosen) => new RulePhrase("RuleTriggerAssignedTo", TeamName(trigger, choices)),
            (RuleTriggerKind.LandedInIntake, RuleTriggerChoice.Chosen) => new RulePhrase("RuleTriggerLandedInIntake", TeamName(trigger, choices)),
            (RuleTriggerKind.TagAdded, RuleTriggerChoice.Chosen) => new RulePhrase("RuleTriggerTagAdded", TagName(trigger, choices)),
            (RuleTriggerKind.TagRemoved, RuleTriggerChoice.Chosen) => new RulePhrase("RuleTriggerTagRemoved", TagName(trigger, choices)),
            (RuleTriggerKind.FieldChanged, RuleTriggerChoice.Chosen) => new RulePhrase("RuleTriggerFieldChosen", FieldName(trigger, field),
                field?.Options.NameOf(trigger.OptionId) is { } name ? new RulePhrase("RuleQuoted", name) : WhyUnnamed(trigger.OptionId)),
            (RuleTriggerKind.FieldChanged, _) => new RulePhrase("RuleTriggerField" + trigger.Choice, FieldName(trigger, field)),
            (RuleTriggerKind.DateChanged, _) when trigger.Date is { } date => new RulePhrase("RuleTriggerDate" + trigger.Choice, InPhrase(date)),
            (RuleTriggerKind.DateComing, _) when trigger is { Date: { } date, Day: { } day } => localizer.Coming(date, day),
            _ => null,
        };
    }

    private static RulePhrase Coming(this IStringLocalizer<Strings> localizer, RuleDate date, RuleDay day)
    {
        int count = Math.Abs(day.Offset);
        string days = day.Unit == RuleDayUnit.WorkingDays ? localizer.WorkingDaysInPhrase(count) : localizer.DaysInPhrase(count);
        return day.Offset switch
        {
            0 => new RulePhrase("RuleTriggerDateComes", InPhrase(date)),
            < 0 => new RulePhrase("RuleTriggerBeforeDate", days, InPhrase(date)),
            _ => new RulePhrase("RuleTriggerAfterDate", days, InPhrase(date)),
        };
    }

    private static RulePhrase InPhrase(RuleDate date) => new(EnumStringExtensions.KeyOf(date) + "InPhrase");

    private static RulePhrase TeamName(RuleTrigger trigger, RuleChoices choices) =>
        choices.Teams.NameOf(trigger.TeamId) is { } name ? new RulePhrase("RuleTheTeam", name) : WhyUnnamed(trigger.TeamId);

    /// <summary>The words for the trigger's Tag: its name, that it was removed, or, for one the reader knows no name of, that the project does not list it.</summary>
    private static RulePhrase TagName(RuleTrigger trigger, RuleChoices choices) =>
        choices.Tags.NameOf(trigger.TagId) is { } name ? new RulePhrase("RuleTheTag", name) : new RulePhrase(trigger.TagId is null ? "RuleSomethingRemoved" : "RuleTagOffList");

    private static RulePhrase FieldName(RuleTrigger trigger, CustomFieldSummary? field) => field?.Name is { } name ? new RulePhrase("RuleTheField", name) : WhyUnnamed(trigger.FieldId);

    /// <summary>The words for something the reader knows no name of: removed when it has no <paramref name="id" /> left, else private.</summary>
    private static RulePhrase WhyUnnamed(long? id) => new(id is null ? "RuleSomethingRemoved" : "RuleSomethingPrivate");

    private static RulePhrase Words(WorkStatus status) => new(EnumStringExtensions.KeyOf(status));
}
