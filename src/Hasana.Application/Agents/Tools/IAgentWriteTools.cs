using System.ComponentModel;
using Hasana.Application.Projects;
using Hasana.Application.Tasks;

namespace Hasana.Application.Agents.Tools;

/// <summary>The tools that change things, each exactly as the agent's person could in the app; a connection that may only read gets none.</summary>
public interface IAgentWriteTools
{
    [AgentTool("create_task", "Create a task")]
    [Description("Creates a task in a project, in a section if given, with a Markdown description (Mentions are links such as [Huda](hasana:person/12)). " +
                 AgentToolText.WRITTEN_MARKDOWN +
                 AgentToolText.BRACKETED_NAME +
                 "Give requestToTeamId to ask a team for the work, as assigning a task to a team does in the app: the task then waits in its Intake, which holds no Start date, so a startDate with requestToTeamId is refused. A team that takes work only through its forms refuses with FormRequired and names each form: read one with get_form and send it with send_form instead. Give dueDate, and a startDate on or before it, to plan the dates as the app does; give repeat (a kind such as Weekly with weekdays, or Monthly with an interval) to make the task repeat from its dueDate, which a repeat needs. isMilestone marks it a Milestone, which only a Delivery project owns (MilestoneNeedsDeliveryProject otherwise): its dueDate is then a plain date with no Start date. Everything the call does happens, or nothing does. Files (name and Base64 content) and http or https links are attached to it, at most 100 of each, " +
                 "under the size limit and the malware scan of the app. " +
                 "With templateId, a Task template of the project from list_task_templates, the task and its subtasks are made as the template says, its dates counted in Working days from today and a task for whoever uses it given to the person you act for. " +
                 "It then takes only projectId, name and sectionId beside it, and anything else is refused as AgentPartNotWithTemplate: change the task afterwards with update_task and change_dates. " +
                 "The answer's fromTemplate names what was left out in leftOut, and in divertedTasks each task that waits in a team's Intake or goes without its planned person, dates or Repeat; tell the person of both.")]
    Task<AgentMadeTask> CreateTaskAsync(NewAgentTask task, CancellationToken cancellationToken);

    [AgentTool("create_subtasks", "Create subtasks")]
    [Description("Creates subtasks, at most 100 in one call, under a task in the order sent, in a section among its subtasks if given: last by default, first with place.isAtStart, or after the subtask place.afterSubtaskId. " +
                 AgentToolText.BRACKETED_NAME)]
    Task<CreatedSubtasks> CreateSubtasksAsync(NewAgentSubtasks subtasks, CancellationToken cancellationToken);

    [AgentTool("move_subtask", "Move a subtask")]
    [Description("Moves a subtask to a section among its parent's subtasks (none for no section) and a place in it: last by default, first with place.isAtStart, or after the subtask place.afterSubtaskId.")]
    Task MoveSubtaskAsync(AgentSubtaskMove move, CancellationToken cancellationToken);

    [AgentTool("update_task", "Update tasks")]
    [Description("Changes a task's name, description, assignee, section, tags, custom field values, Repeat (repeat with no kind stops it), Related tasks and Milestone mark; what you leave out stays. Each list takes at most 100 entries in one call. " +
                 AgentToolText.WRITTEN_MARKDOWN +
                 AgentToolText.BRACKETED_NAME +
                 "isMilestone true marks the task a Milestone, dropping its Start date and Original due date, which only a Delivery project owns (MilestoneNeedsDeliveryProject otherwise); false makes it an ordinary task again, its date becoming its Due date, but not while it is assigned to a team, with no person, that takes work only through its forms (FormRequiredForMilestone). " +
                 "addRelatedTaskIds and removeRelatedLinkIds (the linkId of a related task) relate and unrelate tasks as the person could: it never blocks or moves anything, it is refused with a task or its own parent or subtask, and over 100 per task. " +
                 "A new description replaces whatever it says now, so read it with get_task first; what it replaces stays in the task's Activity history. " +
                 AgentToolText.ONE_OR_SEVERAL_TASKS +
                 "Several tasks take only assigneeId with dueDate, sectionId with projectId, addTags, removeTags and fields; anything else is refused as AgentChangeForOneTaskOnly. For several tasks addTags, removeTags and fields each take at most 10 entries in one call. They take tags one of their projects lists already, a field of a project they all are in, and a section of projectId, which may be left out when they share one project; My Tasks sections are not for agents. " +
                 "The assignee must be in the task's team; a teamId other than its team asks to hand the task to another team, which is refused; forward_intake sends one that waits in an Intake. Assigning a task that waits in an Intake needs dueDate, its Due date, even when it has a Requested date (IntakeAssignmentNeedsDueDate otherwise): ask the person rather than guess. dueDate is refused as AgentDueDateOnlyFromIntake without assigneeId or for a task that waits in no Intake: change_dates moves those. sectionId 0 means no section.")]
    Task UpdateTaskAsync(AgentTaskUpdate update, CancellationToken cancellationToken);

