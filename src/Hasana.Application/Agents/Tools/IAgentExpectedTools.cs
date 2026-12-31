using System.ComponentModel;

namespace Hasana.Application.Agents.Tools;

/// <summary>The tools that write the Expected deliverables of a task and hand them over, each exactly as the agent's person could in the app; <c>get_task</c> reads them.</summary>
public interface IAgentExpectedTools
{
    [AgentTool("change_expected_deliverables", "Change expected deliverables")]
    [Description("Changes what a task is expected to hand over: adds the items without an id and changes those with one, takes off those in removeIds, as one change, all or none; the answer has the ids of those added, in the order sent. In a changed item, what you leave out stays. " +
                 "Those who ask for the work may, and the lead and Dispatchers of its team and the teams above (ExpectedDeliverableChangeNotAllowed otherwise), while the task is open; the assignee is told. " +
                 "An item needs a kind (get_expected_options lists them), a name or both, and a task has at most 20 once the change is made. One that is Delivered or InReview is not changed or removed until it is taken back.")]
    Task<AddedExpectedDeliverables> ChangeExpectedAsync(AgentExpectedChange change, CancellationToken cancellationToken);

    [AgentTool("hand_over_expected_deliverable", "Hand over an expected deliverable")]
    [Description("Hands over one expected deliverable that needs no approval, as anyone may who may change the task: with a link, a file, the attachmentId of an attachment on the task itself or the deliverableId of a deliverable of its review, whichever its kind carries, exactly one; and with none of them for one without a kind, which ticks it. " +
                 "The asking side is told once nothing is missing. One with an approver, or that carries a pull request, is refused as ExpectedDeliverableNeedsReview: use request_approval, or a deliverableId.")]
    Task HandOverAsync(AgentHandOver work, CancellationToken cancellationToken);

    [AgentTool("request_approval", "Request approval of expected deliverables")]
    [Description("Asks for the approval of one or more expected deliverables of a task, Missing or SentBack, all or none, as anyone may who may change the task; the person you act for becomes the Author, who never approves their own work. " +
                 "Each is asked of its approverNow; name others with reviewerIds, who must all approve, or teamId to ask them instead. Where approverNow is null or the person you act for, or those asked before can no longer be asked, name somebody, or the request is refused as MissingReviewer, which says for which ones: ask the person rather than guess. The project's Required reviewers are added. " +
                 "A pull request goes to GitHub for its approval. One that is SentBack and names nobody is asked of the same reviewers again, unless its approver changed since. " +
                 "Those asked are told at once. add_attachments adds files to the waiting round, and cancel_approval_request takes the request back.")]
    Task RequestApprovalAsync(AgentApprovalRequest request, CancellationToken cancellationToken);

    [AgentTool("cancel_approval_request", "Cancel a request for approval")]
    [Description("Cancels the request for approval of a task, for every deliverable of its review that still waits; verdicts given are kept, and the expected deliverables that waited are missing again.")]
    Task CancelApprovalRequestAsync([Description("The task's id.")] long taskId, CancellationToken cancellationToken);

    [AgentTool("take_back_expected_deliverable", "Take back an expected deliverable")]
    [Description("Makes an expected deliverable that was handed over missing again, while the task is open; its link or file stays on the task. One that is InReview is refused as ExpectedDeliverableInReview: cancel_approval_request takes that back. One that is Missing or SentBack is refused as ExpectedDeliverableNotHandedOver, and one that is NotNeeded as ExpectedDeliverableNotNeeded: put_back_expected_deliverable is for that.")]
    Task TakeBackAsync(
        [Description("The task's id.")] long taskId,
        [Description("The id of the expected deliverable, as get_task gives it.")] long expectedId,
        CancellationToken cancellationToken);

    [AgentTool("mark_expected_not_needed", "Mark an expected deliverable as not needed")]
    [Description("Marks an expected deliverable that is Missing or SentBack as not needed, with a reason the asking side is told. It stays listed and no longer counts as missing.")]
    Task MarkNotNeededAsync(
        [Description("The task's id.")] long taskId,
        [Description("The id of the expected deliverable, as get_task gives it.")] long expectedId,
        [Description("Why it is not needed, as plain text.")] string reason,
        CancellationToken cancellationToken);

    [AgentTool("put_back_expected_deliverable", "Put back an expected deliverable")]
    [Description("Puts an expected deliverable marked as not needed back among what is needed, for those who may change the list and for whoever marked it; the assignee is told.")]
    Task PutBackAsync(
        [Description("The task's id.")] long taskId,
        [Description("The id of the expected deliverable, as get_task gives it.")] long expectedId,
        CancellationToken cancellationToken);
}
