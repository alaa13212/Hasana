using Hasana.Application.Extensions;
using Hasana.Application.Rules;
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
    public static RenderFragment Sentence(this IStringLocalizer<Strings> localizer, RuleEffect action, RuleChoices choices) => (action switch
    {
        { Kind: RuleActionKind.MoveToSection } when choices.Sections.NameOf(action.SectionId) is null => new RulePhrase("RuleActionSectionRemoved"),
        { Kind: RuleActionKind.Assign, PersonId: null, TeamId: null } => new RulePhrase("RuleActionAssigneeRemoved"),
        _ => Drafted(RuleActionForm.From(action), choices),
    }).Shown(localizer);

    /// <summary>The sentence for an action being chosen, which asks for what is still to choose.</summary>
    public static RenderFragment Draft(this IStringLocalizer<Strings> localizer, RuleActionForm action, RuleChoices choices) => Drafted(action, choices).Shown(localizer);

    /// <summary>What will come of <paramref name="action" />, such as whose Intake the task goes to; null for one that says it all or still lacks a choice.</summary>
    public static RenderFragment? Hint(this IStringLocalizer<Strings> localizer, RuleEffect? action, RuleChoices choices) => (action switch
    {
        { Kind: RuleActionKind.Assign, PersonId: { } personId } => AssigneeHint(personId, choices),
        { Kind: RuleActionKind.Assign, TeamId: { } teamId } when choices.Teams.NameOf(teamId) is { } team => new RulePhrase("RuleGoesToIntake", team),
        { Kind: RuleActionKind.AddComment } => new RulePhrase("RuleCommentHint"),
        { Kind: RuleActionKind.AddFollowers } => new RulePhrase("RuleFollowersHint"),
        _ => null,
    })?.Shown(localizer);

    /// <summary>The words of the sentence for an action, which ask for what is still to choose.</summary>
    internal static RulePhrase Drafted(RuleActionForm action, RuleChoices choices) => action switch
    {
        { Kind: null } => new RulePhrase("RuleActionToChoose"),
        { Kind: RuleActionKind.MoveToSection } when choices.Sections.NameOf(action.SectionId) is { } section => new RulePhrase("RuleActionMoveTo", section),
        { Status: { } status } => new RulePhrase("RuleActionSetTo", RuleText.Words(status)),
        { PersonId: { } personId } => new RulePhrase("RuleActionAssignTo", (object?)choices.People.NameOf(personId) ?? RuleText.WhyUnnamed(personId)),
        { TeamId: { } teamId } => new RulePhrase("RuleActionAssignTo", choices.Teams.NameOf(teamId) is { } team ? new RulePhrase("RuleTheTeam", team) : RuleText.WhyUnnamed(teamId)),
        { Kind: RuleActionKind.AddComment, IsComplete: true } => CommentPhrase(action, choices),
        { Kind: RuleActionKind.AddFollowers, IsComplete: true } => new RulePhrase("RuleActionFollow", Joined([.. action.FollowerIds.Select(id => NameOrRemoved(id, choices)), .. RoleWords(action.Roles)])),
        _ => new RulePhrase(EnumStringExtensions.KeyOf(action.Kind.Value)),
    };

    private static RulePhrase? AssigneeHint(long personId, RuleChoices choices)
    {
        if (choices.People.NameOf(personId) is not { } person)
            return null;

        return choices.Assignees.FirstOrDefault(assignee => assignee.PersonId == personId) switch
        {
            null => new RulePhrase("RuleCannotBeAssigned", person),
            { IsDirect: true } => new RulePhrase("RuleGoesToPerson", person),
            { TeamName: { } team } => new RulePhrase("RuleGoesToIntakeFor", team, person),
        };
    }

    /// <summary>The words for a comment: how it starts, where <paramref name="choices" /> tell, and whom it mentions by their role.</summary>
    private static RulePhrase CommentPhrase(RuleActionForm action, RuleChoices choices)
    {
        RulePhrase words = choices.Comments.FirstOrDefault(comment => comment.Comment == action.Comment)?.Excerpt is { Length: > 0 } excerpt
            ? new RulePhrase("RuleActionCommentThat", excerpt)
            : new RulePhrase("RuleActionComment");
        return action.Roles == RuleRoles.None ? words : new RulePhrase("RuleActionMentioning", words, Joined([.. RoleWords(action.Roles)]));
    }

    private static object NameOrRemoved(long personId, RuleChoices choices) => (object?)choices.People.NameOf(personId) ?? RuleText.WhyUnnamed(null);

    private static IEnumerable<object> RoleWords(RuleRoles roles) => ROLES.Where(role => roles.HasFlag(role)).Select(role => new RulePhrase(EnumStringExtensions.KeyOf(role) + "InPhrase"));

    private static object Joined(IEnumerable<object> parts) => parts.Aggregate((before, next) => new RulePhrase("RuleListed", before, next));
}
