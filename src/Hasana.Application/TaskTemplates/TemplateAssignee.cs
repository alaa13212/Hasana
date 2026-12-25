using Hasana.Domain.TaskTemplates;

namespace Hasana.Application.TaskTemplates;

/// <summary>Who a Task template gives a task to: the team, the person of <paramref name="TeamId" />, whoever uses the template or fills a Template role, or nobody.</summary>
public readonly record struct TemplateAssignee(TemplateAssigneeKind Kind, long? PersonId = null, long? TeamId = null)
{
    public static readonly TemplateAssignee NOBODY = new(TemplateAssigneeKind.Nobody);

    /// <summary>Whoever uses the template.</summary>
    public static readonly TemplateAssignee USER = new(TemplateAssigneeKind.User);

    /// <summary>The id of the Template role whose filler it is, in a Task template of a project template; null for none.</summary>
    public long? RoleId { get; init; }

    /// <summary>The id of the deleted team that was given the task before nobody, until an assignee is chosen again; null for none.</summary>
    public long? DeletedTeamId { get; init; }

    /// <summary>Whether it names a person and their team, a team or a role alone, or none of them, as its kind says.</summary>
    public bool IsComplete => (DeletedTeamId is null || Kind == TemplateAssigneeKind.Nobody) && RoleId is null != (Kind == TemplateAssigneeKind.Role) && Kind switch
    {
        TemplateAssigneeKind.Person => PersonId is not null && TeamId is not null,
        TemplateAssigneeKind.Team => PersonId is null && TeamId is not null,
        TemplateAssigneeKind.Nobody or TemplateAssigneeKind.User or TemplateAssigneeKind.Role => PersonId is null && TeamId is null,
        _ => false,
    };

    /// <summary>The person with <paramref name="personId" />, as one of the team with <paramref name="teamId" />.</summary>
    public static TemplateAssignee Person(long personId, long teamId) => new(TemplateAssigneeKind.Person, personId, teamId);

    /// <summary>The team with <paramref name="teamId" />.</summary>
    public static TemplateAssignee Team(long teamId) => new(TemplateAssigneeKind.Team, TeamId: teamId);

    /// <summary>Whoever fills the Template role with <paramref name="roleId" />.</summary>
    public static TemplateAssignee Role(long roleId) => new(TemplateAssigneeKind.Role) { RoleId = roleId };

    /// <summary>Who <paramref name="task" /> is given to.</summary>
    public static TemplateAssignee From(TaskTemplateTask task) => new(task.AssigneeKind, task.AssigneeId, task.AssigneeTeamId) { RoleId = task.AssigneeRoleId, DeletedTeamId = task.DeletedTeamId };

    /// <summary>This assignee as it may replace <paramref name="before" />, which alone tells of a deleted team.</summary>
    public TemplateAssignee After(TemplateAssignee before) => this == before ? this : this with { DeletedTeamId = null };
}
