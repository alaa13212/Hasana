using Hasana.Application.People;
using Hasana.Application.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>A task as its pane shows it; <c>ProjectName</c> is null when the caller may not read the owning project.</summary>
/// <param name="CanEdit">Whether the caller works on the owning team's projects, is the assignee, or leads or dispatches the assignee team.</param>
/// <param name="CanReturn">Whether the caller is the assignee and the task is open.</param>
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
    IReadOnlyList<TaskRow> Subtasks,
    PersonSummary? Assignee,
    bool CanAssign,
    IReadOnlyList<TaskHomeView> Homes,
    IReadOnlyList<TaskFieldView> Fields,
    IReadOnlyList<TagSummary> Tags,
    IReadOnlyList<PersonSummary> Followers,
    bool IsFollowing,
    bool CanAddToProject,
    AssigneeTeam? AssigneeTeam = null,
    PersonSummary? Requester = null,
    PersonSummary? SuggestedAssignee = null,
    bool CanReturn = false,
    WorkReviewView? Review = null);
