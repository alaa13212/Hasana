using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.RemoteService;

namespace Hasana.Application.TaskTemplates;

/// <summary>
///     The Task templates of projects: whoever works on a project makes, changes, deletes and uses its templates, but an agent only uses them, and whoever may read the
///     project reads them. No task made from one keeps a tie to it, and nothing of a template is recorded in any activity.
/// </summary>
[RemoteService]
public interface ITaskTemplateService
{
    /// <summary>The Task templates of a project, by name; refuses with <see cref="Refusal.UnknownProject" />.</summary>
    Task<ProjectTaskTemplates> GetTemplatesAsync(long projectId, CancellationToken cancellationToken);

    /// <summary>A Task template with everything it holds; refuses with <see cref="Refusal.UnknownTaskTemplate" /> unless the caller may read its project.</summary>
    Task<TaskTemplateDetail> GetTemplateAsync(long templateId, CancellationToken cancellationToken);

    /// <summary>
    ///     Makes a Task template that holds one task of the same name, and answers its id; refuses with <see cref="Refusal.UnknownProject" />,
    ///     <see cref="Refusal.ProjectChangeNotAllowed" />, <see cref="Refusal.TaskTemplateChangeNotForAgents" /> and <see cref="Refusal.TooManyTaskTemplates" />.
    /// </summary>
    Task<long> CreateTemplateAsync(NewTaskTemplateForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Replaces what a Task template holds and changes no task. Refuses as <see cref="DeleteTemplateAsync" /> does, with <see cref="Refusal.TaskTemplateSavedMeanwhile" /> when
    ///     the template is at another version than the form names, and with <see cref="Refusal.AssigneeNotInTeam" /> or <see cref="Refusal.UnknownTeam" /> for an assignee
    ///     it adds who is no active person of the team or no team; one it already gives a task to stays.
    /// </summary>
    Task ChangeTemplateAsync(TaskTemplateForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Deletes a Task template for good, leaving the tasks made from it as they are; refuses with <see cref="Refusal.UnknownTaskTemplate" />,
    ///     <see cref="Refusal.ProjectChangeNotAllowed" /> and <see cref="Refusal.TaskTemplateChangeNotForAgents" />.
    /// </summary>
    Task DeleteTemplateAsync(long templateId, CancellationToken cancellationToken);

    /// <summary>
    ///     Makes a task and its subtasks from a Task template and answers the task's id, its dates counted from today. An assignee the caller may not assign, or who left the
    ///     team named with them or was deactivated, leaves the task in that team's Intake. Refuses with <see cref="Refusal.UnknownTaskTemplate" />,
    ///     <see cref="Refusal.ProjectChangeNotAllowed" /> and <see cref="Refusal.UnknownSection" />, making nothing.
    /// </summary>
    Task<long> CreateTaskAsync(TaskFromTemplateForm form, CancellationToken cancellationToken);

    /// <summary>Every team, with its people, that a Task template may give a task to, by name.</summary>
    Task<IReadOnlyList<TeamChoice>> GetAssigneeChoicesAsync(CancellationToken cancellationToken);
}
