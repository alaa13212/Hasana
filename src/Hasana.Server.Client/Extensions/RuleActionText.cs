using System.Globalization;
using Hasana.Application.Extensions;
using Hasana.Application.Rules;
using Hasana.Domain.Extensions;
using Hasana.Domain.Reviews;
using Hasana.Domain.Rules;
using Hasana.Server.Client.Localisation;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>What a Rule does, each action as one sentence, and what will come of it.</summary>
public static class RuleActionText
{
    /// <summary>The roles in the order they are told and offered.</summary>
    public static readonly IReadOnlyList<RuleRoles> ROLES = [RuleRoles.Assignee, RuleRoles.Requester, RuleRoles.SetOffBy];

    /// <summary>The sentence for <paramref name="action" /> of a saved Rule, what it names told from <paramref name="choices" /> or as removed.</summary>
    public static RenderFragment Sentence(this IStringLocalizer<Strings> localizer, RuleEffect action, RuleChoices choices) =>
        (localizer.Told(action, choices) ?? localizer.Drafted(RuleActionForm.From(action), choices)).Shown(localizer);

    /// <summary>The sentence for an action being chosen, which asks for what is still to choose.</summary>
    public static RenderFragment Draft(this IStringLocalizer<Strings> localizer, RuleActionForm action, RuleChoices choices) => localizer.Drafted(action, choices).Shown(localizer);

    /// <summary>Whether <paramref name="action" /> names something the Rule misses.</summary>
    public static bool HasFault(this IStringLocalizer<Strings> localizer, RuleActionForm action, RuleChoices choices) => localizer.Drafted(action, choices).HasFault;

    /// <summary>The key of the words that offer an action of <paramref name="kind" /> to choose, those of an Intake naming what it can do there.</summary>
    public static string KeyOf(RuleActionKind kind, bool isOfIntake) => (isOfIntake, kind) switch
    {
        (true, RuleActionKind.Assign) => "RuleActionAssignMember",
        (true, RuleActionKind.AddToProject) => "RuleActionAddToTeamProject",
        _ => EnumStringExtensions.KeyOf(kind),
    };

    /// <summary>What will come of <paramref name="action" />, such as whose Intake the task goes to; null for one that says it all or still lacks a choice.</summary>
    public static RenderFragment? Hint(this IStringLocalizer<Strings> localizer, RuleEffect? action, RuleChoices choices) => (action switch
    {
        { Kind: RuleActionKind.Assign, PersonId: { } personId } when choices.FaultWith(RuleThing.Person, personId) is not null => null,
        { Kind: RuleActionKind.Assign, PersonId: { } personId } => AssigneeHint(personId, choices),
        { Kind: RuleActionKind.Forward, TeamId: { } teamId } when choices.FaultWith(RuleThing.Team, teamId) is null && choices.Teams.NameOf(teamId) is { } team => new RulePhrase("RuleForwardHint", team),
        { Kind: RuleActionKind.AskRequester } => new RulePhrase("RuleAskHint"),
        { Kind: RuleActionKind.Assign, TeamId: { } teamId } when choices.Teams.NameOf(teamId) is { } team => new RulePhrase("RuleGoesToIntake", team),
        { Kind: RuleActionKind.Assign, RoleId: { } roleId } when choices.Roles.NameOf(roleId) is not null => new RulePhrase("RuleRoleHint"),
        { Kind: RuleActionKind.AddComment } => new RulePhrase("RuleCommentHint"),
        { Kind: RuleActionKind.AddFollowers } => new RulePhrase("RuleFollowersHint"),
        { Kind: RuleActionKind.AddExpected } => new RulePhrase("RuleExpectedHint", ExpectedDeliverable.MAX_PER_TASK),
        { Kind: RuleActionKind.SetDate or RuleActionKind.ClearDate, Date: { } date } when date == RuleDate.Requested || !choices.IsOfIntake => new RulePhrase(DateHintKeyOf(action.Value.Kind, date)),
        { Kind: RuleActionKind.SetDate, Date: RuleDate.Start } => new RulePhrase("RuleIntakeStartDateHint"),
        { Kind: RuleActionKind.RemoveFromProject } => new RulePhrase("RuleRemoveHint"),
        { Kind: RuleActionKind.CreateTask, IsComplete: true } => new RulePhrase("RuleCreateHint"),
        _ => null,
    })?.Shown(localizer);

