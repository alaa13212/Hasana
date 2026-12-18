using System.Text.Json.Nodes;
using Hasana.Domain;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>Turns the approval subtasks of one task whose approver arrives as a person into one Work review of the task, with a deliverable for each.</summary>
internal sealed class ApprovalReview(BuildScope scope)
{
    private const string PENDING = "pending";

    private const string APPROVED = "approved";

    private const string REJECTED = "rejected";

    private const string CHANGES_REQUESTED = "changes_requested";

    /// <summary>What a verdict without words says.</summary>
    private const string WORDLESS_VERDICT = "Imported from Asana without a comment";

    private const string COMMENT_STORY = "comment";

    /// <summary>Whether the approval is one of a person whose status Asana names, so it becomes a deliverable; a pending one needs its approver not deactivated, since nobody else could answer it.</summary>
    public bool IsMatched(TaskNode node) =>
        node.IsApproval && StatusOf(node) is { } status && node.AssigneeGid is { } gid && scope.People.TryGetValue(gid, out long personId) && (status != PENDING || scope.ActiveApprovers.Contains(personId));

    /// <summary>The comment of a decided approval that gives its verdict the words; every other comment goes to the parent task.</summary>
    public static JsonObject? UsedStory(TaskNode node) => IsPending(node) ? null : VerdictStory(node);

    /// <summary>The name the approval's deliverable has.</summary>
    public static string NameOf(TaskNode node) => node.Task["name"].AsName(Deliverable.MAX_NAME_LENGTH) is { Length: > 0 } name ? name : node.Gid;

    /// <summary>
    ///     Builds the review of <paramref name="task" /> from <paramref name="approvals" />; a pending approval of an open task opens a round, which puts the task In review with its Due date paused, and
    ///     a decided one, or one of a closed task, is only history. Returns the rows to add.
    /// </summary>
    public IEnumerable<IWorkRecord> Build(TaskItem task, IReadOnlyList<TaskNode> approvals)
    {
        bool isOpen = !task.IsClosed;
        bool hasPending = isOpen && approvals.Any(IsPending);
        WorkReview review = new() { Task = task };
        foreach (TaskNode node in approvals)
        {
            bool isAsked = isOpen && IsPending(node);
            Add(review, new Seat(node, isAsked, hasPending && !isAsked));
        }

        TaskReviewState state = new(review, [], false);
        state.NoteAwaited();
        task.IsWithReviewers = state.IsWithReviewers && isOpen;
        if (!hasPending)
            return [review];

        task.SetStatus(WorkStatus.InReview, scope.Now);
        return [review, new DueDatePause { Task = task, PausedAt = scope.Now, LateDays = DueDatePause.Start(task, scope.Calendar).LateDays }];
    }

    private static JsonObject? VerdictStory(TaskNode node) =>
        node.Stories.RecordsOf().Where(story => story["type"].AsText() == COMMENT_STORY && story["created_by"].GidOf() == node.AssigneeGid && !string.IsNullOrEmpty(story["text"].AsText()?.Trim()))
            .OrderBy(story => story["created_at"].AsMoment()).LastOrDefault();

    private static string? StatusOf(TaskNode node)
    {
        string? status = node.Task["approval_status"].AsText();
        return status is PENDING or APPROVED or REJECTED or CHANGES_REQUESTED ? status : null;
    }

    private static bool IsPending(TaskNode node) => StatusOf(node) == PENDING;

    private void Add(WorkReview review, Seat seat)
    {
        TaskNode node = seat.Node;
        long reviewerId = scope.People[node.AssigneeGid!];
        DateTimeOffset created = node.Task["created_at"].AsMoment() ?? scope.Now;
        long authorId = scope.People.TryGetValue(node.Task["created_by"].GidOf() ?? string.Empty, out long creatorId) ? creatorId : scope.StarterId;
        Deliverable deliverable = new();
        deliverable.Apply(new DeliverableTerms(NameOf(node), seat.IsOptional, [reviewerId], [], ApprovalRule.AnyOne, null));
        ReviewDue due = node.Task["due_on"].AsDay() is { } date
            ? ReviewDue.On(scope.Calendar, (created, date))
            : ReviewDue.In(scope.Calendar, ReviewDue.DEFAULT_WORKING_DAYS);
        review.Add(deliverable, new RoundStart(authorId, created, false, !seat.IsAsked, due));
        if (IsPending(node))
            return;

        DateTimeOffset decided = node.Task["completed_at"].AsMoment() ?? created;
        deliverable.CurrentRound.EndedAt = decided;
        review.Answer(deliverable, new ReviewVerdict { ReviewerId = reviewerId, Kind = VerdictOf(node), Comment = CommentOf(node), At = decided });
    }

    private string CommentOf(TaskNode node)
    {
        string? words = VerdictStory(node)?["text"].AsText()?.Trim();
        if (words is not null)
            return words.CutTo(ReviewVerdict.MAX_COMMENT_LENGTH);

        return VerdictOf(node) == Verdict.Approve ? string.Empty : WORDLESS_VERDICT;
    }

    private static Verdict VerdictOf(TaskNode node) => StatusOf(node) switch
    {
        APPROVED => Verdict.Approve,
        REJECTED => Verdict.Reject,
        _ => Verdict.RequestChanges,
    };

    /// <summary>An approval as a deliverable: whether its round is asked of its reviewer, and whether it holds nothing up because another round does.</summary>
    private readonly record struct Seat(TaskNode Node, bool IsAsked, bool IsOptional);
}