    [AgentTool("update_project", "Update a project")]
    [Description("Changes a project's Overview text (its description) as Markdown, with the people it newly mentions told, its Project owner and a Delivery project's dates; what is left out stays. " +
                 AgentToolText.WRITTEN_MARKDOWN +
                 "A new description replaces whatever it says now, so read it with get_project first; what it replaces stays in the Project activity. " +
                 "ownerId names a person who works on the owning team's projects, who is told, or 0 for no owner. " +
                 "A Delivery project's start and targetFinish each take a date, or no date to clear it; the first Target finish stays as it was, a start after the Target finish is refused as ProjectStartAfterTargetFinish, and a Backlog's as ProjectDatesNeedDeliveryProject.")]
    Task UpdateProjectAsync(AgentProjectUpdate update, CancellationToken cancellationToken);

    [AgentTool("post_status_update", "Post a status update")]
    [Description("Posts a Status update on a Delivery project: its value, a title and two Markdown parts, the current progress and what is next (Mentions are links such as [Huda](hasana:person/12), and those mentioned are told; nobody else is). " +
                 AgentToolText.WRITTEN_MARKDOWN +
                 "Hasana takes the snapshot of task and milestone progress itself. A Complete update completes the project, and any other value reopens a completed one.")]
    Task<CreatedItem> PostStatusUpdateAsync(NewStatusUpdateForm statusUpdate, CancellationToken cancellationToken);

    [AgentTool("edit_status_update", "Edit a status update")]
    [Description("Changes a Status update's value, title or Markdown parts; what is left out stays. " + AgentToolText.WRITTEN_MARKDOWN + "It keeps its snapshot and posting date and shows as Edited.")]
    Task EditStatusUpdateAsync(AgentStatusUpdateEdit statusUpdate, CancellationToken cancellationToken);

    [AgentTool("delete_status_update", "Delete a status update")]
    [Description("Deletes a Status update for good.")]
    Task DeleteStatusUpdateAsync([Description("The id of the Status update.")] long statusUpdateId, CancellationToken cancellationToken);

    [AgentTool("set_project_completed", "Complete or reopen a project")]
    [Description("Completes a Delivery project, even with open tasks, or reopens it with isCompleted false; both are recorded in its Project activity. " +
                 "Completing a Backlog is refused as StatusUpdateNeedsDeliveryProject, since a Backlog never completes, and completing a Delivery project as ProjectCompletionNeedsCompleteUpdate unless the project's latest Status update is Complete: post_status_update with value Complete completes it in one step, and any other value reopens it.")]
    Task SetProjectCompletedAsync(
        [Description("The project's id.")] long projectId,
        [Description("Whether the project is to be completed; false reopens it.")] bool isCompleted,
        CancellationToken cancellationToken);