    /// <summary>The words of the sentence for an action, which ask for what is still to choose.</summary>
    internal static RulePhrase Drafted(this IStringLocalizer<Strings> localizer, RuleActionForm action, RuleChoices choices) => action switch
    {
        { Kind: null } => new RulePhrase("RuleActionToChoose"),
        { Kind: RuleActionKind.MoveToSection or RuleActionKind.MoveToMySection, SectionId: { } sectionId } => RuleText.SectionName(sectionId, choices) is { } section ? new RulePhrase("RuleActionMoveTo", section) : new RulePhrase("RuleActionSectionRemoved") { IsFault = true },
        { Status: { } status } => new RulePhrase("RuleActionSetTo", RuleText.Words(status)),
        { PersonId: { } personId } => new RulePhrase("RuleActionAssignTo", RuleText.AssigneeName(personId, choices)),
        { Kind: RuleActionKind.Forward, TeamId: { } teamId } => new RulePhrase("RuleActionForwardTo", RuleText.TeamName(teamId, choices)),
        { TeamId: { } teamId } => new RulePhrase("RuleActionAssignTo", RuleText.TeamName(teamId, choices)),
        { RoleId: { } roleId } => new RulePhrase("RuleActionAssignTo", RuleText.RoleName(roleId, choices)),
        { Kind: RuleActionKind.AddComment, IsComplete: true } => CommentPhrase(action, choices),
        { Kind: RuleActionKind.AskRequester, IsComplete: true } => ExcerptOf(action, choices) is { } question ? new RulePhrase("RuleActionAsk", question) : new RulePhrase("RuleActionAskQuestion"),
        { Kind: RuleActionKind.AddFollowers, IsComplete: true } => new RulePhrase("RuleActionFollow", Joined(
            [.. action.FollowerIds.Select(id => RuleText.PersonName(id, choices)), .. action.FollowerRoleIds.Select(id => RuleText.RoleName(id, choices)), .. RoleWords(action.Roles)])),
        { IsComplete: true } when localizer.Told(action.ToEffect()!.Value, choices) is { } told => told,
        _ => new RulePhrase(KeyOf(action.Kind.Value, choices.IsOfIntake)),
    };

    /// <summary><paramref name="name" />, as a Rule keeps it, with words in place of the mark for the name of the task that starts the Rule.</summary>
    internal static string WithNamePlace(this IStringLocalizer<Strings> localizer, string name) => name.Replace(RuleNewTask.TASK_NAME_PLACE, localizer.NamePlace(), StringComparison.Ordinal);

    /// <summary><paramref name="name" />, as a person typed it, as a Rule keeps it.</summary>
    internal static string FromNamePlace(this IStringLocalizer<Strings> localizer, string name) => name.Replace(localizer.NamePlace(), RuleNewTask.TASK_NAME_PLACE, StringComparison.CurrentCultureIgnoreCase);

    private static string NamePlace(this IStringLocalizer<Strings> localizer) => $"{{{localizer["RuleTaskNamePlace"]}}}";

