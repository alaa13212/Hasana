using Hasana.Application.Activity;
using Hasana.Application.Comments;
using Hasana.Application.Decisions;
using Hasana.Application.Drafts;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Reviews;
using Hasana.Application.Teams;

namespace Hasana.Application.Tasks;

/// <summary>Everything an opened task shows. A part is null when it was refused, or when the task shows nothing of it to the caller.</summary>
public sealed record TaskPaneReading
{
    public required TaskDetail Task { get; init; }

    public required TaskDetail? Parent { get; init; }

    /// <summary>What the caller may change of each subtask.</summary>
    public required IReadOnlyList<TaskRowRights>? SubtaskRights { get; init; }

    /// <summary>The people of the task's team it can be assigned to.</summary>
    public required IReadOnlyList<PersonSummary>? Assignable { get; init; }

    /// <summary>The teams the task can go to.</summary>
    public required IReadOnlyList<TeamChoice>? Destinations { get; init; }

    public required IReadOnlyList<RecentAssignee>? RecentAssignees { get; init; }

    /// <summary>What an approval of the task can ask for.</summary>
    public required ReviewRequestOptions? RequestOptions { get; init; }

    public required TaskTagChoices? TagChoices { get; init; }

    /// <summary>The projects that are not archived, among them those the task can be added to.</summary>
    public required IReadOnlyList<ProjectSummary>? Projects { get; init; }

    /// <summary>The teams, among them those whose projects the person may add the task to.</summary>
    public required TeamList? Teams { get; init; }

    public required IReadOnlyList<RecordedDecisionSummary>? RecordedDecisions { get; init; }

    public required IReadOnlyList<CommentView>? Comments { get; init; }

    public required LatestTaskActivity<ActivityView>? Activity { get; init; }

    /// <summary>The caller's draft of a comment on the task.</summary>
    public required FoundDraft? Draft { get; init; }
}
