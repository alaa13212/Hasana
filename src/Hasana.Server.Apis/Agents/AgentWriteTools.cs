using Hasana.Application.Agents;
using Hasana.Application.Agents.Tools;
using Hasana.Application.Projects;
using Hasana.Application.Tasks;

namespace Hasana.Server.Apis.Agents;

internal sealed class AgentWriteTools(IAgentWriter writer) : IAgentWriteTools
{
    public Task<AgentMadeTask> CreateTaskAsync(NewAgentTask task, CancellationToken cancellationToken) => writer.CreateTaskAsync(task, cancellationToken);

    public async Task<CreatedSubtasks> CreateSubtasksAsync(NewAgentSubtasks subtasks, CancellationToken cancellationToken) => new(await writer.CreateSubtasksAsync(subtasks, cancellationToken));

    public Task MoveSubtaskAsync(AgentSubtaskMove move, CancellationToken cancellationToken) => writer.MoveSubtaskAsync(move, cancellationToken);

    public Task UpdateTaskAsync(AgentTaskUpdate update, CancellationToken cancellationToken) => writer.UpdateTaskAsync(update, cancellationToken);

    public Task UpdateProjectAsync(AgentProjectUpdate update, CancellationToken cancellationToken) => writer.UpdateProjectAsync(update, cancellationToken);

    public async Task<CreatedItem> PostStatusUpdateAsync(NewStatusUpdateForm statusUpdate, CancellationToken cancellationToken) => new(await writer.PostStatusUpdateAsync(statusUpdate, cancellationToken));

    public Task EditStatusUpdateAsync(AgentStatusUpdateEdit statusUpdate, CancellationToken cancellationToken) => writer.EditStatusUpdateAsync(statusUpdate, cancellationToken);

    public Task DeleteStatusUpdateAsync(long statusUpdateId, CancellationToken cancellationToken) => writer.DeleteStatusUpdateAsync(statusUpdateId, cancellationToken);

    public Task SetProjectCompletedAsync(long projectId, bool isCompleted, CancellationToken cancellationToken) =>
        writer.SetProjectCompletedAsync(new ProjectCompletionForm { ProjectId = projectId, IsCompleted = isCompleted }, cancellationToken);

    public Task<AgentDatesResult> ChangeDatesAsync(AgentDatesChange dates, CancellationToken cancellationToken) => writer.ChangeDatesAsync(dates, cancellationToken);

    public Task UndoDateChangeAsync(Guid undoToken, CancellationToken cancellationToken) => writer.UndoDateChangeAsync(undoToken, cancellationToken);

    public Task<DateChangeResult> ChangeDependenciesAsync(AgentDependencyChange change, CancellationToken cancellationToken) => writer.ChangeDependenciesAsync(change, cancellationToken);

    public Task<AgentCompletionResult> SetCompletedAsync(bool isCompleted, CancellationToken cancellationToken, long? taskId, IReadOnlyList<long>? taskIds) =>
        writer.SetCompletedAsync(new AgentCompletion(isCompleted, taskId, taskIds), cancellationToken);

    public async Task<CreatedItem> AddCommentAsync(NewAgentComment comment, CancellationToken cancellationToken) => new(await writer.AddCommentAsync(comment, cancellationToken));

    public Task AddAttachmentsAsync(NewAgentAttachments attachments, CancellationToken cancellationToken) => writer.AddAttachmentsAsync(attachments, cancellationToken);
}
