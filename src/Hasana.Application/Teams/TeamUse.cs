using System.Linq.Expressions;
using Hasana.Domain.Forms;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.TaskTemplates;

namespace Hasana.Application.Teams;

/// <summary>A Task template or Form that assigns tasks to a team, or a Task template that has it approve an Expected deliverable, and the project or project template it belongs to.</summary>
public sealed record TeamUse(TeamUseKind Kind, string Name, string HolderName)
{
    /// <summary>A Task template, as the database reads it.</summary>
    public static readonly Expression<Func<TaskTemplate, TeamUse>> FROM_TASK_TEMPLATE = template =>
        new TeamUse(TeamUseKind.TaskTemplate, template.Name, template.ProjectTemplate != null ? template.ProjectTemplate.Name : template.Project!.Name) { IsOfProjectTemplate = template.ProjectTemplateId != null };

    /// <summary>A Form of a project, as the database reads it.</summary>
    public static readonly Expression<Func<Form, TeamUse>> FROM_FORM = form => new TeamUse(TeamUseKind.Form, form.Name, form.Project.Name);

    /// <summary>A Form of a project template, as the database reads it.</summary>
    public static readonly Expression<Func<ProjectTemplatePart, TeamUse>> FROM_TEMPLATE_FORM = part =>
        new TeamUse(TeamUseKind.Form, part.Name, part.ProjectTemplate.Name) { IsOfProjectTemplate = true };

    /// <summary>Whether it belongs to a project template.</summary>
    public bool IsOfProjectTemplate { get; init; }
}
