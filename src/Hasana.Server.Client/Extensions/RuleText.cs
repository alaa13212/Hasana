using Hasana.Application.Rules;
using Hasana.Application.Tasks;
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
        trigger is { Kind: RuleTriggerKind.MovedToSection, Choice: RuleTriggerChoice.Chosen } && choices.Sections.NameOf(trigger.SectionId) is null
            ? localizer.WithUserText("RuleTriggerSectionRemoved")
            : localizer.Named(trigger, choices) ?? localizer.Draft(RuleTriggerForm.From(trigger), choices);

    /// <summary>The sentence for <paramref name="action" /> of a saved Rule, its section named from <paramref name="choices" /> or told as removed.</summary>
    public static RenderFragment Sentence(this IStringLocalizer<Strings> localizer, RuleEffect action, RuleChoices choices) =>
        action.Kind == RuleActionKind.MoveToSection && choices.Sections.NameOf(action.SectionId) is null
            ? localizer.WithUserText("RuleActionSectionRemoved")
            : localizer.Draft(RuleActionForm.From(action), choices);

    /// <summary>The sentence for a trigger being chosen, which asks for what is still to choose.</summary>
    public static RenderFragment Draft(this IStringLocalizer<Strings> localizer, RuleTriggerForm trigger, RuleChoices choices) => trigger switch
    {
        { Kind: null } => localizer.WithUserText("RuleTriggerToChoose"),
        { Choice: RuleTriggerChoice.Chosen, Kind: RuleTriggerKind.MovedToSection } when choices.Sections.NameOf(trigger.SectionId) is { } section =>
            localizer.WithUserText("RuleTriggerMovedTo", section),
        { Choice: RuleTriggerChoice.Chosen, Status: { } status } => localizer.WithUserText("RuleTriggerStatusIs", localizer.Words(status)),
        { IsComplete: true } when localizer.Named(trigger.ToTrigger()!.Value, choices) is { } named => named,
        _ => localizer.WithUserText(KeyOf(trigger.Kind.Value, trigger.Kind.Value.HasOneEntry() ? RuleTriggerChoice.Any : trigger.Choice)),
    };

    /// <summary>The sentence for an action being chosen, which asks for what is still to choose.</summary>
    public static RenderFragment Draft(this IStringLocalizer<Strings> localizer, RuleActionForm action, RuleChoices choices) => action switch
    {
        { Kind: null } => localizer.WithUserText("RuleActionToChoose"),
        { Kind: RuleActionKind.MoveToSection } when choices.Sections.NameOf(action.SectionId) is { } section => localizer.WithUserText("RuleActionMoveTo", section),
        { Status: { } status } => localizer.WithUserText("RuleActionSetTo", localizer.Words(status)),
        _ => localizer.WithUserText(EnumStringExtensions.KeyOf(action.Kind.Value)),
    };

    /// <summary>When the action at <paramref name="place" />, counting from 0, comes among <paramref name="count" />: "Then", numbered when there are several.</summary>
    public static string OrderOf(this IStringLocalizer<Strings> localizer, int place, int count) => count == 1 ? localizer["RuleThen"] : localizer["RuleThenNumber", place + 1];

    /// <summary>The key of the words that offer a trigger to choose.</summary>
    public static string KeyOf(RuleTriggerKind kind, RuleTriggerChoice choice) => EnumStringExtensions.KeyOf(kind) + choice;

    /// <summary>Whether the triggers of the kind are offered as one, whose choice is made beside what it names.</summary>
    public static bool HasOneEntry(this RuleTriggerKind kind) => kind is RuleTriggerKind.FieldChanged or RuleTriggerKind.DateChanged or RuleTriggerKind.DateComing;

    /// <summary>The key of the words for <paramref name="choice" /> of a change of a field or date.</summary>
    public static string ChangeKeyOf(RuleTriggerChoice choice) => "RuleChange" + choice;

    /// <summary>The sentence of a trigger that names a person, team, field, Tag or date; null for another.</summary>
    private static RenderFragment? Named(this IStringLocalizer<Strings> localizer, RuleTrigger trigger, RuleChoices choices)
    {
        CustomFieldSummary? field = choices.Fields.FirstOrDefault(item => item.Id == trigger.FieldId);
        return (trigger.Kind, trigger.Choice) switch
        {
            (RuleTriggerKind.AssignedToPerson, RuleTriggerChoice.Chosen) =>
                localizer.WithUserText("RuleTriggerAssignedTo", choices.People.FirstOrDefault(person => person.Id == trigger.PersonId)?.Name ?? localizer.WhyUnnamed(trigger.PersonId)),
            (RuleTriggerKind.AssignedToTeam, RuleTriggerChoice.Chosen) => localizer.WithUserText("RuleTriggerAssignedTo", localizer.TeamName(trigger, choices)),
            (RuleTriggerKind.LandedInIntake, RuleTriggerChoice.Chosen) => localizer.WithUserText("RuleTriggerLandedInIntake", localizer.TeamName(trigger, choices)),
            (RuleTriggerKind.TagAdded, RuleTriggerChoice.Chosen) => localizer.WithUserText("RuleTriggerTagAdded", localizer.TagName(trigger, choices)),
            (RuleTriggerKind.TagRemoved, RuleTriggerChoice.Chosen) => localizer.WithUserText("RuleTriggerTagRemoved", localizer.TagName(trigger, choices)),
            (RuleTriggerKind.FieldChanged, RuleTriggerChoice.Chosen) => localizer.WithUserText("RuleTriggerFieldChosen", localizer.FieldName(trigger, field),
                field?.Options.FirstOrDefault(option => option.Id == trigger.OptionId)?.Name is { } name ? localizer.WithUserText("RuleQuoted", name) : localizer.WhyUnnamed(trigger.OptionId)),
            (RuleTriggerKind.FieldChanged, _) => localizer.WithUserText("RuleTriggerField" + trigger.Choice, localizer.FieldName(trigger, field)),
            (RuleTriggerKind.DateChanged, _) when trigger.Date is { } date => localizer.WithUserText("RuleTriggerDate" + trigger.Choice, localizer.InPhrase(date)),
            (RuleTriggerKind.DateComing, _) when trigger is { Date: { } date, Day: { } day } => localizer.Coming(date, day),
            _ => null,
        };
    }

    private static RenderFragment Coming(this IStringLocalizer<Strings> localizer, RuleDate date, RuleDay day)
    {
        int count = Math.Abs(day.Offset);
        string days = day.Unit == RuleDayUnit.WorkingDays ? localizer.WorkingDaysInPhrase(count) : localizer.DaysInPhrase(count);
        return day.Offset switch
        {
            0 => localizer.WithUserText("RuleTriggerDateComes", localizer.InPhrase(date)),
            < 0 => localizer.WithUserText("RuleTriggerBeforeDate", days, localizer.InPhrase(date)),
            _ => localizer.WithUserText("RuleTriggerAfterDate", days, localizer.InPhrase(date)),
        };
    }

    private static LocalizedString InPhrase(this IStringLocalizer<Strings> localizer, RuleDate date) => localizer[EnumStringExtensions.KeyOf(date) + "InPhrase"];

    private static object TeamName(this IStringLocalizer<Strings> localizer, RuleTrigger trigger, RuleChoices choices) =>
        choices.Teams.FirstOrDefault(team => team.Id == trigger.TeamId)?.Name is { } name ? localizer.WithUserText("RuleTheTeam", name) : localizer.WhyUnnamed(trigger.TeamId);

    private static object TagName(this IStringLocalizer<Strings> localizer, RuleTrigger trigger, RuleChoices choices) =>
        choices.Tags.FirstOrDefault(tag => tag.Id == trigger.TagId)?.Name is { } name ? localizer.WithUserText("RuleTheTag", name) : localizer.WhyUnnamed(trigger.TagId);

    private static object FieldName(this IStringLocalizer<Strings> localizer, RuleTrigger trigger, CustomFieldSummary? field) => field?.Name is { } name ? localizer.WithUserText("RuleTheField", name) : localizer.WhyUnnamed(trigger.FieldId);

    /// <summary>The words for something the reader knows no name of: removed when it has no <paramref name="id" /> left, else private.</summary>
    private static object WhyUnnamed(this IStringLocalizer<Strings> localizer, long? id) => localizer[id is null ? "RuleSomethingRemoved" : "RuleSomethingPrivate"];

    /// <summary>The name of the section with <paramref name="sectionId" />; null when it is none of <paramref name="sections" />.</summary>
    private static string? NameOf(this IReadOnlyList<RuleSection> sections, long? sectionId) => sections.FirstOrDefault(section => section.Id == sectionId)?.Name;

    private static LocalizedString Words(this IStringLocalizer<Strings> localizer, WorkStatus status) => localizer[EnumStringExtensions.KeyOf(status)];
}
