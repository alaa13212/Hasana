using Hasana.Application.Extensions;
using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Domain;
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
        localizer.Drafted(RuleTriggerForm.From(trigger), choices).Shown(localizer);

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

    /// <summary>The name of a copy of what is called <paramref name="name" />, which is shortened when the words for a copy leave it no room in <paramref name="maxLength" />.</summary>
    public static string CopyNameOf(this IStringLocalizer<Strings> localizer, string name, int maxLength = DisplayName.MAX_LENGTH)
    {
        int room = maxLength - localizer.OptionText(new OptionWords("RuleCopyName", string.Empty)).Length;
        return localizer.OptionText(new OptionWords("RuleCopyName", name.CutTo(room)));
    }

    /// <summary>Why a run skipped an action; only that it did for null, a reason the reader may not know.</summary>
    public static string SkippedFor(this IStringLocalizer<Strings> localizer, Refusal? reason) =>
        reason is { } refusal ? localizer["RuleActionSkippedFor", localizer.ReasonOf(refusal).Value] : localizer["RuleActionSkipped"];

    /// <summary>When the action at <paramref name="place" />, counting from 0, comes among <paramref name="count" />: "Then", numbered when there are several.</summary>
    public static string OrderOf(this IStringLocalizer<Strings> localizer, int place, int count) => count == 1 ? localizer["RuleThen"] : localizer["RuleThenNumber", place + 1];

    /// <summary>The key of the words that offer <paramref name="trigger" /> to choose, those of an Intake speaking of that Intake.</summary>
    public static string KeyOf(RuleTrigger trigger, bool isOfIntake) => (isOfIntake, trigger.Kind, trigger.Choice) switch
    {
        (true, RuleTriggerKind.LandedInIntake, RuleTriggerChoice.Any) => "RuleTriggerLandedHere",
        (true, RuleTriggerKind.DateChanged, _) => "RuleTriggerRequestedDateMoves",
        _ => KeyOf(trigger.Kind, trigger.Choice),
    };

    /// <summary>The Custom fields of <paramref name="choices" /> to pick from, those of an Intake each with its project.</summary>
    public static IReadOnlyList<INamed> FieldsToPick(this IStringLocalizer<Strings> localizer, RuleChoices choices) =>
        choices.Fields.Select(field => choices.FieldProjects.TryGetValue(field.Id, out string? project) ? FilterChoice.Of(field, localizer.OptionText(new OptionWords("RuleFieldOf", field.Name), project)) : (INamed)field).ToList();

    /// <summary>Whether the triggers of the kind are offered as one, whose choice is made beside what it names.</summary>
    public static bool HasOneEntry(this RuleTriggerKind kind) => kind is RuleTriggerKind.FieldChanged or RuleTriggerKind.DateChanged or RuleTriggerKind.DateComing;

    /// <summary>The key of the words for <paramref name="choice" /> of a change of a field or date.</summary>
    public static string ChangeKeyOf(RuleTriggerChoice choice) => "RuleChange" + choice;

    /// <summary>What <paramref name="fault" /> is about, by its old name and why the Rule cannot use it.</summary>
    public static RulePhrase Told(this RuleFault fault) =>
        fault.Name is { } name ? new RulePhrase(fault is { Part.Thing: RuleThing.Person, Reason: RuleFaultReason.Retired } ? "RuleFaultTeamRetired" : "RuleFault" + fault.Reason, name) { IsFault = true } : new RulePhrase("RuleSomethingRemoved") { IsFault = true };

    /// <summary>What a picker calls something the Rule names that cannot be picked any more; null for no fault.</summary>
    public static string? FaultText(this IStringLocalizer<Strings> localizer, RuleFault? fault) => fault?.Told().Plain(localizer);

    /// <summary>Why an action is skipped for <paramref name="refusal" />.</summary>
    internal static LocalizedString ReasonOf(this IStringLocalizer<Strings> localizer, Refusal refusal)
    {
        LocalizedString words = localizer["RuleSkipped" + refusal];
        return words.ResourceNotFound ? localizer[EnumStringExtensions.KeyOf(refusal)] : words;
    }

    /// <summary>The name of <paramref name="status" /> within a sentence.</summary>
    internal static RulePhrase Words(WorkStatus status) => new(EnumStringExtensions.KeyOf(status));

    private static string KeyOf(RuleTriggerKind kind, RuleTriggerChoice choice) => EnumStringExtensions.KeyOf(kind) + choice;

    private static RulePhrase Drafted(this IStringLocalizer<Strings> localizer, RuleTriggerForm trigger, RuleChoices choices) => trigger switch
    {
        { Kind: null } => new RulePhrase("RuleTriggerToChoose"),
        { Choice: RuleTriggerChoice.Chosen, Kind: RuleTriggerKind.MovedToSection, SectionId: { } sectionId } => SectionName(sectionId, choices) is { } section ? new RulePhrase("RuleTriggerMovedTo", section) : new RulePhrase("RuleTriggerSectionRemoved") { IsFault = true },
        { Choice: RuleTriggerChoice.Chosen, Status: { } status } => new RulePhrase("RuleTriggerStatusIs", Words(status)),
        { IsComplete: true } when localizer.Named(trigger.ToTrigger()!.Value, choices) is { } named => named,
        _ => new RulePhrase(KeyOf(new RuleTrigger(trigger.Kind.Value, trigger.Kind.Value.HasOneEntry() ? RuleTriggerChoice.Any : trigger.Choice, null, null), choices.IsOfIntake)),
    };

    /// <summary>The sentence of a trigger that names a person, team, field, Tag, Form or date; null for another.</summary>
    private static RulePhrase? Named(this IStringLocalizer<Strings> localizer, RuleTrigger trigger, RuleChoices choices) =>
        (trigger.Kind, trigger.Choice) switch
        {
            (RuleTriggerKind.AssignedToPerson or RuleTriggerKind.AssignedToTeam, RuleTriggerChoice.Chosen) when trigger.RoleId is { } roleId => new RulePhrase("RuleTriggerAssignedTo", RoleName(roleId, choices)),
            (RuleTriggerKind.LandedInIntake, RuleTriggerChoice.Chosen) when trigger.RoleId is { } roleId => new RulePhrase("RuleTriggerLandedInIntake", RoleName(roleId, choices)),
            (RuleTriggerKind.AssignedToPerson, RuleTriggerChoice.Chosen) =>
                new RulePhrase("RuleTriggerAssignedTo", PersonName(trigger.PersonId, choices)),
            (RuleTriggerKind.AssignedToTeam, RuleTriggerChoice.Chosen) => new RulePhrase("RuleTriggerAssignedTo", TeamName(trigger.TeamId, choices)),
            (RuleTriggerKind.LandedInIntake, RuleTriggerChoice.Chosen) => new RulePhrase("RuleTriggerLandedInIntake", TeamName(trigger.TeamId, choices)),
            (RuleTriggerKind.TagAdded, RuleTriggerChoice.Chosen) => new RulePhrase("RuleTriggerTagAdded", TagName(trigger.TagId, choices)),
            (RuleTriggerKind.TagRemoved, RuleTriggerChoice.Chosen) => new RulePhrase("RuleTriggerTagRemoved", TagName(trigger.TagId, choices)),
            (RuleTriggerKind.FormFilledIn, RuleTriggerChoice.Chosen) => new RulePhrase("RuleTriggerFormFilledIn", FormName(trigger.FormId, choices)),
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

    /// <summary>The words for a person tasks are assigned to, or why the Rule cannot assign them any.</summary>
    internal static object AssigneeName(long? personId, RuleChoices choices) =>
        choices.FaultWith(RuleThing.Person, personId)?.Told() ?? choices.People.NameOf(personId) ?? (object)new RulePhrase("RuleSomethingRemoved");

    /// <summary>The words for a person, or that they were deactivated.</summary>
    internal static object PersonName(long? personId, RuleChoices choices) =>
        choices.FaultWith(RuleThing.Person, personId) is { Reason: RuleFaultReason.LeftTeam or RuleFaultReason.Retired } ? AssigneeName(personId, choices.WithFaults([])) : AssigneeName(personId, choices);

    /// <summary>The words for a section of the Rules' own project or person; null for one nobody knows the name of any more.</summary>
    internal static object? SectionName(long? sectionId, RuleChoices choices) =>
        choices.FaultWith(choices.IsOfPerson ? RuleThing.MyTaskSection : RuleThing.Section, sectionId) is { Name: not null } fault ? fault.Told() : choices.Sections.NameOf(sectionId);

    /// <summary>The words for the team with <paramref name="teamId" />, or that it was removed or is private.</summary>
    internal static RulePhrase TeamName(long? teamId, RuleChoices choices) => NameOf(new NamedPart("RuleTheTeam", RuleThing.Team, teamId, choices.Teams.NameOf(teamId)), choices);

    /// <summary>The words for whoever fills the Template role with <paramref name="roleId" />, or that nobody does or it was removed.</summary>
    internal static RulePhrase RoleName(long roleId, RuleChoices choices) => NameOf(new NamedPart("RuleTheRole", RuleThing.Role, roleId, choices.Roles.NameOf(roleId)), choices);

    /// <summary>The words for the Tag with <paramref name="tagId" />: its name, that it was removed, or, for one the reader knows no name of, that the project does not list it or, outside a project, that it is private.</summary>
    internal static RulePhrase TagName(long? tagId, RuleChoices choices) =>
        choices.FaultWith(RuleThing.Tag, tagId) is null && choices.Tags.NameOf(tagId) is null
            ? new RulePhrase(choices.IsOfProject ? "RuleTagOffList" : "RuleSomethingPrivate")
            : NameOf(new NamedPart("RuleTheTag", RuleThing.Tag, tagId, choices.Tags.NameOf(tagId)), choices);

    /// <summary>The words for the Form with <paramref name="formId" />, or that it was removed or is private.</summary>
    internal static RulePhrase FormName(long? formId, RuleChoices choices) => NameOf(new NamedPart("RuleTheForm", RuleThing.Form, formId, choices.Forms.NameOf(formId)), choices);

    /// <summary>The words for the Custom field with <paramref name="fieldId" />, or that it was removed or is private.</summary>
    internal static RulePhrase FieldName(long? fieldId, RuleChoices choices)
    {
        RulePhrase field = NameOf(new NamedPart("RuleTheField", RuleThing.Field, fieldId, choices.Fields.NameOf(fieldId)), choices);
        return fieldId is { } id && choices.FieldProjects.TryGetValue(id, out string? project) ? new RulePhrase("RuleFieldInProject", field, project) : field;
    }

    /// <summary>The words for an option of a Custom field, or that it was removed or is private.</summary>
    internal static RulePhrase OptionName((long? FieldId, long? OptionId) option, RuleChoices choices)
    {
        string? name = choices.Fields.FirstOrDefault(field => field.Id == option.FieldId)?.Options.NameOf(option.OptionId);
        return name is null && choices.Fields.NameOf(option.FieldId) is not null && choices.FaultWith(RuleThing.Option, option.OptionId) is null
            ? new RulePhrase("RuleSomethingRemoved")
            : NameOf(new NamedPart("RuleQuoted", RuleThing.Option, option.OptionId, name), choices);
    }

    /// <summary>The words for the project with <paramref name="projectId" />, or that it was removed or is private.</summary>
    internal static RulePhrase ProjectName(long? projectId, RuleChoices choices) => NameOf(new NamedPart("RuleTheProject", RuleThing.Project, projectId, choices.Projects.NameOf(projectId)), choices);

    /// <summary>The words for <paramref name="part" />, its old one when the Rule cannot use it.</summary>
    private static RulePhrase NameOf(NamedPart part, RuleChoices choices) => (choices.FaultWith(part.Thing, part.Id), part.Name) switch
    {
        ({ Name: not null } fault, _) => new RulePhrase(part.Key, fault.Told()),
        ({ } fault, _) => fault.Told(),
        (null, { } name) => new RulePhrase(part.Key, name),
        _ => new RulePhrase("RuleSomethingPrivate"),
    };

    /// <summary>Something a Rule names, the key of the words around its name, and what it is called as far as the reader may know.</summary>
    private readonly record struct NamedPart(string Key, RuleThing Thing, long? Id, string? Name);
}
