using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Selections;
using Hasana.Application.TaskTemplates;

namespace Hasana.Application.Agents;

/// <summary>What an agent does that takes several steps of the Application services; each step is the person's, on the server only.</summary>
/// <remarks>Refuses a call with a list longer than its limit, before anything is held or changed, with <see cref="AgentListTooLongException" />.</remarks>
public interface IAgentWriter
{
    /// <summary>
    ///     Creates a task as the person could in the app, from a Task template as <see cref="ITaskTemplateService.CreateTaskAsync" /> does when one is named; refuses with
    ///     <see cref="Refusal.UnknownTaskTemplate" /> a template of another project, and with <see cref="Refusal.AgentPartNotWithTemplate" /> what the template sets.
    /// </summary>
    Task<AgentMadeTask> CreateTaskAsync(NewAgentTask task, CancellationToken cancellationToken);

    /// <summary>Creates subtasks in the order sent, and answers their ids in that order.</summary>
    Task<IReadOnlyList<long>> CreateSubtasksAsync(NewAgentSubtasks subtasks, CancellationToken cancellationToken);

    /// <summary>Moves a subtask to a section and a place in it.</summary>
    Task MoveSubtaskAsync(AgentSubtaskMove move, CancellationToken cancellationToken);

    /// <summary>Changes what the update names of a task, or of each of several as <see cref="ISelectionService" /> does, all or none.</summary>
    Task UpdateTaskAsync(AgentTaskUpdate update, CancellationToken cancellationToken);

    /// <summary>Changes a project's Overview text as <see cref="Projects.IProjectOverviewService.DescribeProjectAsync" /> does.</summary>
    Task UpdateProjectAsync(AgentProjectUpdate update, CancellationToken cancellationToken);

    /// <summary>
    ///     Changes what a portfolio lists, then sets the values of its fields, as <see cref="IPortfolioService.ChangeItemsAsync" /> and
    ///     <see cref="IPortfolioFieldService.SetValueAsync" /> do; a refusal of any part leaves all of it undone.
    /// </summary>
    Task UpdatePortfolioAsync(PortfolioItemsForm items, IReadOnlyList<AgentPortfolioFieldChange> fieldValues, CancellationToken cancellationToken);

    /// <summary>Posts a Status update as <see cref="Projects.IStatusUpdateService.PostAsync" /> does.</summary>
    Task<long> PostStatusUpdateAsync(NewStatusUpdateForm form, CancellationToken cancellationToken);

    /// <summary>Changes what the edit names of a Status update, as <see cref="Projects.IStatusUpdateService.EditAsync" /> does.</summary>
    Task EditStatusUpdateAsync(AgentStatusUpdateEdit edit, CancellationToken cancellationToken);

    /// <summary>Completes or reopens a Delivery project as <see cref="Projects.IProjectService.SetCompletedAsync" /> does.</summary>
    Task SetProjectCompletedAsync(ProjectCompletionForm form, CancellationToken cancellationToken);

    /// <summary>Deletes a Status update as <see cref="Projects.IStatusUpdateService.DeleteAsync" /> does.</summary>
    Task DeleteStatusUpdateAsync(long statusUpdateId, CancellationToken cancellationToken);

    /// <summary>Moves a task's dates as <see cref="Tasks.ITaskDateService.ChangeDatesAsync" /> does, or those of several as <see cref="ISelectionService.ChangeDatesAsync" /> does, telling those concerned at once.</summary>
    Task<AgentDatesResult> ChangeDatesAsync(AgentDatesChange change, CancellationToken cancellationToken);

    /// <summary>Undoes a move as <see cref="Tasks.ITaskDateService.UndoDateChangeAsync" /> does.</summary>
    Task UndoDateChangeAsync(Guid undoToken, CancellationToken cancellationToken);

    /// <summary>
    ///     Takes away and then adds the dependencies of one task the change names, each as <see cref="Tasks.IDependencyService" /> does, all or none.
    ///     A link named twice counts as last named, and every named task must be one the caller may read. Answers the shifts the added ones made
    ///     with one token that undoes them, telling those concerned at once.
    /// </summary>
    Task<Tasks.DateChangeResult> ChangeDependenciesAsync(AgentDependencyChange change, CancellationToken cancellationToken);

    /// <summary>Marks a task Done or To do as <see cref="Tasks.ITaskService.SetStatusAsync" /> does, or several as <see cref="ISelectionService.SetStatusAsync" /> does, and answers which Expected deliverables the completed ones went without.</summary>
    Task<AgentCompletionResult> SetCompletedAsync(AgentCompletion completion, CancellationToken cancellationToken);

    /// <summary>Adds a comment with its files and links, and answers its id.</summary>
    Task<long> AddCommentAsync(NewAgentComment comment, CancellationToken cancellationToken);

    /// <summary>Attaches files and links to a task or a waiting round of one of its reviews.</summary>
    Task AddAttachmentsAsync(NewAgentAttachments attachments, CancellationToken cancellationToken);
}
