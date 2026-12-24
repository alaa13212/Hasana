using System.Text.Json.Serialization;
using Hasana.Application.Attachments;
using Hasana.Application.Decisions;
using Hasana.Application.Likes;
using Hasana.Application.People;
using Hasana.Application.Reviews;
using Hasana.Application.Sections;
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
    /// <summary>The Likes of the task.</summary>
    public LikesView Likes { get; init; } = LikesView.NONE;

    /// <summary>Every subtask, in the order the sections list them.</summary>
    [JsonIgnore]
    public IReadOnlyList<TaskRow> Subtasks => SubtaskSections.SelectMany(section => section.Tasks).ToList();
}
