using Hasana.Application.Extensions;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Domain.Names;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Localisation;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>What starts a Rule, as one sentence, and the names and reasons shown beside it.</summary>
public static class RuleText
{
    /// <summary>The sentence for <paramref name="trigger" /> of a saved Rule, what it names told as removed or private when <paramref name="choices" /> lack it.</summary>
    public static RenderFragment Sentence(this IStringLocalizer<Strings> localizer, RuleTrigger trigger, RuleChoices choices) =>
        (trigger is { Kind: RuleTriggerKind.MovedToSection, Choice: RuleTriggerChoice.Chosen } && choices.Sections.NameOf(trigger.SectionId) is null
            ? new RulePhrase("RuleTriggerSectionRemoved")
            : localizer.Named(trigger, choices) ?? localizer.Drafted(RuleTriggerForm.From(trigger), choices)).Shown(localizer);

    /// <summary>The sentence for a trigger being chosen, which asks for what is still to choose.</summary>
    public static RenderFragment Draft(this IStringLocalizer<Strings> localizer, RuleTriggerForm trigger, RuleChoices choices) => localizer.Drafted(trigger, choices).Shown(localizer);

    /// <summary>A name for a Rule that says what starts it and what it does first, as far as either is chosen; empty while neither is.</summary>
    public static string NameFor(this IStringLocalizer<Strings> localizer, RuleForm rule, RuleChoices choices)
    {
        RulePhrase? trigger = rule.Trigger.IsComplete ? localizer.Drafted(rule.Trigger, choices) : null;
        RulePhrase? action = rule.Actions is [{ IsComplete: true } first, ..] ? localizer.Drafted(first, choices) : null;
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

    /// <summary>The words for something the reader knows no name of: removed when it has no <paramref name="id" /> left, else private.</summary>
    internal static RulePhrase WhyUnnamed(long? id) => new(id is null ? "RuleSomethingRemoved" : "RuleSomethingPrivate");

    /// <summary>The name of <paramref name="status" /> within a sentence.</summary>
    internal static RulePhrase Words(WorkStatus status) => new(EnumStringExtensions.KeyOf(status));

    private static RulePhrase Drafted(this IStringLocalizer<Strings> localizer, RuleTriggerForm trigger, RuleChoices choices) => trigger switch
    {
        { Kind: null } => new RulePhrase("RuleTriggerToChoose"),
        { Choice: RuleTriggerChoice.Chosen, Kind: RuleTriggerKind.MovedToSection } when choices.Sections.NameOf(trigger.SectionId) is { } section => new RulePhrase("RuleTriggerMovedTo", section),
        { Choice: RuleTriggerChoice.Chosen, Status: { } status } => new RulePhrase("RuleTriggerStatusIs", Words(status)),
        { IsComplete: true } when localizer.Named(trigger.ToTrigger()!.Value, choices) is { } named => named,
        _ => new RulePhrase(KeyOf(trigger.Kind.Value, trigger.Kind.Value.HasOneEntry() ? RuleTriggerChoice.Any : trigger.Choice)),
    };

    /// <summary>The sentence of a trigger that names a person, team, field, Tag or date; null for another.</summary>
    private static RulePhrase? Named(this IStringLocalizer<Strings> localizer, RuleTrigger trigger, RuleChoices choices) =>
        (trigger.Kind, trigger.Choice) switch
        {
            (RuleTriggerKind.AssignedToPerson, RuleTriggerChoice.Chosen) =>
                new RulePhrase("RuleTriggerAssignedTo", (object?)choices.People.NameOf(trigger.PersonId) ?? WhyUnnamed(trigger.PersonId)),
            (RuleTriggerKind.AssignedToTeam, RuleTriggerChoice.Chosen) => new RulePhrase("RuleTriggerAssignedTo", TeamName(trigger.TeamId, choices)),
            (RuleTriggerKind.LandedInIntake, RuleTriggerChoice.Chosen) => new RulePhrase("RuleTriggerLandedInIntake", TeamName(trigger.TeamId, choices)),
            (RuleTriggerKind.TagAdded, RuleTriggerChoice.Chosen) => new RulePhrase("RuleTriggerTagAdded", TagName(trigger.TagId, choices)),
            (RuleTriggerKind.TagRemoved, RuleTriggerChoice.Chosen) => new RulePhrase("RuleTriggerTagRemoved", TagName(trigger.TagId, choices)),
            (RuleTriggerKind.FieldChanged, RuleTriggerChoice.Chosen) => new RulePhrase("RuleTriggerFieldChosen", FieldName(trigger.FieldId, choices),
                OptionName((trigger.FieldId, trigger.OptionId), choices)),
            (RuleTriggerKind.FieldChanged, _) => new RulePhrase("RuleTriggerField" + trigger.Choice, FieldName(trigger.FieldId, choices)),
            (RuleTriggerKind.DateChanged, _) when trigger.Date is { } date => new RulePhrase("RuleTriggerDate" + trigger.Choice, InPhrase(date)),
            (RuleTriggerKind.DateComing, _) when trigger is { Date: { } date, Day: { } day } => localizer.Coming(date, day),
            _ => null,
        };

    private static RulePhrase Coming(this IStringLocalizer<Strings> localizer, RuleDate date, RuleDay day)
    {
        string days = localizer.CountInPhrase(day);
        return day.Offset switch
        {
            0 => new RulePhrase("RuleTriggerDateComes", InPhrase(date)),
            < 0 => new RulePhrase("RuleTriggerBeforeDate", days, InPhrase(date)),
            _ => new RulePhrase("RuleTriggerAfterDate", days, InPhrase(date)),
        };
    }

    /// <summary>How many days <paramref name="day" /> is from the one it is counted from, as said within a sentence.</summary>
    internal static string CountInPhrase(this IStringLocalizer<Strings> localizer, RuleDay day)
    {
        int count = Math.Abs(day.Offset);
        return day.Unit == RuleDayUnit.WorkingDays ? localizer.WorkingDaysInPhrase(count) : localizer.DaysInPhrase(count);
    }

    /// <summary>The name of <paramref name="date" /> within a sentence.</summary>
    internal static RulePhrase InPhrase(RuleDate date) => new(EnumStringExtensions.KeyOf(date) + "InPhrase");

    /// <summary>The words for the team with <paramref name="teamId" />, or that it was removed or is private.</summary>
    internal static RulePhrase TeamName(long? teamId, RuleChoices choices) => choices.Teams.NameOf(teamId) is { } name ? new RulePhrase("RuleTheTeam", name) : WhyUnnamed(teamId);

    /// <summary>The words for the Tag with <paramref name="tagId" />: its name, that it was removed, or, for one the reader knows no name of, that the project does not list it.</summary>
    internal static RulePhrase TagName(long? tagId, RuleChoices choices) =>
        choices.Tags.NameOf(tagId) is { } name ? new RulePhrase("RuleTheTag", name) : new RulePhrase(tagId is null ? "RuleSomethingRemoved" : "RuleTagOffList");

    /// <summary>The words for the Custom field with <paramref name="fieldId" />, or that it was removed or is private.</summary>
    internal static RulePhrase FieldName(long? fieldId, RuleChoices choices) => choices.Fields.NameOf(fieldId) is { } name ? new RulePhrase("RuleTheField", name) : WhyUnnamed(fieldId);

    /// <summary>The words for an option of a Custom field, or that it was removed or is private.</summary>
    internal static RulePhrase OptionName((long? FieldId, long? OptionId) option, RuleChoices choices) =>
        choices.Fields.FirstOrDefault(field => field.Id == option.FieldId)?.Options.NameOf(option.OptionId) is { } name ? new RulePhrase("RuleQuoted", name) : WhyUnnamed(option.OptionId);
}
