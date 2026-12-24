using Hasana.Domain.TaskTemplates;

namespace Hasana.Application.TaskTemplates;

/// <summary>Who a Task template gives a task to: the team, the person of <paramref name="TeamId" />, whoever uses the template, or nobody.</summary>
public readonly record struct TemplateAssignee(TemplateAssigneeKind Kind, long? PersonId = null, long? TeamId = null)
{
    public static readonly TemplateAssignee NOBODY = new(TemplateAssigneeKind.Nobody);

    /// <summary>Whoever uses the template.</summary>
    public static readonly TemplateAssignee USER = new(TemplateAssigneeKind.User);

    /// <summary>Whether it names a person and their team, a team alone, or neither, as its kind says.</summary>
    public bool IsComplete => Kind switch
    {
        TemplateAssigneeKind.Person => PersonId is not null && TeamId is not null,
        TemplateAssigneeKind.Team => PersonId is null && TeamId is not null,
        TemplateAssigneeKind.Nobody or TemplateAssigneeKind.User => PersonId is null && TeamId is null,
        _ => false,
    };

    /// <summary>The person with <paramref name="personId" />, as one of the team with <paramref name="teamId" />.</summary>
    public static TemplateAssignee Person(long personId, long teamId) => new(TemplateAssigneeKind.Person, personId, teamId);

    /// <summary>The team with <paramref name="teamId" />.</summary>
    public static TemplateAssignee Team(long teamId) => new(TemplateAssigneeKind.Team, TeamId: teamId);

    /// <summary>Who <paramref name="task" /> is given to.</summary>
    public static TemplateAssignee From(TaskTemplateTask task) => new(task.AssigneeKind, task.AssigneeId, task.AssigneeTeamId);
}
