using System.Text.Json.Nodes;
using Hasana.Domain;
using Hasana.Domain.Import;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>Turns the Asana approvals of one task whose approver arrives as a person into one Work review of the task, with a deliverable for each.</summary>
internal sealed class ImportedReview(BuildScope scope)
{
    /// <summary>Whether the approval is one of a person whose status Asana names; a pending one also needs its approver not deactivated.</summary>
    public bool IsMatched(TaskNode node) =>
        StatusOf(node) is { } status && node.ApproverGid is { } gid && scope.People.TryGetValue(gid, out long personId) && (status != ApprovalStatus.Pending || scope.ActiveApprovers.Contains(personId));

    /// <summary>What the Import report says of an approval that arrives as an ordinary task.</summary>
    public static ImportReportKind LossOf(TaskNode node) => StatusOf(node) switch
    {
        ApprovalStatus.Pending => ImportReportKind.ApprovalPendingMadeTask,
        ApprovalStatus.Approved => ImportReportKind.ApprovalApprovedMadeTask,
        ApprovalStatus.Rejected => ImportReportKind.ApprovalRejectedMadeTask,
        ApprovalStatus.ChangesRequested => ImportReportKind.ApprovalChangesRequestedMadeTask,
        _ => ImportReportKind.ApprovalMadeTask,
    };

    /// <summary>The comment of a decided approval that gives its verdict the words; every other comment goes to the parent task.</summary>
    public static JsonObject? UsedStory(TaskNode node) => IsPending(node) ? null : VerdictStory(node);

    /// <summary>The name the approval's deliverable has.</summary>
    public static string NameOf(TaskNode node) => node.Task["name"].AsName(Deliverable.MAX_NAME_LENGTH) is { Length: > 0 } name ? name : node.Gid;

    /// <summary>The review of <paramref name="task" /> and the rows it needs; a pending approval of an open task puts the task In review and pauses its Due date, which a Milestone has none of.</summary>
    public IEnumerable<IWorkRecord> Build(TaskItem task, IReadOnlyList<TaskNode> approvals)
    {
        bool isOpen = !task.IsClosed;
        bool hasPending = isOpen && approvals.Any(IsPending);
        WorkReview review = new() { Task = task };
        foreach (TaskNode node in approvals)
        {
            bool isAsked = isOpen && IsPending(node);
            Add(review, new Round(node, isAsked, hasPending && !isAsked));
        }

        TaskReviewState state = new(review, [], false);
        state.NoteAwaited();
        state.NoteAsks(new AskMoment(task, scope.Now, IsFromImport: true));
        task.IsWithReviewers = state.IsWithReviewers && isOpen;
        if (!hasPending)
            return [review];

        task.SetStatus(WorkStatus.InReview, scope.Now);
        if (task.IsMilestone)
            return [review];

        return [review, new DueDatePause { Task = task, PausedAt = scope.Now, LateDays = DueDatePause.Start(task, scope.Calendar).LateDays }];
    }

    private static JsonObject? VerdictStory(TaskNode node) =>
        node.Comments.Where(story => story["created_by"].GidOf() == node.AssigneeGid && !string.IsNullOrEmpty(story["text"].AsText()?.Trim()))
            .OrderBy(story => story["created_at"].AsMoment()).LastOrDefault();

    private static ApprovalStatus? StatusOf(TaskNode node) => node.IsApproval ? node.Task["approval_status"].AsText() switch
    {
        "pending" => ApprovalStatus.Pending,
        "approved" => ApprovalStatus.Approved,
        "rejected" => ApprovalStatus.Rejected,
        "changes_requested" => ApprovalStatus.ChangesRequested,
        _ => null,
    } : null;

    private static bool IsPending(TaskNode node) => StatusOf(node) == ApprovalStatus.Pending;

    private void Add(WorkReview review, Round round)
    {
        TaskNode node = round.Node;
        long reviewerId = scope.People[node.AssigneeGid!];
        DateTimeOffset created = node.Task["created_at"].AsMoment() ?? scope.Now;
        long authorId = scope.People.TryGetValue(node.Task["created_by"].GidOf() ?? string.Empty, out long creatorId) ? creatorId : scope.StarterId;
        Deliverable deliverable = new();
        deliverable.Apply(new DeliverableTerms(NameOf(node), round.IsOptional, [reviewerId], [], ApprovalRule.AnyOne, null));
        ReviewDue due = node.Task["due_on"].AsDay() is { } date
            ? ReviewDue.On(scope.Calendar, (created, date))
            : ReviewDue.In(scope.Calendar, ReviewDue.DEFAULT_WORKING_DAYS);
        review.Add(deliverable, new RoundStart(authorId, created, false, !round.IsAsked, due));
        if (IsPending(node))
            return;

        DateTimeOffset decided = node.Task["completed_at"].AsMoment() ?? created;
        deliverable.CurrentRound.EndedAt = decided;
        review.Answer(deliverable, new ReviewVerdict { ReviewerId = reviewerId, Kind = VerdictOf(node), Comment = CommentOf(node), At = decided });
    }

    private string CommentOf(TaskNode node)
    {
        if (VerdictStory(node) is { } story)
            return scope.MarkdownOf(node, AsanaWriting.TextOf(story)).CutMarkdownTo(ReviewVerdict.MAX_COMMENT_LENGTH);

        return VerdictOf(node) == Verdict.Approve ? string.Empty : ImportStrings.WordlessVerdict(scope.Language);
    }

    private static Verdict VerdictOf(TaskNode node) => StatusOf(node) switch
    {
        ApprovalStatus.Approved => Verdict.Approve,
        ApprovalStatus.Rejected => Verdict.Reject,
        _ => Verdict.RequestChanges,
    };

    private enum ApprovalStatus
    {
        Pending,
        Approved,
        Rejected,
        ChangesRequested,
    }

    /// <summary>The round of one deliverable: whether it is asked of its reviewer, and whether it holds nothing up because another round does.</summary>
    private readonly record struct Round(TaskNode Node, bool IsAsked, bool IsOptional);
}
