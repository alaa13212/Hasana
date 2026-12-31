using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.RichText;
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
    ///     Replaces what a Task template holds, leaving what the caller may not read and the descriptions of its saved tasks, and changes no task. Refuses as <see cref="DeleteTemplateAsync" /> and
    ///     <see cref="TaskTemplateForm.CheckTasks" /> say, with <see cref="Refusal.TaskTemplateSavedMeanwhile" /> at another version than the form's, with a
    ///     <see cref="TemplateAssigneesRefusedException" />, and as by hand for any other part it adds and may not; what the template holds already may stay.
    /// </summary>
    Task ChangeTemplateAsync(TaskTemplateForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Replaces the description of a saved task of a Task template, whatever it says now, and leaves the version that <see cref="ChangeTemplateAsync" /> names; refuses as
    ///     <see cref="DeleteTemplateAsync" /> does and with <see cref="Refusal.InvalidTemplateTasks" /> for a task that is not in the template.
    /// </summary>
    Task<SavedDescription> DescribeTaskAsync(TemplateTaskDescriptionForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Deletes a Task template, leaving the tasks made from it as they are; refuses with <see cref="Refusal.UnknownTaskTemplate" />,
    ///     <see cref="Refusal.ProjectChangeNotAllowed" /> and <see cref="Refusal.TaskTemplateChangeNotForAgents" />.
    /// </summary>
    Task DeleteTemplateAsync(long templateId, CancellationToken cancellationToken);

    /// <summary>
    ///     Makes a task and its subtasks from a Task template, its dates counted from today, and answers it with what was left out. A task whose assignee the caller may not
    ///     assign, or who is gone, lands in their team's Intake; one for another team has no Repeat. Refuses, making nothing, with <see cref="Refusal.UnknownTaskTemplate" />,
    ///     <see cref="Refusal.ProjectChangeNotAllowed" />, <see cref="Refusal.UnknownSection" /> and, after a save at that moment, <see cref="Refusal.TaskTemplateSavedMeanwhile" />.
    /// </summary>
    Task<TaskFromTemplate> CreateTaskAsync(TaskFromTemplateForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Copies a Task template the caller may read to a project, and answers the copy with what was left out: the fields and tags the project lacks, the Milestones of a
    ///     template copied to a Backlog, the other projects the caller may not read and the files that cannot be opened. Fields match by name and kind, and their options by name. Refuses as
    ///     <see cref="CreateTemplateAsync" /> does and with <see cref="Refusal.UnknownTaskTemplate" />.
    /// </summary>
    Task<SavedTaskTemplate> CopyTemplateAsync(CopyTaskTemplateForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Makes a Task template from a task and its subtasks, all of them as open work, and answers it with what was left out of what the caller may read; the task stays as it is. Its dates count from
    ///     the Start date of the task, or from the day it was made. Refuses as <see cref="CreateTemplateAsync" /> does and with <see cref="Refusal.UnknownTask" />,
    ///     <see cref="Refusal.TaskNotInProject" /> and <see cref="Refusal.TooManyTemplateSubtasks" />.
    /// </summary>
    Task<SavedTaskTemplate> SaveTaskAsTemplateAsync(TaskAsTemplateForm form, CancellationToken cancellationToken);

    /// <summary>Every team, with its people, that a Task template may give a task to, by name.</summary>
    Task<IReadOnlyList<TeamChoice>> GetAssigneeChoicesAsync(CancellationToken cancellationToken);

    /// <summary>What the caller picks from for an Expected deliverable of the template's tasks; refuses as <see cref="DeleteTemplateAsync" /> does.</summary>
    Task<ExpectedDeliverableOptions> GetExpectedOptionsAsync(long templateId, CancellationToken cancellationToken);
}
