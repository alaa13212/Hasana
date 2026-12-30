using Hasana.Application.People;
using Hasana.Application.Forms;
using Hasana.Application.Refusals;
using Hasana.Application.RichText;
using Hasana.RemoteService;

namespace Hasana.Application.Tasks;

[RemoteService]
public interface ITaskService
{
    /// <summary>A task as its pane shows it; refuses with <see cref="Refusal.UnknownTask" />.</summary>
    Task<TaskDetail> GetTaskAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>What the caller may change of each task from its row, by the rules of <see cref="AssignTaskAsync" /> and <see cref="ITaskDateService.ChangeDatesAsync" />; a task they may not read is left out.</summary>
    Task<IReadOnlyList<TaskRowRights>> GetRowRightsAsync(TaskRowRightsQuery query, CancellationToken cancellationToken);

    /// <summary>Adds a To do task named in one step after the last task of the section, for whoever works on the owning team's projects, and answers its id.</summary>
    /// <remarks>
    ///     Refuses others with <see cref="Refusal.ProjectChangeNotAllowed" />, its assignee, the caller when it has an <see cref="QuickAddForm.OwnDueDate" />, as assigning a task
    ///     does, and a <see cref="QuickAddForm.DueDate" /> with <see cref="Refusal.DueDateNotAllowed" /> unless the task is the caller's or they lead or dispatch for the team. Square brackets in the name that hold a Tag or Dropdown option of its Homes become that.
    /// </remarks>
    Task<long> QuickAddAsync(QuickAddForm form, CancellationToken cancellationToken);

    /// <summary>Whom and with what days the caller may add a task to a project by <see cref="QuickAddAsync" />; nobody and none when they may not add one.</summary>
    Task<NewTaskReach> GetNewTaskReachAsync(long projectId, CancellationToken cancellationToken);

    /// <summary>As <see cref="GetNewTaskReachAsync" />, for a subtask the caller adds to a task by <see cref="AddSubtaskAsync" />; refuses as that does.</summary>
    Task<NewTaskReach> GetNewSubtaskReachAsync(long parentId, CancellationToken cancellationToken);

    /// <summary>
    ///     Adds a task for each name, in their order and all or none, each under the rules of <see cref="QuickAddAsync" />, and answers their ids. Also refuses with
    ///     <see cref="Refusal.TooManyTaskLines" /> and <see cref="Refusal.InvalidTaskLine" />.
    /// </summary>
    Task<IReadOnlyList<long>> QuickAddManyAsync(QuickAddManyForm form, CancellationToken cancellationToken);

    /// <summary>Adds a To do task with no section after the last one of its project and answers its id, under the same rules as <see cref="QuickAddAsync" />.</summary>
    Task<long> CreateTaskAsync(NewTaskForm form, CancellationToken cancellationToken);

