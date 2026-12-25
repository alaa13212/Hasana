using Hasana.Application.Extensions;
using Hasana.Application.Tasks;
using Hasana.Application.TaskTemplates;
using Hasana.Domain.TaskTemplates;

namespace Hasana.Server.Client.TaskTemplates;

/// <summary>Whom a Task template can give its tasks to: every team with its people, and whoever <paramref name="Template" /> names already.</summary>
public sealed record TemplateAssignees(IReadOnlyList<TeamChoice> Teams, TaskTemplateDetail Template)
{
    /// <summary>
    ///     Nobody, whoever uses the template, whoever fills each Template role, then each team and its people, the project's own team first; <paramref name="current" /> comes
    ///     before the teams when none of them offers them.
    /// </summary>
    public IReadOnlyList<TemplateAssignee?> ChoicesWith(TemplateAssignee current)
    {
        List<TemplateAssignee?> offered = Teams.OrderBy(team => team.Id != Template.Project.TeamId)
            .SelectMany(team => team.People.Select(person => TemplateAssignee.Person(person.Id, team.Id)).Prepend(TemplateAssignee.Team(team.Id)))
            .Select(assignee => (TemplateAssignee?)assignee).ToList();
        List<TemplateAssignee?> choices = [null, TemplateAssignee.USER, .. Template.Own?.Roles.Select(role => TemplateAssignee.Role(role.Id)) ?? []];
        if (current.TeamId is not null && !offered.Contains(current))
            choices.Add(current);

        return [.. choices, .. offered];
    }

    /// <summary>The name of the person <paramref name="assignee" /> names; null for none.</summary>
    public string? PersonNameOf(TemplateAssignee assignee) =>
        assignee.PersonId is not { } personId
            ? null
            : Teams.SelectMany(team => team.People).FirstOrDefault(person => person.Id == personId)?.Name ?? SavedOf(assignee)?.PersonName;

    /// <summary>The name of the team <paramref name="assignee" /> names; null for none.</summary>
    public string? TeamNameOf(TemplateAssignee assignee) =>
        assignee.TeamId is not { } teamId ? null : Teams.FirstOrDefault(team => team.Id == teamId)?.Name ?? SavedOf(assignee)?.TeamName;

    /// <summary>The name of the Template role <paramref name="assignee" /> names; null for none.</summary>
    public string? RoleNameOf(TemplateAssignee assignee) => Template.Own?.Roles.NameOf(assignee.RoleId);

    /// <summary>Whether <paramref name="assignee" /> names a person who left the team or was deactivated.</summary>
    public bool IsGone(TemplateAssignee assignee) => assignee.Kind == TemplateAssigneeKind.Person && SavedOf(assignee) is { IsPersonGone: true };

    /// <summary>The name of the retired team <paramref name="assignee" /> names, or that of the person it names; null for none.</summary>
    public string? RetiredTeamNameOf(TemplateAssignee assignee) => SavedOf(assignee) is { IsTeamRetired: true, TeamName: { } name } ? name : null;

    /// <summary>The name of the deleted team that <paramref name="assignee" />, nobody, was given in place of; null for none.</summary>
    public string? DeletedTeamNameOf(TemplateAssignee assignee) => assignee.DeletedTeamId is null ? null : SavedOf(assignee)?.DeletedTeamName;

    /// <summary>Whether <paramref name="assignee" /> names a team other than the project's.</summary>
    public bool IsOtherTeam(TemplateAssignee assignee) => assignee.TeamId is { } teamId && teamId != Template.Project.TeamId;

    private TemplateTaskView? SavedOf(TemplateAssignee assignee) => Template.Tasks.FirstOrDefault(task => task.Assignee == assignee);
}
