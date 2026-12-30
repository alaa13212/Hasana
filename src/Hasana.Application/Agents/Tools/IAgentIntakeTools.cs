using System.ComponentModel;
using Hasana.Domain.Agents;

namespace Hasana.Application.Agents.Tools;

/// <summary>The tools for triage in the Intakes of teams, each exactly as the agent's person could; returning a task to an Intake and Hand-off are left to people.</summary>
public interface IAgentIntakeTools
{
    [AgentTool("list_intake", "List an Intake", Access = AgentAccess.ReadOnly)]
    [Description("The Intake of a team and of every team below it, the team itself first. tasks holds those waiting with no person, the oldest first, each with its Requester, Suggested assignee, Requested date, how long it has waited (waitingSince, waitingHours), whether the team's Triage target has passed, whether it is an Outside request and, for a task an assignee returned, their note (returnNote); toReassign holds the open tasks whose assignee is not in the team or is deactivated; hiddenCount is how many more tasks wait there that the person may not read. " +
                 "members gives each member's load (open tasks, those due this week, those in review and the reviews waiting on them) beside memberCapacity, how many open tasks a member is meant to have, and only for a team the person triages. " +
                 "Triage with update_task (assigneeId and dueDate), ask_requester, decline_intake, merge_duplicate or forward_intake; claim_intake takes tasks for the person. " +
                 AgentToolText.OUTSIDE_REQUESTS)]
    Task<AgentIntakeList> ListIntakeAsync([Description("The team's id.")] long teamId, CancellationToken cancellationToken);

    [AgentTool("ask_requester", "Ask the Requester")]
    [Description("Asks the Requester of a task waiting in an Intake a question, as Markdown, kept as a comment on the task, which stays in the Intake; for those who triage it. Refused as NoRequester when it has none, as an Outside request does at first. " +
                 AgentToolText.TRIAGE_IS_FINAL)]
    Task AskRequesterAsync([Description("The task's id.")] long taskId, [Description("The question as Markdown.")] string question, CancellationToken cancellationToken);

    [AgentTool("decline_intake", "Decline Intake items")]
    [Description("Declines tasks waiting in an Intake with one reason for all, leaving each Rejected; for those who triage them. " + AgentToolText.INTAKE_TASKS + AgentToolText.TRIAGE_IS_FINAL)]
    Task DeclineIntakeAsync(
        [Description(AgentToolText.INTAKE_TASK_IDS)] IReadOnlyList<long> taskIds,
        [Description("Why, for the Requester to read.")] string reason,
        CancellationToken cancellationToken);

    [AgentTool("merge_duplicate", "Merge as duplicate")]
    [Description("Closes a task waiting in an Intake as Rejected because another task asks for the same work; its Likes and dependencies go to the task that stays. For those who triage it; refused as MergeIntoItself or MergeIntoRejected for an original that cannot stay. Find the original with search. " +
                 AgentToolText.TRIAGE_IS_FINAL)]
    Task MergeDuplicateAsync([Description("The id of the duplicate, which waits in an Intake.")] long taskId, [Description("The id of the task that stays.")] long originalId, CancellationToken cancellationToken);

    [AgentTool("forward_intake", "Forward Intake items")]
    [Description("Moves tasks waiting in an Intake to the Intake of one other team, keeping each one's Requester and Suggested assignee; one without a Requester gets the person you act for. For those who triage them. A task that has an assignee is not forwarded: handing it off is left to people. " +
                 AgentToolText.INTAKE_TASKS + AgentToolText.TRIAGE_IS_FINAL)]
    Task ForwardIntakeAsync(
        [Description(AgentToolText.INTAKE_TASK_IDS)] IReadOnlyList<long> taskIds,
        [Description("The id of the team to forward to.")] long teamId,
        CancellationToken cancellationToken);

    [AgentTool("claim_intake", "Claim Intake items")]
    [Description("Assigns tasks waiting in an Intake to the person you act for, a member of the team who does not triage it, where it allows claiming (ClaimNotAllowed otherwise); its lead and Dispatchers assign themselves with update_task. dueDate becomes the Due date of all of them and has to be named even when a task has a Requested date; without it each is refused as IntakeAssignmentNeedsDueDate. Ask the person for it rather than guess. " +
                 AgentToolText.INTAKE_TASKS + AgentToolText.TRIAGE_IS_FINAL)]
    Task ClaimIntakeAsync(
        [Description(AgentToolText.INTAKE_TASK_IDS)] IReadOnlyList<long> taskIds,
        CancellationToken cancellationToken,
        [Description("The Due date all of them get.")][Needed] DateOnly? dueDate = null);
}
