using Hasana.Application.Agents;
using Hasana.Application.Agents.Tools;
using Hasana.Application.Attachments;
using Hasana.Application.Workload;

namespace Hasana.Server.Apis.Agents;

internal sealed class AgentReadTools(IAgentReader reader, IWorkloadService workload, IAttachmentLinkService links, IAgentExpectedDeliverableActs expected) : IAgentReadTools
{
    public Task<AgentTask> GetTaskAsync(long taskId, CancellationToken cancellationToken, string? commentsCursor, string? subtasksCursor) =>
        reader.GetTaskAsync(new AgentTaskRequest(taskId, commentsCursor, subtasksCursor), cancellationToken);

    public Task<AgentExpectedOptions> GetExpectedOptionsAsync(long taskId, CancellationToken cancellationToken) => expected.GetOptionsAsync(taskId, cancellationToken);

    public Task<AgentProject> GetProjectAsync(long projectId, CancellationToken cancellationToken, long? statusUpdateId) => reader.GetProjectAsync(projectId, statusUpdateId, cancellationToken);

    public Task<AgentSearchResults> SearchAsync(AgentSearchRequest search, CancellationToken cancellationToken) => reader.SearchAsync(search, cancellationToken);

    public Task<AgentPage<AgentTaskRow>> ListTasksAsync(AgentTaskListRequest list, CancellationToken cancellationToken) => reader.ListTasksAsync(list, cancellationToken);

    public Task<AgentPage<AgentTaskRow>> ListMyTasksAsync(AgentMyTasksRequest mine, CancellationToken cancellationToken) => reader.ListMyTasksAsync(mine, cancellationToken);

    public Task<AttachmentLink> GetAttachmentLinkAsync(long attachmentId, CancellationToken cancellationToken) => links.CreateAsync(attachmentId, cancellationToken);

    public Task<WorkloadDetail> GetWorkloadAsync(WorkloadQuery query, CancellationToken cancellationToken) => workload.GetAsync(query, cancellationToken);
}