    /// <summary>The sentence of an action about a field, Tag, date, project, new task or Expected deliverable; null for another.</summary>
    private static RulePhrase? Told(this IStringLocalizer<Strings> localizer, RuleEffect action, RuleChoices choices) => action switch
    {
        { Kind: RuleActionKind.SetField } => new RulePhrase("RuleActionSetField", RuleText.FieldName(action.FieldId, choices), localizer.ValueWords(action, choices)),
        { Kind: RuleActionKind.ClearField } => new RulePhrase("RuleActionClear", RuleText.FieldName(action.FieldId, choices)),
        { Kind: RuleActionKind.AddTag } => new RulePhrase("RuleActionAdd", RuleText.TagName(action.TagId, choices)),
        { Kind: RuleActionKind.RemoveTag } => new RulePhrase("RuleActionRemove", RuleText.TagName(action.TagId, choices)),
        { Kind: RuleActionKind.SetDate, Date: { } date, Day: { } day } => localizer.DatePhrase((date, action.CountedFrom), day),
        { Kind: RuleActionKind.ClearDate, Date: { } date } => new RulePhrase("RuleActionDateClear", RuleText.InPhrase(date)),
        { Kind: RuleActionKind.AddToProject or RuleActionKind.CreateTask } => localizer.PlacePhrase(action, choices),
        { Kind: RuleActionKind.AddSubtasks, NewTasks: { } made } => new RulePhrase("RuleActionSubtasks", Joined(made.Tasks.Select(task => localizer.NewTaskPhrase(task, choices)))),
        { Kind: RuleActionKind.AddExpected, Expected: { } expected } => new RulePhrase("RuleActionExpect", Joined(expected.Items.Select(item => localizer.ExpectedPhrase(item, choices)))),
        _ => null,
    };

    /// <summary>The words for what a Custom field is set to, or that its option was removed.</summary>
    private static object ValueWords(this IStringLocalizer<Strings> localizer, RuleEffect action, RuleChoices choices) => action.Value switch
    {
        { Text: { } text } => new RulePhrase("RuleQuoted", text),
        { Number: { } number } => number.ToGroupedString(CultureInfo.CurrentCulture),
        { Date: { } date } => date.ToWholeDate(),
        { Seconds: { } seconds } => localizer.DurationText(seconds),
        { } value => RuleText.OptionName((action.FieldId, value.OptionId), choices),
        null => new RulePhrase("RuleSomethingRemoved"),
    };

    /// <summary>The words for setting a date to <paramref name="day" />, or for moving it when it is counted from where it is.</summary>
    private static RulePhrase DatePhrase(this IStringLocalizer<Strings> localizer, (RuleDate Set, RuleDate? CountedFrom) dates, RuleDay day)
    {
        RulePhrase set = RuleText.InPhrase(dates.Set);
        if (dates.CountedFrom == dates.Set)
            return new RulePhrase(day.Offset < 0 ? "RuleActionDateEarlier" : "RuleActionDateLater", set, localizer.CountInPhrase(day));

        RulePhrase origin = dates.CountedFrom is { } from ? RuleText.InPhrase(from) : new RulePhrase("RuleRunDayInPhrase");
        return day.Offset == 0
            ? new RulePhrase("RuleActionDateOn", set, origin)
            : new RulePhrase(day.Offset < 0 ? "RuleActionDateBefore" : "RuleActionDateAfter", set, localizer.CountInPhrase(day), origin);
    }

    /// <summary>The words for adding the task to a project, or for making the named task there, with the section when there is one.</summary>
    private static RulePhrase PlacePhrase(this IStringLocalizer<Strings> localizer, RuleEffect action, RuleChoices choices)
    {
        string key = action.Kind == RuleActionKind.CreateTask ? "RuleActionCreate" : "RuleActionAddTo";
        IEnumerable<object> made = action.NewTasks?.Tasks.Select(task => localizer.NewTaskPhrase(task, choices)) ?? [];
        RuleProject? project = choices.Projects.FirstOrDefault(item => item.Id == action.ProjectId);
        RulePhrase name = RuleText.ProjectName(action.ProjectId, choices);
        if (choices.FaultWith(RuleThing.Section, action.SectionId) is { Name: not null } fault)
            return new RulePhrase(key + "InSection", [.. made, fault.Told(), name]);

        if (project is null || action.SectionId is not { } sectionId)
            return new RulePhrase(key, [.. made, name]);

        return project.Sections.NameOf(sectionId) is { } section ? new RulePhrase(key + "InSection", [.. made, section, name]) : new RulePhrase(key + "InGoneSection", [.. made, name]);
    }

