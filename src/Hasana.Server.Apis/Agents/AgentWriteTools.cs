using System.ComponentModel;
using Hasana.Application.Agents;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using ModelContextProtocol.Server;

namespace Hasana.Server.Apis.Agents;

/// <summary>The tools that change things, each exactly as the agent's person could in the app; a connection that may only read gets none.</summary>
[McpServerToolType]
internal sealed class AgentWriteTools(IAgentWriter writer, ITaskService tasks)
{
    [McpServerTool(Name = "create_task", Title = "Create a task", UseStructuredContent = true)]
    [Description("Creates a task in a project, in a section if given, with a Markdown description (Mentions are links such as [Huda](hasana:person/12)). " +
                 "Give requestToTeamId to ask a team for the work: the task then waits in its Intake. Files (name and Base64 content) and http or https links are attached to it, " +
                 "under the size limit and the malware scan of the app.")]
    public async Task<CreatedItem> CreateTaskAsync(NewAgentTask task, CancellationToken cancellationToken) => new(await writer.CreateTaskAsync(task, cancellationToken));

    [McpServerTool(Name = "create_subtasks", Title = "Create subtasks", UseStructuredContent = true)]
    [Description("Creates subtasks under a task in the order sent, in a section among its subtasks if given: last by default, first with isAtStart, or after the subtask afterSubtaskId.")]
    public async Task<CreatedSubtasks> CreateSubtasksAsync(NewAgentSubtasks subtasks, CancellationToken cancellationToken) => new(await writer.CreateSubtasksAsync(subtasks, cancellationToken));

    [McpServerTool(Name = "move_subtask", Title = "Move a subtask")]
    [Description("Moves a subtask to a section among its parent's subtasks (none for no section) and a place in it: last by default, first with isAtStart, or after the subtask afterSubtaskId.")]
    public Task MoveSubtaskAsync(AgentSubtaskMove move, CancellationToken cancellationToken) => writer.MoveSubtaskAsync(move, cancellationToken);

    [McpServerTool(Name = "update_task", Title = "Update a task")]
    [Description("Changes a task's name, description, assignee, section, tags and custom field values; what you leave out stays. " +
                 "A new description needs previousDescription, the description get_task gave: a change by someone else since is refused. " +
                 "The assignee must be in the task's team; handing the task to another team is refused. sectionId 0 means no section.")]
    public Task UpdateTaskAsync(AgentTaskUpdate update, CancellationToken cancellationToken) => writer.UpdateTaskAsync(update, cancellationToken);

    [McpServerTool(Name = "change_due_date", Title = "Change the due date")]
    [Description("Changes a task's Due date, or clears it with no dueDate, with an optional preset reason and text.")]
    public Task ChangeDueDateAsync(ChangeDueDateForm dueDate, CancellationToken cancellationToken) => tasks.ChangeDueDateAsync(dueDate, cancellationToken);

    [McpServerTool(Name = "set_completed", Title = "Complete or reopen a task")]
    [Description("Marks a task Done, or puts it back to To do with isCompleted false; a status a review or decision sets is refused.")]
    public Task SetCompletedAsync(long taskId, bool isCompleted, CancellationToken cancellationToken) =>
        tasks.SetStatusAsync(new TaskStatusForm { TaskId = taskId, Status = isCompleted ? WorkStatus.Done : WorkStatus.ToDo }, cancellationToken);

    [McpServerTool(Name = "add_comment", Title = "Add a comment", UseStructuredContent = true)]
    [Description("Comments on a task as Markdown (Mentions are links such as [Huda](hasana:person/12)), with files (name and Base64 content) and http or https links; a comment may be only attachments.")]
    public async Task<CreatedItem> AddCommentAsync(NewAgentComment comment, CancellationToken cancellationToken) => new(await writer.AddCommentAsync(comment, cancellationToken));

    [McpServerTool(Name = "add_attachments", Title = "Attach files and links")]
    [Description("Attaches files (name and Base64 content) and http or https links to a task, or, with deliverableId and round as get_task shows them, to a waiting review round.")]
    public Task AddAttachmentsAsync(NewAgentAttachments attachments, CancellationToken cancellationToken) => writer.AddAttachmentsAsync(attachments, cancellationToken);
}
