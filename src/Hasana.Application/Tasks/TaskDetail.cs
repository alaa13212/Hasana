using Hasana.Application.People;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>A task as its pane shows it: the description as Markdown and HTML, the subtasks in order, its projects, fields, tags and followers.</summary>
/// <param name="CanEdit">Whether the caller works on the owning team's projects.</param>
/// <param name="CanAddToProject">Whether the caller works on the projects of at least one team, so may add the task to one of them.</param>
public sealed record TaskDetail(
    long Id,
    long ProjectId,
    string ProjectName,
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
    bool CanAddToProject);
