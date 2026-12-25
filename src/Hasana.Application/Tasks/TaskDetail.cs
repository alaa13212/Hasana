using System.Text.Json.Serialization;
using Hasana.Application.Appreciations;
using Hasana.Application.Attachments;
using Hasana.Application.Decisions;
using Hasana.Application.Likes;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Sections;
using Hasana.Domain.People;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>A task as its pane shows it, its subtasks by section with those in no section first; <c>ProjectName</c> is null when the caller may not read the owning project, <c>RequestChain</c> while nobody handed the task off; <c>IsToReassign</c> when the open task's assignee has left its team.</summary>
/// <param name="Description">As the editor shows it, with names looked up for the caller.</param> <param name="StoredDescription">Without mention names; like <paramref name="Description" />, empty for who may not change the task.</param>
/// <param name="CanEdit">Whether the caller works on the owning team's projects, is the assignee, or leads or dispatches the assignee team.</param> <param name="CanReturn">Whether the caller is the assignee and the task is open.</param> <param name="CanMarkMilestone">Whether the caller may change the task, and a Delivery project owns it or it is a Milestone already.</param> <param name="CanFollow">Whether the caller may make themselves a Follower.</param>
public sealed record TaskDetail(
    long Id,
    long ProjectId,
    string? ProjectName,
    long? ParentId,
    string Name,
    string Description,
    string DescriptionHtml,
    WorkStatus Status,
    bool CanEdit,
    IReadOnlyList<SectionView> SubtaskSections,
    PersonSummary? Assignee,
    bool CanAssign,
    IReadOnlyList<TaskHomeView> Homes,
    IReadOnlyList<TaskFieldView> Fields,
    IReadOnlyList<TagSummary> Tags,
    IReadOnlyList<PersonSummary> Followers,
    bool IsFollowing,
    bool CanAddToProject,
    TaskDependencies Dependencies,
    AssigneeTeam? AssigneeTeam = null,
    PersonSummary? Requester = null,
    PersonSummary? SuggestedAssignee = null,
    bool CanReturn = false,
    WorkReviewView? Review = null,
    TriageRights Triage = default,
    IReadOnlyList<PersonSummary>? RequestChain = null,
    PersonSummary? BeforeAssignee = null,
    IReadOnlyList<DecisionRequestView>? DecisionRequests = null,
    IReadOnlyList<AttachmentView>? Attachments = null,
    bool IsToReassign = false,
    DateOnly? RequestedDate = null,
    DateOnly? DueDate = null,
    DateOnly? OriginalDueDate = null,
    int PushCount = 0,
    int ShiftPushCount = 0,
    bool CanEditRequestedDate = false,
    bool CanEditDueDate = false,
    bool IsLate = false,
    bool CanDelete = false,
    DuePauseView? Pause = null,
    string? StatusName = null,
    string StoredDescription = "",
    DateOnly? StartDate = null,
    bool CanEditStartDate = false,
    RelatedTasksView? RelatedTasks = null,
    RepeatView? Repeat = null,
    bool CanEditRepeat = false,
    bool IsRepeatCopyInIntake = false,
    bool IsMilestone = false,
    bool CanMarkMilestone = false,
    bool CanFollow = false)
{
    /// <summary>Whether it is an Outside request, sent through a Public form by someone without an account.</summary>
    public bool IsOutside { get; init; }

    /// <summary>The Likes of the task.</summary>
    public LikesView Likes { get; init; } = LikesView.NONE;

    /// <summary>Why nobody may complete the task by hand, or take it back to To do once it is closed; null when whoever may change it may.</summary>
    public Refusal? CompletionRefusal { get; init; }

    /// <summary>The Appreciations of the task.</summary>
    public AppreciationsView Appreciations { get; init; } = AppreciationsView.NONE;

    /// <summary>Every subtask, in the order the sections list them.</summary>
    [JsonIgnore]
    public IReadOnlyList<TaskRow> Subtasks => SubtaskSections.SelectMany(section => section.Tasks).ToList();

    /// <summary>The pane of <paramref name="task" />, whose people, assignee team and hand-offs are loaded, with what <paramref name="readout" /> holds.</summary>
    public static TaskDetail From(TaskItem task, TaskDetailReadout readout)
    {
        TaskChanger caller = readout.Caller;
        bool canChange = caller.CanChangeTask;
        return new TaskDetail(task.Id, task.ProjectId, readout.Homes.FirstOrDefault(home => home.ProjectId == task.ProjectId)?.ProjectName, task.ParentId, task.Name,
            readout.Description, readout.DescriptionHtml, task.Status,
            canChange, readout.SubtaskSections,
            SummaryOf(task.Assignee), readout.CanAssign,
            readout.Homes, readout.Fields, readout.Tags,
            readout.Followers, readout.Followers.Any(follower => follower.Id == caller.PersonId),
            readout.CanAddToProject, readout.Dependencies,
            task.AssigneeTeam is null ? null : AssigneeTeam.From(task.AssigneeTeam),
            SummaryOf(task.Requester), SummaryOf(task.SuggestedAssignee), AssignmentRule.MayPassOn(task.AssigneeId, caller.PersonId) && !task.IsClosed,
            readout.Review, readout.Triage,
            task.HandOffs.Count == 0 ? null : task.RequestChain().Select(PersonSummary.From).ToList(), SummaryOf(task.PersonBeforeAssignee()),
            readout.DecisionRequests, readout.Attachments, readout.IsToReassign,
            task.RequestedDate, task.DueDate, task.OriginalDueDate, task.PushCount, task.ShiftPushCount,
            task.MayChangeRequestedDate(caller), task.MayChangeDates(caller, readout.TeamRights),
            readout.IsLate, readout.CanDelete, readout.Pause,
            task.PendingTypeName, canChange ? task.Description : string.Empty, task.StartDate,
            task.MayChangeStartDate(caller, readout.TeamRights),
            readout.RelatedTasks,
            task.Repeat is { } repeat ? RepeatView.From(repeat) : null, task.MayChangeRepeat(caller) && (task.Repeat is not null || task.CanHaveRepeat),
            readout.IsRepeatCopyInIntake,
            task.IsMilestone, task.MayMarkMilestone(canChange),
            readout.CanFollow)
        {
            Likes = readout.Likes,
            CompletionRefusal = readout.CompletionRefusal,
            IsOutside = task.IsOutside,
            Appreciations = readout.Appreciations,
        };
    }

    private static PersonSummary? SummaryOf(Person? person) => person is null ? null : PersonSummary.From(person);
}
