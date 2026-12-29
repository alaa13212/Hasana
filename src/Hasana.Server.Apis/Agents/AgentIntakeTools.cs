using Hasana.Application.Agents;
using Hasana.Application.Agents.Tools;
using Hasana.Application.Intake;
using Hasana.Application.Selections;

namespace Hasana.Server.Apis.Agents;

internal sealed class AgentIntakeTools(IAgentIntake intake) : IAgentIntakeTools
{
    public Task<AgentIntakeList> ListIntakeAsync(long teamId, CancellationToken cancellationToken) => intake.ListAsync(teamId, cancellationToken);

    public Task AskRequesterAsync(long taskId, string question, CancellationToken cancellationToken) =>
        intake.AskRequesterAsync(new AskRequesterForm { TaskId = taskId, Question = question }, cancellationToken);

    public Task DeclineIntakeAsync(IReadOnlyList<long> taskIds, string reason, CancellationToken cancellationToken) =>
        intake.DeclineAsync(new SelectionDeclineForm { TaskIds = [.. taskIds], Reason = reason }, cancellationToken);

    public Task MergeDuplicateAsync(long taskId, long originalId, CancellationToken cancellationToken) =>
        intake.MergeAsync(new MergeDuplicateForm { TaskId = taskId, OriginalId = originalId }, cancellationToken);

    public Task ForwardIntakeAsync(IReadOnlyList<long> taskIds, long teamId, CancellationToken cancellationToken) =>
        intake.ForwardAsync(new SelectionTeamForm { TaskIds = [.. taskIds], TeamId = teamId }, cancellationToken);

    public Task ClaimIntakeAsync(IReadOnlyList<long> taskIds, CancellationToken cancellationToken, DateOnly? dueDate) =>
        intake.ClaimAsync(new SelectionClaimForm { TaskIds = [.. taskIds], DueDate = dueDate }, cancellationToken);
}