    /// <summary>Adds a subtask after the task's last one and answers its id, for whoever may change the task: those <see cref="QuickAddAsync" /> accepts, its assignee, and its assignee team's lead and Dispatchers.</summary>
    /// <remarks>Refuses its assignee and its Due date and reads the brackets in its name as <see cref="QuickAddAsync" /> does.</remarks>
    Task<long> AddSubtaskAsync(NewSubtaskForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Adds a subtask for each name, in their order and all or none, each under the rules of <see cref="AddSubtaskAsync" />, and answers their ids. Also refuses with
    ///     <see cref="Refusal.TooManyTaskLines" /> and <see cref="Refusal.InvalidTaskLine" />.
    /// </summary>
    Task<IReadOnlyList<long>> AddSubtasksAsync(NewSubtasksForm form, CancellationToken cancellationToken);

    /// <summary>Renames a task, under the same rule as <see cref="AddSubtaskAsync" />; the last name saved stays, its brackets read as <see cref="QuickAddAsync" /> does.</summary>
    Task RenameTaskAsync(TaskRenameForm form, CancellationToken cancellationToken);

    /// <summary>Sets a task's description as Markdown, kept as written but for the names in its mentions, the boxes of its checklists and unknown picture sizes, under the same rule as <see cref="AddSubtaskAsync" />, over whatever it says now.</summary>
    /// <remarks>Those it newly mentions are told, and follow or are related, once the caller leaves the text or some minutes after they last saved it.</remarks>
    Task<SavedDescription> DescribeTaskAsync(TaskDescriptionForm form, CancellationToken cancellationToken);

    /// <summary>Puts Markdown at the end of what a task's description says now, under the same rule as <see cref="AddSubtaskAsync" />.</summary>
    Task AddToTaskDescriptionAsync(TaskDescriptionAdditionForm form, CancellationToken cancellationToken);

    /// <summary>Settles the Mentions the caller put into a task's description and that it still has; nothing when there are none.</summary>
    Task LeaveTaskDescriptionAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>Sets a task to To do, In progress or Done by hand, under the rule of <see cref="AddSubtaskAsync" />, while it has no open review or Decision request; Done is also set while only requests that are not Required are open, and withdraws them. Answers what undoes completing an open task or taking a Done one back to To do; nothing for an agent or when completing makes the next copy, which it answers instead. Also counts the subtasks left open.</summary>
    /// <remarks>
    ///     A Review rejected task may also go back to In progress or close as Rejected. Refuses with <see cref="Refusal.StatusNotSetByHand" />, <see cref="Refusal.ClosedByReviewNotReopened" />, <see cref="Refusal.ReviewOrDecisionOpen" />,
    ///     <see cref="Refusal.RequiredDecisionOpen" /> or <see cref="Refusal.RejectedWorkNotCompleted" />.
    /// </remarks>
    Task<StatusChangeResult> SetStatusAsync(TaskStatusForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Assigns a task to a person or a team, for whoever may assign in the team it is assigned to, else its owning team, and answers what changed with the token that undoes it.
    ///     A person the caller cannot assign directly gets their team's Intake the task, as its Suggested assignee.
    ///     Refuses its dates as <see cref="ITaskDateService.ChangeDatesAsync" /> does, and with <see cref="Refusal.AssignmentNotAllowed" />, <see cref="Refusal.GuestCannotBeAssigned" />, <see cref="Refusal.AssigneeNotInTeam" />, <see cref="Refusal.UnknownPerson" />, <see cref="Refusal.UnknownTeam" /> or <see cref="Refusal.TeamRetired" />, and with a <see cref="FormRequiredException" /> a team that takes the task from the caller only through one of its Offered forms.
    /// </summary>
    Task<AssignmentChangeResult> AssignTaskAsync(AssignTaskForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Passes the caller's own open task to another team's Intake, adding them to its Request chain. Refuses
    ///     with <see cref="Refusal.HandOffNotAllowed" />, <see cref="Refusal.ClosedTaskNotHandedOff" />, <see cref="Refusal.AlreadyInThatTeam" />,
    ///     <see cref="Refusal.UnknownTeam" /> or <see cref="Refusal.TeamRetired" />.
    /// </summary>
    Task HandOffAsync(SendToTeamForm form, CancellationToken cancellationToken);

    /// <summary>The people of the task's team that <see cref="AssignTaskAsync" /> assigns, by name; none when the caller may not assign it.</summary>
    Task<IReadOnlyList<PersonSummary>> GetAssignableAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>Every team <see cref="AssignTaskAsync" /> accepts for a task, by name, with its people and whether it asks for a Form; none when the caller neither may assign it nor is its assignee.</summary>
    Task<IReadOnlyList<TeamChoice>> GetDestinationsAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>
    ///     Open task counts against the organisation's Member capacity for people in teams whose Workload the caller may open;
    ///     none when the caller may neither assign nor triage the task.
    /// </summary>
    Task<AssigneeLoads> GetAssigneeLoadsAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>
    ///     Up to five other people the caller, or their agent, last assigned tasks to and may assign this one to, most recent first; only people of the
    ///     task's team when <paramref name="isTeamOnly" />. None when the caller may not assign the task to anyone directly.
    /// </summary>
    Task<IReadOnlyList<RecentAssignee>> GetRecentAssigneesAsync(long taskId, bool isTeamOnly, CancellationToken cancellationToken);

    /// <summary>
    ///     Returns the caller's own task to its team's Intake with a note; refuses with <see cref="Refusal.NotTheAssignee" />, <see cref="Refusal.ClosedTaskNotReturned" />,
    ///     <see cref="Refusal.MissingNote" /> or <see cref="Refusal.NoteTooLong" />.
    /// </summary>
    Task ReturnTaskAsync(ReturnTaskForm form, CancellationToken cancellationToken);

    /// <summary>Moves a subtask among its siblings, under the same rule as <see cref="AddSubtaskAsync" />.</summary>
    Task MoveSubtaskAsync(MoveSubtaskForm form, CancellationToken cancellationToken);

    /// <summary>Sets or clears an open task's Requested date: by anyone who may change the task while there is no Requester, else only by the Requester.</summary>
    Task SetRequestedDateAsync(TaskDateForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Sets, changes or, with no kind, stops an open task's Repeat for whoever may change the task,
    ///     and changes or stops it for the Requester who first set it; refuses with <see cref="Refusal.ProjectChangeNotAllowed" />,
    ///     <see cref="Refusal.RepeatNeedsDueDate" />, <see cref="Refusal.RepeatAboveOrBelow" /> or <see cref="Refusal.RepeatOnClosedTask" />.
    /// </summary>
    Task ChangeRepeatAsync(RepeatForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Marks a task a Milestone, or makes a Milestone an ordinary task again, for whoever may change the task. Marking drops its Start date, any Due date pause and its Original due date, and takes it out of Intake to belong to the owning team; unmarking makes its plain date its Due date and Original due date.
    ///     Refuses to mark a task a Backlog owns with <see cref="Refusal.MilestoneNeedsDeliveryProject" />, and with <see cref="Refusal.FormRequiredForMilestone" /> to unmark one that would enter the Intake of a team that takes tasks from the caller only through a Form.
    /// </summary>
    Task SetMilestoneAsync(MilestoneForm form, CancellationToken cancellationToken);
}
