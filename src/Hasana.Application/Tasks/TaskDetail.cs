using Hasana.Application.Appreciations;
using Hasana.Application.Attachments;
using Hasana.Application.Decisions;
using Hasana.Application.Likes;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.RichText;
using Hasana.Application.Sections;
using Hasana.Domain.Extensions;
using Hasana.Domain.People;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using System.Text.Json.Serialization;

namespace Hasana.Application.Tasks;

/// <summary>A task as its pane shows it, its subtasks by section with those in no section first; <c>ProjectName</c> is null when the caller may not read the owning project, <c>RequestChain</c> while nobody handed the task off; <c>IsToReassign</c> when the open task's assignee is not in its team or is deactivated.</summary>
/// <param name="Description">As the editor shows it, with names looked up for the caller.</param> <param name="DescriptionVersion">Which writing of the description it is.</param>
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
    int DescriptionVersion = 0,
    DateOnly? StartDate = null,
    bool CanEditStartDate = false,
    RelatedTasksView? RelatedTasks = null,
    RepeatView? Repeat = null,
    bool CanEditRepeat = false,
    bool IsRepeatCopyInIntake = false,
    bool IsMilestone = false,
    bool CanMarkMilestone = false,
    bool CanFollow = false) : IDescribedItem
{
    /// <summary>Whether it is an Outside request, sent through a Public form by someone without an account.</summary>
    public bool IsOutside { get; init; }

    /// <summary>Whether the assignee is deactivated.</summary>
    public bool IsAssigneeDeactivated { get; init; }

    /// <summary>Whether it waits in an Intake for its Requester to answer a question.</summary>
    public bool IsWaitingOnRequester { get; init; }

    /// <summary>The note its assignee returned it to the Intake it waits in with; null when nobody returned it since it was last assigned.</summary>
    public string? ReturnNote { get; init; }

    /// <summary>The Likes of the task.</summary>
    public LikesView Likes { get; init; } = LikesView.NONE;

    /// <summary>The Expected deliverables of the task.</summary>
    public ExpectedDeliverablesView Expected { get; init; } = ExpectedDeliverablesView.NONE;

    /// <summary>Why nobody may complete the task by hand, or take it back to To do once it is closed; null when whoever may change it may.</summary>
    public Refusal? CompletionRefusal { get; init; }

    /// <summary>Whether the reader may make a copy of the task beside it.</summary>
    public bool CanDuplicate { get; init; }

    /// <summary>Whether the task offers the reader a Review type of a Work review that does not wait already; told only of a task that has a review.</summary>
    public bool HasReviewTypeLeft { get; init; }

    /// <summary>Whether a decision is all that is left to ask for, and no approval.</summary>
    [JsonIgnore]
    public bool IsOnlyDecisionLeft => Review is not null && !HasReviewTypeLeft && !Expected.HasItems;

    /// <summary>Whether the task is known to have a review of which nothing more is read.</summary>
    [JsonIgnore]
    public bool IsReviewUnread => Review is { Deliverables.Count: 0 };

    /// <summary>How many Expected deliverables are missing, also while only the row of the task is known.</summary>
    [JsonIgnore]
    public int MissingExpectedCount => (ToldExpected ?? Expected.Progress).Missing;

    /// <summary>How far the Work review of the open task is, also while only the row of the task is known.</summary>
    [JsonIgnore]
    public ReviewProgress ReviewProgress => Status.IsClosed() || !Status.IsOnReviewPath() || Review is { Outcome: ReviewOutcome.Approved }
        ? default
        : (IsReviewUnread ? ToldReviewProgress : Review?.Progress) ?? default;

    /// <summary>Whether the open task waits for the reader to give or route a verdict or a decision, or to triage it.</summary>
    [JsonIgnore]
    public bool IsAnswerOwed =>
        !Status.IsClosed()
        && ((Triage.CanTriage && !IsWaitingOnRequester)
            || (Review?.Deliverables.Any(deliverable => deliverable.CanAnswer || deliverable.CanRoute) ?? false)
            || (DecisionRequests?.Any(decision => decision.IsOpen && (decision.CanAnswer || decision.CanRoute)) ?? false));

    /// <summary>Whether the reader is deleting the task now.</summary>
    [JsonIgnore]
    public bool IsBeingDeleted { get; private init; }

    /// <summary>What the row of the task tells of its Expected deliverables; null once the task is read.</summary>
    private ExpectedProgress? ToldExpected { get; init; }

    /// <summary>What the row of the task tells of how far its Work review is; null once the task is read.</summary>
    private ReviewProgress? ToldReviewProgress { get; init; }

    /// <summary>The Appreciations of the task.</summary>
    public AppreciationsView Appreciations { get; init; } = AppreciationsView.NONE;

    /// <summary>Every subtask, in the order the sections list them.</summary>
    [JsonIgnore]
    public IReadOnlyList<TaskRow> Subtasks => SubtaskSections.SelectMany(section => section.Tasks).ToList();

    /// <summary>What <paramref name="told" /> says of its task to the reader with <paramref name="readerId" />, null for one not known, with no completing by hand where a review or a decision may stand in the way.</summary>
    public static TaskDetail Of(ToldTask told, long? readerId)
    {
        TaskRow row = told.Row;
        TaskRowRights? rights = told.Rights;
        bool canChange = rights?.Acts is null ? told.CanChange : rights.Allows(TaskActs.Change);
        return new TaskDetail(row.Id, told.ProjectId, null, null, row.Name, string.Empty, string.Empty, row.Status, canChange, [], row.Assignee, rights is { CanAssign: true }, [], [], [], [],
            IsFollowing: rights?.Allows(TaskActs.StopFollowing) == true, CanAddToProject: rights?.Allows(TaskActs.AddToProject) == true, TaskDependencies.None with { OpenBlockingCount = row.OpenBlockingCount },
            CanReturn: AssignmentRule.MayPassOn(row.Assignee?.Id, readerId) && !row.Status.IsClosed(), Review: row.IsReviewed ? WorkReviewView.Empty : null,
            IsToReassign: row.IsToReassign, DueDate: row.DueDate, OriginalDueDate: row.OriginalDueDate, CanEditDueDate: rights is { CanChangeDates: true }, IsLate: row.IsLate, CanDelete: rights?.Allows(TaskActs.Delete) == true, StatusName: row.StatusName,
            StartDate: row.StartDate, IsMilestone: row.IsMilestone, CanMarkMilestone: rights?.Allows(TaskActs.MarkMilestone) == true, CanFollow: rights?.Allows(TaskActs.Follow) == true)
        {
            Likes = row.Likes,
            ToldExpected = row.Expected,
            ToldReviewProgress = row.ReviewProgress,
            CompletionRefusal = row.IsReviewed || row.Status.IsOnReviewPath() ? Refusal.ReviewOrDecisionOpen : null,
            CanDuplicate = rights?.Allows(TaskActs.Duplicate) == true,
        };
    }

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
            task.PendingTypeName, task.DescriptionVersion, task.StartDate,
            task.MayChangeStartDate(caller, readout.TeamRights),
            readout.RelatedTasks,
            task.Repeat is { } repeat ? RepeatView.From(repeat) : null, task.MayChangeRepeat(caller) && (task.Repeat is not null || task.CanHaveRepeat),
            readout.IsRepeatCopyInIntake,
            task.IsMilestone, task.MayMarkMilestone(canChange),
            readout.CanFollow)
        {
            Likes = readout.Likes,
            Expected = readout.Expected,
            CompletionRefusal = readout.CompletionRefusal,
            IsOutside = task.IsOutside,
            IsWaitingOnRequester = task.IsWaitingOnRequester,
            ReturnNote = readout.ReturnNote,
            CanDuplicate = readout.CanDuplicate,
            HasReviewTypeLeft = readout.HasReviewTypeLeft,
            Appreciations = readout.Appreciations,
            IsAssigneeDeactivated = task.Assignee is { IsDeactivated: true },
        };
    }

    /// <summary>The task moved to <paramref name="status" />.</summary>
    public TaskDetail MovedTo(WorkStatus status) => this with { Status = status, StatusName = null, IsLate = IsLate && !status.IsClosed() };

    /// <summary>The task with the status, assignee and dates that differ between <paramref name="before" /> and <paramref name="after" />, two rows of it.</summary>
    public TaskDetail Following(TaskRow before, TaskRow after) => this with
    {
        Status = after.Status == before.Status ? Status : after.Status,
        StatusName = after.Status == before.Status ? StatusName : after.StatusName,
        Assignee = after.Assignee == before.Assignee ? Assignee : after.Assignee,
        StartDate = after.StartDate == before.StartDate ? StartDate : after.StartDate,
        DueDate = after.DueDate == before.DueDate ? DueDate : after.DueDate,
        IsLate = after.IsLate == before.IsLate ? IsLate : after.IsLate,
    };

    /// <summary>The task under another <paramref name="name" />.</summary>
    public TaskDetail Renamed(string name) => this with { Name = name };

    /// <summary>The task from <paramref name="start" /> to <paramref name="due" />, in place of its own dates.</summary>
    public TaskDetail Dated(DateOnly? start, DateOnly? due) => this with { StartDate = start, DueDate = due, IsLate = IsLate && due == DueDate };

    /// <summary>The task with <paramref name="date" /> as its Requested date.</summary>
    public TaskDetail Requested(DateOnly? date) => this with { RequestedDate = date };

    /// <summary>The task repeating by <paramref name="pattern" />; not at all when null.</summary>
    public TaskDetail Repeating(RepeatPattern? pattern) =>
        this with { Repeat = pattern is { } chosen ? RepeatView.Of(chosen, Repeat?.ScheduledDate ?? DueDate ?? default) : null };

    /// <summary>The task as a Milestone, or as a plain task.</summary>
    public TaskDetail Marked(bool isMilestone) => this with { IsMilestone = isMilestone };

    /// <summary>The task assigned to <paramref name="person" /> in <paramref name="team" />, or to the team alone; to the team it has when that is null.</summary>
    public TaskDetail AssignedTo(PersonSummary? person, AssigneeTeam? team) =>
        this with { Assignee = person, AssigneeTeam = team ?? AssigneeTeam, IsToReassign = false, IsAssigneeDeactivated = false, SuggestedAssignee = null, IsWaitingOnRequester = IsWaitingOnRequester && person is null };

    /// <summary>The task with <paramref name="tag" /> among its tags, in name order.</summary>
    public TaskDetail Tagged(TagSummary tag) =>
        this with { Tags = Tags.Where(own => own.Id != tag.Id).Append(tag).OrderBy(own => own.Name, StringComparer.CurrentCultureIgnoreCase).ToList() };

    /// <summary>The task without the tag with <paramref name="tagId" />.</summary>
    public TaskDetail Untagged(long tagId) => this with { Tags = Tags.Where(own => own.Id != tagId).ToList() };

    /// <summary>The task with the reader, <paramref name="reader" />, among its Followers.</summary>
    public TaskDetail FollowedBy(PersonSummary reader) =>
        this with { Followers = [.. Followers.Where(follower => follower.Id != reader.Id), reader], IsFollowing = true };

    /// <summary>The task without the reader, whose id is <paramref name="readerId" />, among its Followers, who may follow it again.</summary>
    public TaskDetail LeftBy(long readerId) => this with { Followers = Followers.Where(follower => follower.Id != readerId).ToList(), IsFollowing = false, CanFollow = true };

    /// <summary>The task living in <paramref name="homes" />.</summary>
    public TaskDetail Living(IEnumerable<TaskHomeView> homes) => this with { Homes = homes.ToList() };

    /// <summary>The task with <paramref name="answer" /> as its value for a custom field.</summary>
    public TaskDetail Answering(SetFieldValueForm answer) =>
        this with { Fields = Fields.Select(field => field.FieldId == answer.FieldId ? field.Answered(answer) : field).ToList() };

    /// <summary>The task with <paramref name="dependencies" />.</summary>
    public TaskDetail Depending(TaskDependencies dependencies) => this with { Dependencies = dependencies };

    /// <summary>The task related to <paramref name="related" />.</summary>
    public TaskDetail Relating(RelatedTasksView related) => this with { RelatedTasks = related };

    /// <summary>The task with <paramref name="sections" /> of subtasks.</summary>
    public TaskDetail Holding(IReadOnlyList<SectionView> sections) => this with { SubtaskSections = sections };

    /// <summary>The task with <paramref name="expected" /> as its Expected deliverables.</summary>
    public TaskDetail Expecting(ExpectedDeliverablesView expected) => this with { Expected = expected, Review = Review?.LetGo(Expected, expected) };

    /// <summary>The task with <paramref name="likes" />.</summary>
    public TaskDetail Liked(LikesView likes) => this with { Likes = likes };

    /// <summary>The task with <paramref name="review" /> as its Work review, in the status its outcome gives when that changed.</summary>
    public TaskDetail Reviewed(WorkReviewView review)
    {
        TaskDetail reviewed = this with { Review = review, Expected = Expected.Following(Review, review), Pause = IsWaitedOnAlike(Review, review) ? Pause : null };
        if (review.IsWithdrawn)
            return reviewed.MovedTo(WorkStatus.InProgress);

        return Review is { IsWithdrawn: false } before && before.Outcome == review.Outcome ? reviewed : reviewed.MovedTo(VerdictRule.StatusOf(review.Outcome));
    }

    /// <summary>The task with what <paramref name="change" /> makes of its deliverable with <paramref name="deliverableId" />.</summary>
    public TaskDetail Reviewed(long deliverableId, Func<DeliverableView, DeliverableView> change) => Review is { } review ? Reviewed(review.Changing(deliverableId, change)) : this;

    /// <summary>The ids of those whose own work a Deliverable is that <paramref name="authorId" /> asks about: them, and the assignee when it is <paramref name="item" />, an Expected deliverable; null for none.</summary>
    public IReadOnlyList<long> OwnersOf(ExpectedDeliverableView? item, long? authorId) => new OwnWork(Assignee?.Id, item is not null).OwnersWith(authorId);

    /// <summary>The task waiting for the review of <paramref name="asked" />, which joins the review it has, with the Deliverables with <paramref name="standingIds" /> as they were asked, when it lists Expected deliverables.</summary>
    public TaskDetail AskedToReview(IReadOnlyList<DeliverableView> asked, IReadOnlyCollection<long> standingIds)
    {
        WorkReviewView review = Review ?? WorkReviewView.Empty;
        return Reviewed(Expected.HasItems ? review.Joining(asked, standingIds) : review.Asking(asked));
    }

    /// <summary>The task waiting for the review of <paramref name="asked" />, with the ids of the Expected deliverables that some of them are asked for, beside the Deliverables with <paramref name="standingIds" /> that its review had then; those that wait already are left as they are.</summary>
    public TaskDetail AskedToReview(IReadOnlyList<(DeliverableView Asked, long? ExpectedId)> asked, IReadOnlyCollection<long> standingIds)
    {
        List<(DeliverableView Asked, long? ExpectedId)> left = asked.Where(part => part.ExpectedId is not { } id || Expected.Items.Any(item => item.Id == id && item.IsLeftToDeliver)).ToList();
        return left.Count == 0 ? this : Expecting(left.Aggregate(Expected, (list, part) => part.ExpectedId is { } id ? list.With(id, item => item.Asked(part.Asked.Id)) : list)).AskedToReview(left.Select(part => part.Asked).ToList(), standingIds);
    }

    /// <summary>The task waiting for the answer to <paramref name="asked" />.</summary>
    public TaskDetail AskedToDecide(DecisionRequestView asked) => (DecisionRequests ?? []).Any(own => own.IsOpen && own.Rounds[^1].Question == asked.Rounds[^1].Question) ? this : (this with { DecisionRequests = [.. DecisionRequests ?? [], asked] }).MovedTo(WorkStatus.AwaitingDecision);

    /// <summary>The task with what <paramref name="change" /> makes of its Decision request with <paramref name="decisionId" />, waiting for a decision only while one is waited for.</summary>
    public TaskDetail Deciding(long decisionId, Func<DecisionRequestView, DecisionRequestView> change)
    {
        TaskDetail changed = this with { DecisionRequests = (DecisionRequests ?? []).Select(decision => decision.Id == decisionId ? change(decision) : decision).ToList() };
        if (changed.DecisionRequests.Any(decision => decision.IsWaiting))
            return Status.IsClosed() || Status is WorkStatus.AwaitingDecision or WorkStatus.ChangesRequested or WorkStatus.ReviewRejected ? changed : changed.MovedTo(WorkStatus.AwaitingDecision);

        return Status == WorkStatus.AwaitingDecision ? changed.MovedTo(Review is { IsWithdrawn: false, Outcome: ReviewOutcome.Pending } ? WorkStatus.InReview : WorkStatus.InProgress) : changed;
    }

    /// <summary>The task with <paramref name="appreciations" />.</summary>
    public TaskDetail Appreciated(AppreciationsView appreciations) => this with { Appreciations = appreciations };

    /// <summary>The task out of its Intake.</summary>
    public TaskDetail Triaged() => this with { Triage = default, IsWaitingOnRequester = false };

    /// <summary>The task with <paramref name="attachments" /> in place of its own.</summary>
    public TaskDetail Attaching(IReadOnlyList<AttachmentView> attachments) => this with { Attachments = attachments };

    /// <summary>The task while it is being deleted.</summary>
    public TaskDetail Deleted() => this with { IsBeingDeleted = true };

    /// <summary>Whether both reviews wait for the same people.</summary>
    private static bool IsWaitedOnAlike(WorkReviewView? before, WorkReviewView after) =>
        (before?.Deliverables ?? []).SelectMany(deliverable => deliverable.WaitingOn).SequenceEqual(after.Deliverables.SelectMany(deliverable => deliverable.WaitingOn));

    private static PersonSummary? SummaryOf(Person? person) => person is null ? null : PersonSummary.From(person);
}
