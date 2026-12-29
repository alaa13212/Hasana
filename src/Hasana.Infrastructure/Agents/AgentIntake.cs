using Hasana.Application.Agents;
using Hasana.Application.Intake;
using Hasana.Application.Selections;

namespace Hasana.Infrastructure.Agents;

internal sealed class AgentIntake(IIntakeService intake, ISelectionService selections, TimeProvider clock) : IAgentIntake
{
    public async Task<AgentIntakeList> ListAsync(long teamId, CancellationToken cancellationToken)
    {
        IReadOnlyList<IntakeGroup> groups = await intake.GetIntakeAsync(new IntakeQuery { TeamId = teamId }, cancellationToken);
        DateTimeOffset now = clock.GetUtcNow();
        return new AgentIntakeList(groups.Select(group => AgentIntakeTeam.From(group, now)).ToList());
    }

    public Task AskRequesterAsync(AskRequesterForm form, CancellationToken cancellationToken) => intake.AskRequesterAsync(form, cancellationToken);

    public Task MergeAsync(MergeDuplicateForm form, CancellationToken cancellationToken) => intake.MergeAsync(form, cancellationToken);

    public Task DeclineAsync(SelectionDeclineForm form, CancellationToken cancellationToken)
    {
        RequireTasks(form);
        return selections.DeclineAsync(form, cancellationToken);
    }

    public Task ForwardAsync(SelectionTeamForm form, CancellationToken cancellationToken)
    {
        RequireTasks(form);
        return selections.ForwardAsync(form, cancellationToken);
    }

    public Task ClaimAsync(SelectionClaimForm form, CancellationToken cancellationToken)
    {
        RequireTasks(form);
        return selections.ClaimAsync(form, cancellationToken);
    }

    /// <summary>Refuses a call that names no task, or more than one call takes.</summary>
    private static void RequireTasks(ISelectionForm form) => AgentList.HasSeveralTasks(null, form.TaskIds);
}