    /// <summary>The words for a task the Rule makes: its name, whom it is for and when it is due.</summary>
    private static RulePhrase NewTaskPhrase(this IStringLocalizer<Strings> localizer, RuleNewTask task, RuleChoices choices)
    {
        RulePhrase name = new("RuleQuoted", localizer.WithNamePlace(task.Name));
        List<object> details = new();
        if (task.PersonId is { } personId)
            details.Add(new RulePhrase("RuleNewTaskFor", RuleText.AssigneeName(personId, choices)));

        if (task.TeamId is { } teamId)
            details.Add(new RulePhrase("RuleNewTaskFor", RuleText.TeamName(teamId, choices)));

        if (task.RoleId is { } roleId)
            details.Add(new RulePhrase("RuleNewTaskFor", RuleText.RoleName(roleId, choices)));

        if (task.Due is { } due)
            details.Add(due.Offset == 0 ? new RulePhrase("RuleNewTaskDueToday") : new RulePhrase("RuleNewTaskDueIn", localizer.CountInPhrase(due)));

        return details.Count == 0 ? name : new RulePhrase("RuleNewTaskWith", name, Joined(details));
    }

    /// <summary>The key of the words for which tasks an action of <paramref name="kind" /> on <paramref name="date" /> is for, and what comes of it.</summary>
    private static string DateHintKeyOf(RuleActionKind kind, RuleDate date) => (kind, date) switch
    {
        (_, RuleDate.Requested) => "RuleRequestedDateHint",
        (RuleActionKind.SetDate, RuleDate.Due) => "RuleSetDueDateHint",
        (RuleActionKind.SetDate, RuleDate.Start) => "RuleSetStartDateHint",
        _ => "RuleTeamDateHint",
    };

    private static RulePhrase? AssigneeHint(long personId, RuleChoices choices)
    {
        if (choices.People.NameOf(personId) is not { } person)
            return null;

        return choices.Assignees.FirstOrDefault(assignee => assignee.PersonId == personId) switch
        {
            null => new RulePhrase("RuleCannotBeAssigned", person),
            _ when choices.IsOfIntake => new RulePhrase("RuleAssignsHere", person),
            { IsDirect: true } => new RulePhrase("RuleGoesToPerson", person),
            { TeamName: { } team } => new RulePhrase("RuleGoesToIntakeFor", team, person),
        };
    }

    /// <summary>How the comment or question of <paramref name="action" /> starts; null where <paramref name="choices" /> do not tell.</summary>
    private static string? ExcerptOf(RuleActionForm action, RuleChoices choices) =>
        choices.Comments.FirstOrDefault(comment => comment.Comment == action.Comment)?.Excerpt is { Length: > 0 } excerpt ? excerpt : null;

    /// <summary>The words for a comment: how it starts, where <paramref name="choices" /> tell, and whom it mentions by their role.</summary>
    private static RulePhrase CommentPhrase(RuleActionForm action, RuleChoices choices)
    {
        RulePhrase words = ExcerptOf(action, choices) is { } excerpt
            ? new RulePhrase("RuleActionCommentThat", excerpt)
            : new RulePhrase("RuleActionComment");
        return action.Roles == RuleRoles.None ? words : new RulePhrase("RuleActionMentioning", words, Joined([.. RoleWords(action.Roles)]));
    }

    private static IEnumerable<object> RoleWords(RuleRoles roles) => ROLES.Where(role => roles.HasFlag(role)).Select(role => new RulePhrase(EnumStringExtensions.KeyOf(role) + "InPhrase"));

    /// <summary>The <paramref name="parts" /> as one list within a sentence.</summary>
    internal static object Joined(IEnumerable<object> parts) => parts.Aggregate((before, next) => new RulePhrase("RuleListed", before, next));
}
