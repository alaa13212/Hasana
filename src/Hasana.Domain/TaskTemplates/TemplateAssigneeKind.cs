namespace Hasana.Domain.TaskTemplates;

/// <summary>Who a Task template gives a task to.</summary>
public enum TemplateAssigneeKind
{
    /// <summary>Nobody: the task starts with no assignee.</summary>
    Nobody,

    /// <summary>A person of a team.</summary>
    Person,

    /// <summary>A team, in whose Intake the task lands.</summary>
    Team,

    /// <summary>Whoever uses the template.</summary>
    User,

    /// <summary>Whoever fills a Template role, in a Task template of a project template.</summary>
    Role,
}
