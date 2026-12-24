using Hasana.Application.Rules;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Localisation;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>What starts a Rule and what it does, each as one sentence.</summary>
public static class RuleText
{
    /// <summary>The sentence for <paramref name="trigger" /> of a saved Rule, its section named from <paramref name="sections" /> or told as removed.</summary>
    public static RenderFragment Sentence(this IStringLocalizer<Strings> localizer, RuleTrigger trigger, IReadOnlyList<RuleSection> sections) =>
        trigger is { Kind: RuleTriggerKind.MovedToSection, Choice: RuleTriggerChoice.Chosen } && sections.NameOf(trigger.SectionId) is null
            ? localizer.WithUserText("RuleTriggerSectionRemoved")
            : localizer.Draft(RuleTriggerForm.From(trigger), sections);

    /// <summary>The sentence for <paramref name="action" /> of a saved Rule, its section named from <paramref name="sections" /> or told as removed.</summary>
    public static RenderFragment Sentence(this IStringLocalizer<Strings> localizer, RuleEffect action, IReadOnlyList<RuleSection> sections) =>
        action.Kind == RuleActionKind.MoveToSection && sections.NameOf(action.SectionId) is null
            ? localizer.WithUserText("RuleActionSectionRemoved")
            : localizer.Draft(RuleActionForm.From(action), sections);

    /// <summary>The sentence for a trigger being chosen, which asks for what is still to choose.</summary>
    public static RenderFragment Draft(this IStringLocalizer<Strings> localizer, RuleTriggerForm trigger, IReadOnlyList<RuleSection> sections) => trigger switch
    {
        { Kind: null } => localizer.WithUserText("RuleTriggerToChoose"),
        { Choice: RuleTriggerChoice.Chosen, Kind: RuleTriggerKind.MovedToSection } when sections.NameOf(trigger.SectionId) is { } section => localizer.WithUserText("RuleTriggerMovedTo", section),
        { Choice: RuleTriggerChoice.Chosen, Status: { } status } => localizer.WithUserText("RuleTriggerStatusIs", localizer.Words(status)),
        _ => localizer.WithUserText(KeyOf(trigger.Kind.Value, trigger.Choice)),
    };

    /// <summary>The sentence for an action being chosen, which asks for what is still to choose.</summary>
    public static RenderFragment Draft(this IStringLocalizer<Strings> localizer, RuleActionForm action, IReadOnlyList<RuleSection> sections) => action switch
    {
        { Kind: null } => localizer.WithUserText("RuleActionToChoose"),
        { Kind: RuleActionKind.MoveToSection } when sections.NameOf(action.SectionId) is { } section => localizer.WithUserText("RuleActionMoveTo", section),
        { Status: { } status } => localizer.WithUserText("RuleActionSetTo", localizer.Words(status)),
        _ => localizer.WithUserText(EnumStringExtensions.KeyOf(action.Kind.Value)),
    };

    /// <summary>When the action at <paramref name="place" />, counting from 0, comes among <paramref name="count" />: "Then", numbered when there are several.</summary>
    public static string OrderOf(this IStringLocalizer<Strings> localizer, int place, int count) => count == 1 ? localizer["RuleThen"] : localizer["RuleThenNumber", place + 1];

    /// <summary>The key of the words that offer a trigger to choose.</summary>
    public static string KeyOf(RuleTriggerKind kind, RuleTriggerChoice choice) => EnumStringExtensions.KeyOf(kind) + choice;

    /// <summary>The name of the section with <paramref name="sectionId" />; null when it is none of <paramref name="sections" />.</summary>
    private static string? NameOf(this IReadOnlyList<RuleSection> sections, long? sectionId) => sections.FirstOrDefault(section => section.Id == sectionId)?.Name;

    private static LocalizedString Words(this IStringLocalizer<Strings> localizer, WorkStatus status) => localizer[EnumStringExtensions.KeyOf(status)];
}
