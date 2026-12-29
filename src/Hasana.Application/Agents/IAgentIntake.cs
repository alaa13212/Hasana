using Hasana.Application.Intake;
using Hasana.Application.Refusals;
using Hasana.Application.Selections;

namespace Hasana.Application.Agents;

/// <summary>What an agent does with the Intakes its person may see, telling those concerned at once and with no offer to undo it; on the server only.</summary>
/// <remarks>A call for several tasks is refused with <see cref="Refusal.AgentTasksUnclear" /> when it names none, and with <see cref="AgentListTooLongException" /> when it names more than 100, before anything changes.</remarks>
public interface IAgentIntake
{
    /// <summary>The Intake of a team and of those below it as <see cref="IIntakeService.GetIntakeAsync" /> gives them, the oldest task first.</summary>
    Task<AgentIntakeList> ListAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>Asks a Requester as <see cref="IIntakeService.AskRequesterAsync" /> does.</summary>
    Task AskRequesterAsync(AskRequesterForm form, CancellationToken cancellationToken);

    /// <summary>Merges an Intake item into the task it repeats as <see cref="IIntakeService.MergeAsync" /> does.</summary>
    Task MergeAsync(MergeDuplicateForm form, CancellationToken cancellationToken);

    /// <summary>Declines Intake items as <see cref="ISelectionService.DeclineAsync" /> does.</summary>
    Task DeclineAsync(SelectionDeclineForm form, CancellationToken cancellationToken);

    /// <summary>Forwards Intake items as <see cref="ISelectionService.ForwardAsync" /> does.</summary>
    Task ForwardAsync(SelectionTeamForm form, CancellationToken cancellationToken);

    /// <summary>Claims Intake items as <see cref="ISelectionService.ClaimAsync" /> does; with no Due date each task refuses with <see cref="Refusal.IntakeAssignmentNeedsDueDate" />.</summary>
    Task ClaimAsync(SelectionClaimForm form, CancellationToken cancellationToken);
}