    [AgentTool("change_dates", "Change dates")]
    [Description("Moves a task's Due date (due), Start date (start) or both: what you leave out stays, and a due or start with no date clears it. Ask for a reason (reasonPreset, reasonText) only when the Due date moves; it is optional. " +
                 AgentToolText.ONE_OR_SEVERAL_TASKS +
                 "For several, dependents not among them shift, and the answer has movedCount, how many had another date, in place of due, start, isMilestone and didStopRepeat. " +
                 "Those concerned are told at once. Moving dates later shifts the task's dependents as each one's project's Shift mode says: the answer lists them in shifted, with their old and new dates, " +
                 "and those left in conflict in kept, with why (Closed, Paused, NoRight or ShiftModeNone). The answer's undoToken undoes the change of every task and every shift with undo_date_change until its undoExpiresAt.")]
    Task<AgentDatesResult> ChangeDatesAsync(AgentDatesChange dates, CancellationToken cancellationToken);

    [AgentTool("undo_date_change", "Undo a date change")]
    [Description("Undoes a change_dates change, or the shifts of a change_dependencies change, by its undoToken, for a short time after it, as if it never happened; those told of it are told the dates are back. " +
                 "Refused as UndoDatesChangedSince when a date it moved has changed since.")]
    Task UndoDateChangeAsync([Description("The undoToken the change answered with.")] Guid undoToken, CancellationToken cancellationToken);

    [AgentTool("change_dependencies", "Change a task's dependencies")]
    [Description("Takes away the dependencies named in remove, then adds those in add, on the task taskId, all or none; each of the two takes at most 30 links in one call, and a link named twice in one is taken once, as named last. Each link names the otherTaskId, a direction (BlockedBy, the default, when the other task blocks this one; Blocking when this task blocks the other) " +
                 "and, in add, a type: FinishToStart by default, StartToStart, FinishToFinish or StartToFinish; adding a link the two tasks already have changes its type. A circle is refused as DependencyCycle and more than 30 dependencies and dependents together as DependencyLimitReached. " +
                 "Both tasks must be readable, and one of them changeable. A blocked task that now overlaps the task it waits on shifts later as its project's Shift mode says, with its dependents: " +
                 "the answer lists shifted and kept tasks as change_dates does, and its undoToken undoes the shifts, not the links, with undo_date_change.")]
    Task<DateChangeResult> ChangeDependenciesAsync(AgentDependencyChange change, CancellationToken cancellationToken);

    [AgentTool("set_completed", "Complete or reopen tasks")]
    [Description("Marks a task Done, or puts it back to To do with isCompleted false; a status a review or decision sets is refused. " +
                 AgentToolText.ONE_OR_SEVERAL_TASKS +
                 "Several tasks are not completed while a review or any Decision request of one is open. This has no Undo. " +
                 "Tasks with expected deliverables missing are completed all the same: the answer names those in completedWithMissing, each with what is missing, so tell the person.")]
    Task<AgentCompletionResult> SetCompletedAsync(
        [Description("Whether the tasks are to be Done; false puts them back to To do.")] bool isCompleted,
        CancellationToken cancellationToken,
        [Description(AgentTaskText.ONE)] long? taskId = null,
        [Description(AgentTaskText.SEVERAL)] IReadOnlyList<long>? taskIds = null);

    [AgentTool("add_comment", "Add a comment")]
    [Description("Comments as Markdown (Mentions are links such as [Huda](hasana:person/12)) on a task, with files (name and Base64 content) and http or https links, at most 100 together, where a comment may be only attachments; or, with statusUpdateId instead of taskId, on a Status update, in words only. Exactly one of taskId and statusUpdateId is required. " +
                 AgentToolText.WRITTEN_MARKDOWN)]
    Task<CreatedItem> AddCommentAsync(NewAgentComment comment, CancellationToken cancellationToken);

    [AgentTool("add_attachments", "Attach files and links")]
    [Description("Attaches files (name and Base64 content) and http or https links, at most 100 of each in one call, to a task, or, with deliverableId and round as get_task shows them, to a waiting review round. This hands no expected deliverable over: hand_over_expected_deliverable does.")]
    Task AddAttachmentsAsync(NewAgentAttachments attachments, CancellationToken cancellationToken);
}
