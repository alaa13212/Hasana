using Hasana.Domain.Import;
using Hasana.Domain.Comments;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Hasana.Domain.Calendar;
using Hasana.Domain.Deletion;
using Hasana.Domain.Extensions;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Domain.Positions;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Search;
using Hasana.Domain.Teams;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>A task in a project, or a subtask of another task.</summary>
[Index(nameof(ProjectId))]
[Index(nameof(AssigneeTeamId), nameof(AssigneeId))]
[Index(nameof(ParentId), nameof(Position))]
[Index(nameof(ImportLoadId), nameof(AsanaGid))]
public sealed class TaskItem : DeletableBase, ISectioned, IWorkRecord, ISearchable, IImported, IDescribed
{
    public const int MAX_NAME_LENGTH = 500;

    public const int MAX_DESCRIPTION_LENGTH = 100_000;

    /// <summary>The longest description as a person sends it, with the names in its mentions.</summary>
    public const int MAX_TYPED_DESCRIPTION_LENGTH = MAX_DESCRIPTION_LENGTH * MentionLink.TYPED_LENGTH_FACTOR;

    /// <summary>Whether the task waits in a team's Intake: open, with a team and no person, and no Milestone, which belongs to its team without landing in Intake.</summary>
    public static readonly Expression<Func<TaskItem, bool>> IS_IN_INTAKE =
        task => task.AssigneeTeamId != null && task.AssigneeId == null && task.ClosedAt == null && !task.IsMilestone;

    /// <summary>Whether the task is work of its own beside its parent's: it is no subtask, or a person other than the parent's assignee has it.</summary>
    public static readonly Expression<Func<TaskItem, bool>> IS_WORK_OF_ITS_OWN =
        task => task.ParentId == null || (task.AssigneeId != null && task.AssigneeId != task.Parent!.AssigneeId);

    private static readonly Func<TaskItem, bool> WAITS_IN_INTAKE = IS_IN_INTAKE.Compile();

    /// <summary>Whether a task is an open Milestone whose date is before the given day.</summary>
    private static readonly Expression<Func<TaskItem, DateOnly, bool>> LATE_MILESTONE = (task, today) => task.IsMilestone && task.ClosedAt == null && task.DueDate < today;

    private static readonly Func<TaskItem, DateOnly, bool> IS_LATE_MILESTONE = LATE_MILESTONE.Compile();

    /// <summary>Whether nobody was told yet of the task's date passing.</summary>
    private static readonly Expression<Func<TaskItem, bool>> MILESTONE_LATE_UNTOLD = task => task.MilestoneLateToldFor != task.DueDate;

    private static readonly Func<TaskItem, bool> IS_MILESTONE_LATE_UNTOLD = MILESTONE_LATE_UNTOLD.Compile();

    /// <summary>Whether nobody checked yet, for its assignee, that an open task that is no Milestone is due on the given day, late, or late no longer.</summary>
    private static readonly Expression<Func<TaskItem, DateOnly, bool>> DUE_NEWS = (task, today) =>
        task.AssigneeId != null && task.ClosedAt == null && !task.IsMilestone
        && ((task.DueDate == today && (task.DueToldFor != task.DueDate || task.DueToldToId != task.AssigneeId))
            || (task.DueDate < today && (!task.IsLateTold || task.DueToldToId != task.AssigneeId))
            || (task.DueDate > today && task.IsLateTold));

    private static readonly Func<TaskItem, DateOnly, bool> HAS_DUE_NEWS = DUE_NEWS.Compile();

    /// <summary>The words of the description; null while nobody has read them.</summary>
    private string? _descriptionWords;

    public long Id { get; set; }

    /// <summary>The id of the project that owns the task, whose team's rights govern it; a subtask belongs to its parent's project.</summary>
    public long ProjectId { get; set; }

    /// <summary>The id of the task this one is a subtask of; null for a task in a project's list.</summary>
    public long? ParentId { get; set; }

    [StringLength(MAX_NAME_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>The description as sanitised HTML.</summary>
    [StringLength(MAX_DESCRIPTION_LENGTH)] public string Description { get; private set; } = string.Empty;

    /// <summary>How many times the description was written.</summary>
    public int DescriptionVersion { get; private set; }

    public WorkStatus Status { get; set; }

    /// <summary>The name of the Review type shown in place of the status while the task waits on a typed review; null otherwise.</summary>
    [StringLength(ReviewType.MAX_NAME_LENGTH)] public string? PendingTypeName { get; set; }

    /// <summary>The id of its parent's section a subtask sits in; null for no section, and for a task in a project's list.</summary>
    public long? SectionId { get; set; }

    /// <summary>Where a subtask stands among its parent's subtasks of the same section, counting from 1; 0 for a task in a project's list.</summary>
    public int Position { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>When the task last went from an open status to a closed one, or from Rejected to a completed one; null while it is open.</summary>
    public DateTimeOffset? ClosedAt { get; set; }

    /// <summary>When the task entered its current spell in Intake, kept across Forwards; null when not in Intake.</summary>
    public DateTimeOffset? IntakeEnteredAt { get; set; }

    /// <summary>When a triage-target reminder was sent for the task's current team in Intake; null until one is sent.</summary>
    public DateTimeOffset? TriageTargetRemindedAt { get; set; }

    /// <summary>The date the Requester needs the task delivered; null when none was asked for.</summary>
    public DateOnly? RequestedDate { get; set; }

    /// <summary>The date the team committed to deliver the task; null when none is set.</summary>
    public DateOnly? DueDate { get; set; }

    /// <summary>The day the task's work is planned to begin; null when none is set, and always null while <see cref="DueDate" /> is.</summary>
    public DateOnly? StartDate { get; set; }

    /// <summary>How the task repeats when it is completed; null for a task that does not repeat, and always null while <see cref="DueDate" /> is.</summary>
    public Repeat? Repeat { get; set; }

    /// <summary>The first Due date the team committed to, kept across pushes and hand-offs; null while no Due date was ever set.</summary>
    public DateOnly? OriginalDueDate { get; set; }

    /// <summary>How many times a person or a Rule pushed the Due date later.</summary>
    public int PushCount { get; set; }

    /// <summary>How many times a shift pushed the Due date later.</summary>
    public int ShiftPushCount { get; set; }

    /// <summary>Whether the task is a Milestone, a point its owning Delivery project reaches, whose <see cref="DueDate" /> is a plain date: no original, push, reason or pause.</summary>
    public bool IsMilestone { get; private set; }

    /// <summary>Whether it is an Outside request, sent through a Public form by someone without an account.</summary>
    public bool IsOutside { get; init; }

    /// <summary>The milestone date whose passing was last told of; null for none.</summary>
    public DateOnly? MilestoneLateToldFor { get; set; }

    /// <summary>The Due date last checked for an assignee, on its day or once it passed; null for none.</summary>
    public DateOnly? DueToldFor { get; private set; }

    /// <summary>The id of the assignee <see cref="DueToldFor" /> was checked for; null for none.</summary>
    public long? DueToldToId { get; private set; }

    /// <summary>Whether the task was late when it was last checked, and its assignee needs no more news of that until its Due date is ahead again.</summary>
    public bool IsLateTold { get; private set; }

    /// <summary>The id of the person the task is assigned to; null while it has no assignee.</summary>
    public long? AssigneeId { get; set; }

    /// <summary>The id of the team the task is assigned to; null while nobody assigned it to a team or a person.</summary>
    public long? AssigneeTeamId { get; set; }

    /// <summary>The id of the person who asked a team for the task's work; null while nobody did.</summary>
    public long? RequesterId { get; set; }

    /// <summary>The id of the person who last assigned the task to somebody other than themselves, handing it off aside; null while nobody did.</summary>
    public long? LastAssignedById { get; set; }

    /// <summary>The id of the person named when the task was sent to their team, for its lead or Dispatchers to decide on.</summary>
    public long? SuggestedAssigneeId { get; set; }

    /// <summary>When the task was last given to its assignee; null while it has none.</summary>
    public DateTimeOffset? AssignedAt { get; set; }

    /// <summary>The id of the person whose question to the Requester is unanswered; null while none is.</summary>
    public long? QuestionAskedById { get; private set; }

    /// <summary>The id of the team whose Intake has the Rule whose question to the Requester is unanswered; null while none is.</summary>
    public long? QuestionAskedByTeamId { get; private set; }

    /// <summary>Whose question to the Requester is unanswered.</summary>
    [NotMapped]
    public QuestionAsker QuestionAsker
    {
        get => new(QuestionAskedById, QuestionAskedByTeamId);
        set => (QuestionAskedById, QuestionAskedByTeamId) = value;
    }

    /// <summary>Whether it waits in an Intake for its Requester to answer a question; needs the Requester loaded.</summary>
    public bool IsWaitingOnRequester => IsInIntake && !QuestionAsker.IsNobody && Requester is { IsDeactivated: false };

    /// <summary>Whether a deliverable of its Work review sits with its reviewers, or a Decision request of it waits on its decider.</summary>
    public bool IsWithReviewers { get; set; }

    /// <summary>The id of the task whose deletion took this subtask with it; null for a task deleted on its own.</summary>
    public long? DeletedWithTaskId { get; set; }

    /// <summary>The id of the project whose deletion took this task and its subtasks with it; null for a task deleted on its own.</summary>
    public long? DeletedWithProjectId { get; set; }

    /// <summary>The folded text of the row that search looks in.</summary>
    public string SearchText { get; set; } = string.Empty;

    /// <summary>The folded name of the task, which search ranks by.</summary>
    public string NameSearchText { get; set; } = string.Empty;

    public long? ImportLoadId { get; set; }

    [StringLength(AsanaImport.MAX_GID_LENGTH)] public string? AsanaGid { get; set; }

    public ImportLoad? ImportLoad { get; set; }

    public Project Project { get; set; } = null!;

    public Person? Assignee { get; set; }

    public Team? AssigneeTeam { get; set; }

    public Person? Requester { get; set; }

    public Person? LastAssignedBy { get; set; }

    public Person? SuggestedAssignee { get; set; }

    public List<TaskFollower> Followers { get; set; } = new();

    /// <summary>Every time the task waited on reviewers or a decider.</summary>
    public List<DueDatePause> DuePauses { get; set; } = new();

    /// <summary>Every time an assignee passed the task to another team.</summary>
    public List<HandOff> HandOffs { get; set; } = new();

    /// <summary>The projects that list the task, the one that owns it among them; for a subtask, only those it was added to itself, beside the ones its ancestors live in.</summary>
    public List<TaskHome> Homes { get; set; } = new();

    /// <summary>Its values for Custom fields.</summary>
    public List<TaskFieldValue> FieldValues { get; set; } = new();

    /// <summary>Every task above a subtask; empty for a task in a project's list.</summary>
    [InverseProperty(nameof(TaskAncestor.Task))]
    public List<TaskAncestor> Ancestors { get; set; } = new();

    /// <summary>Every subtask below the task, at any depth.</summary>
    [InverseProperty(nameof(TaskAncestor.Ancestor))]
    public List<TaskAncestor> Descendants { get; set; } = new();

    /// <summary>The dependencies in which the task is the blocked one.</summary>
    [InverseProperty(nameof(Dependency.BlockedTask))]
    public List<Dependency> LinksToBlockingTasks { get; set; } = new();

    /// <summary>The dependencies in which the task is the blocking one.</summary>
    [InverseProperty(nameof(Dependency.BlockingTask))]
    public List<Dependency> LinksToBlockedTasks { get; set; } = new();

    public TaskItem? Parent { get; set; }

    public SubtaskSection? Section { get; set; }

    /// <summary>The task's Work review; null while nobody asked for one.</summary>
    public WorkReview? Review { get; set; }

    /// <summary>The task's Decision requests.</summary>
    public List<DecisionRequest> DecisionRequests { get; set; } = new();

    /// <summary>Whether the status closes the task.</summary>
    public bool IsClosed => Status.IsClosed();

    /// <summary>Whether the task is a Milestone completed, by hand or by an approved Work review.</summary>
    public bool IsReachedMilestone => IsMilestone && Status.IsReached();

    /// <summary>Whether the task waits in a team's Intake, by the rule of <see cref="IS_IN_INTAKE" />.</summary>
    public bool IsInIntake => WAITS_IN_INTAKE(this);

    /// <summary>Whether the task may carry a Start date, as <see cref="TaskDateStanding.CanHaveStartDate" /> says.</summary>
    public bool CanHaveStartDate => DateStanding.CanHaveStartDate;

    /// <summary>Whether the task may be given a Repeat: it is open and has a Due date to schedule from.</summary>
    public bool CanHaveRepeat => !IsClosed && DueDate is not null;

    /// <summary>Whether closing the task makes its next copy.</summary>
    [MemberNotNullWhen(true, nameof(Repeat), nameof(DueDate))]
    public bool HasNextCopy => Repeat is not null && DueDate is not null;

    /// <summary>The team whose rules say who assigns the task: the one it is assigned to, else the owning project's, which needs <see cref="Project" /> loaded.</summary>
    public long AssigningTeamId => AssigneeTeamId ?? Project.TeamId;

    private TaskDateStanding DateStanding => new(AssigneeId, IsClosed, IsMilestone, IsInIntake, DueDate is not null);

    /// <summary>Whether the task has waited in Intake longer than <paramref name="targetWorkingDays" /> working days in <paramref name="calendar" />.</summary>
    public bool IsPastTriageTarget(WorkingCalendar calendar, int targetWorkingDays) =>
        IsInIntake && IntakeEnteredAt is { } entered && calendar.WorkingDaysBetween(calendar.DayOf(entered), calendar.Today) > targetWorkingDays;

    /// <summary>Whether the task is a Milestone past its date on <paramref name="today" /> while open, with nobody told yet of that date passing.</summary>
    public bool HasMilestoneLateNewsOn(DateOnly today) => IS_LATE_MILESTONE(this, today) && IS_MILESTONE_LATE_UNTOLD(this);

    /// <summary>The open Milestones past their date on <paramref name="today" />.</summary>
    public static Expression<Func<TaskItem, bool>> LateMilestoneOn(DateOnly today) => LATE_MILESTONE.With(today);

    /// <summary>The open Milestones past their date on <paramref name="today" /> that nobody was told of passing it yet.</summary>
    public static Expression<Func<TaskItem, bool>> MilestoneLateNewsOn(DateOnly today) => LATE_MILESTONE.With(today).And(MILESTONE_LATE_UNTOLD);

    /// <summary>The tasks still to be checked on <paramref name="today" /> for being due, late or late no longer, those whose Due date is paused among them.</summary>
    public static Expression<Func<TaskItem, bool>> DueNewsOn(DateOnly today) => DUE_NEWS.With(today);

    /// <summary>
    ///     The kind of the notice that tells the assignee, today on <paramref name="calendar" />, that the task is due or late, noted as told; null when they need not be told, as
    ///     somebody who got the task when it was already late.
    /// </summary>
    public NoticeKind? TakeDueNews(WorkingCalendar calendar)
    {
        DateOnly today = calendar.Today;
        if (!HAS_DUE_NEWS(this, today))
            return null;

        if (DueDate > today)
        {
            IsLateTold = false;
            return null;
        }

        bool isDue = DueDate == today;
        bool isToldDue = DueToldToId == AssigneeId && !IsLateTold;
        bool didHaveItInTime = AssignedAt is { } at && calendar.DayOf(at) <= DueDate;
        (DueToldFor, DueToldToId, IsLateTold) = (DueDate, AssigneeId, !isDue);
        if (isDue)
            return NoticeKind.TaskDue;

        return isToldDue || didHaveItInTime ? NoticeKind.TaskLate : null;
    }

    /// <summary>Brings a deleted task back, no longer marked as gone with a task or project.</summary>
    public override void Restore()
    {
        base.Restore();
        DeletedWithTaskId = null;
        DeletedWithProjectId = null;
    }

    /// <summary>Sets the status, noting <paramref name="now" /> as the close time when the task becomes closed or a Rejected one completed, and updating Intake ageing on close or reopen; answers the Start date a reopen into Intake dropped.</summary>
    public DateMove SetStatus(WorkStatus status, DateTimeOffset now)
    {
        bool isAlreadyClosed = IsClosed;
        bool isRejectedCompleted = Status == WorkStatus.Rejected && status.IsReached();
        Status = status;
        if (!IsClosed)
        {
            ClosedAt = null;
            if (isAlreadyClosed)
                MilestoneLateToldFor = null;

            return isAlreadyClosed && IsInIntake ? EnterIntake(now) : default;
        }

        if (isAlreadyClosed)
        {
            if (isRejectedCompleted)
                ClosedAt = now;

            return default;
        }

        ClosedAt = now;
        QuestionAsker = default;
        LeaveIntake();
        return default;
    }

    /// <summary>Whether giving the task to the team with <paramref name="teamId" /> and no person changes who has it.</summary>
    public bool WouldLandIn(long teamId) => AssigneeTeamId != teamId || AssigneeId is not null;

    /// <summary>Whether the person with <paramref name="personId" /> moving the task to <paramref name="placement" /> hands it off: it is open, theirs and leaves them for another team.</summary>
    public bool IsHandOff(long personId, AssignmentPlacement placement) =>
        !IsClosed && AssigneeId == personId && placement.AssigneeId != personId && AssigneeTeamId != placement.TeamId;

    /// <summary>
    ///     The people the task passed through: its Requester, whoever handed it off, then its assignee, nobody twice in a row. Needs
    ///     <see cref="Requester" />, <see cref="Assignee" /> and <see cref="HandOffs" /> with their people loaded.
    /// </summary>
    public IReadOnlyList<Person> RequestChain() =>
        HandOffs.OrderBy(handOff => handOff.Id).Select(handOff => handOff.Person).Prepend(Requester).Append(Assignee).OfType<Person>().WithoutRepeats(person => person.Id);

    /// <summary>The one just before the assignee in <see cref="RequestChain" />; null while the task has no assignee or the chain starts with them.</summary>
    public Person? PersonBeforeAssignee() => Assignee is null ? null : RequestChain().SkipLast(1).LastOrDefault();

    /// <summary>The id of the one just before the assignee in the Request chain of <paramref name="handOffs" />; null for none.</summary>
    public long? PersonIdBeforeAssignee(IEnumerable<HandOff> handOffs) => AssigneeId is { } assigneeId ? PersonIdBefore(assigneeId, handOffs) : null;

    /// <summary>
    ///     The id of the one just before the last place of <paramref name="personId" /> in the Request chain of <paramref name="handOffs" />,
    ///     or just before the assignee when the person has nobody before them there; null for none.
    /// </summary>
    public long? PersonIdBefore(long personId, IEnumerable<HandOff> handOffs)
    {
        List<long> chain = handOffs.OrderBy(handOff => handOff.Id).Select(handOff => (long?)handOff.PersonId).Prepend(RequesterId).Append(AssigneeId)
            .OfType<long>()
            .WithoutRepeats(id => id);
        int place = chain.LastIndexOf(personId);
        if (place > 0)
            return chain[place - 1];

        return AssigneeId is not null && chain.Count >= 2 ? chain[^2] : null;
    }

    /// <summary>The id of the person who asks for the task's work: its Requester or, while it has none, whoever last assigned it to somebody else and otherwise its creator with <paramref name="creatorId" />; null for nobody.</summary>
    public long? AskerId(long? creatorId) => RequesterId ?? (AssigneeId is null ? null : LastAssignedById) ?? creatorId;

    /// <summary>
    ///     The ids of the people who ask for the task's work: the one <see cref="AskerId" /> gives for its creator with <paramref name="creatorId" />,
    ///     and the one just before the assignee in the Request chain of <paramref name="handOffs" />, or the last one in it while nobody is assigned.
    /// </summary>
    public IReadOnlySet<long> AskingPersonIds(IReadOnlyCollection<HandOff> handOffs, long? creatorId)
    {
        long? beforeId = AssigneeId is null ? handOffs.MaxBy(handOff => handOff.Id)?.PersonId : PersonIdBeforeAssignee(handOffs);
        return new[] { AskerId(creatorId), beforeId }.OfType<long>().ToHashSet();
    }

    /// <summary>The hand-off among <paramref name="handOffs" /> of the one just before the assignee; null when they handed nothing off.</summary>
    public HandOff? HandOffBeforeAssignee(IReadOnlyList<HandOff> handOffs) =>
        PersonIdBeforeAssignee(handOffs) is { } beforeId ? handOffs.Where(handOff => handOff.PersonId == beforeId).MaxBy(handOff => handOff.Id) : null;

    /// <summary>Whether <paramref name="changer" /> may set, change or clear the Requested date: on an open task, only the Requester once one exists, else anyone who may change the task.</summary>
    public bool MayChangeRequestedDate(TaskChanger changer) =>
        !IsClosed && (RequesterId is { } requesterId ? changer.Is(requesterId) : changer.CanChangeTask);

    /// <summary>Whether <paramref name="changer" /> with <paramref name="teamRights" /> in the task's team may change its dates, as <see cref="TaskDateStanding.MayChange" /> says.</summary>
    public bool MayChangeDates(TaskChanger changer, TeamRights teamRights) => DateStanding.MayChange(changer, teamRights);

    /// <summary>Whether <paramref name="changer" /> with <paramref name="teamRights" /> in the task's team may give it a Start date or change the one it has.</summary>
    public bool MayChangeStartDate(TaskChanger changer, TeamRights teamRights) => DateStanding.MayChangeStartDate(changer, teamRights);

    /// <summary>
    ///     Whether <paramref name="changer" /> may change or stop the Repeat: anyone who may change the task, and the Requester who first set it.
    /// </summary>
    public bool MayChangeRepeat(TaskChanger changer) => changer.CanChangeTask || (changer.Is(RequesterId) && changer.Is(Repeat?.StartedById));

    /// <summary>
    ///     Whether someone who may change the task when <paramref name="canChangeTask" /> may mark it a Milestone or make it an ordinary task again: a Delivery
    ///     project owns it, or it is one already.
    /// </summary>
    public bool MayMarkMilestone(bool canChangeTask) => canChangeTask && (IsMilestone || Project.Kind == ProjectKind.Delivery);

    /// <summary>
    ///     Whether the person with <paramref name="personId" />, who may read the task, may give it an Appreciation or, when they
    ///     <paramref name="hasAppreciated" /> it, change theirs.
    /// </summary>
    public bool MayBeAppreciatedBy(long personId, bool hasAppreciated) => AssigneeId != personId && (hasAppreciated || Status.IsReached());

    /// <summary>Why the task cannot hold the Start date <paramref name="start" /> beside the Due date <paramref name="due" />.</summary>
    public StartDateFault CheckStartDate(DateOnly start, DateOnly? due)
    {
        if (IsMilestone)
            return StartDateFault.Milestone;

        if (IsInIntake)
            return StartDateFault.InIntake;

        if (!IsStartDateRequirementMet(due))
            return StartDateFault.NoDueDate;

        return start > due ? StartDateFault.AfterDueDate : StartDateFault.None;
    }

    /// <summary>
    ///     Marks the task a Milestone: it drops its Start date and Original due date, and leaves Intake to belong to the owning project's team; answers the
    ///     Start date it dropped.
    /// </summary>
    public DateMove MarkMilestone()
    {
        DateMove dropped = new(StartDate, null);
        if (IsInIntake)
        {
            AssigneeTeamId = Project.TeamId;
            SuggestedAssigneeId = null;
            LeaveIntake();
        }

        IsMilestone = true;
        StartDate = null;
        OriginalDueDate = null;
        MilestoneLateToldFor = null;
        return dropped;
    }

    /// <summary>Marks the date of a Milestone that passed before <paramref name="today" /> as already told of.</summary>
    public void CountPassedMilestoneDateAsTold(DateOnly today)
    {
        if (IsMilestone && DueDate < today)
            MilestoneLateToldFor = DueDate;
    }

    /// <summary>
    ///     Makes the Milestone an ordinary task again, its plain date becoming its Due date and its Original due date; one with a team and no person enters
    ///     that team's Intake at <paramref name="now" />. Answers whether it entered Intake.
    /// </summary>
    public bool UnmarkMilestone(DateTimeOffset now)
    {
        IsMilestone = false;
        OriginalDueDate = DueDate;
        MilestoneLateToldFor = null;
        if (!IsInIntake)
            return false;

        EnterIntake(now);
        return true;
    }

    /// <summary>
    ///     Puts the task where <paramref name="assignment" /> says; a person who gets it ends an unanswered question. Whoever gives it to somebody else is then the last to have
    ///     assigned it, unless they hand it off.
    /// </summary>
    public void Place(AssignedPlacement assignment)
    {
        (AssignmentPlacement placement, long? assignerId, DateTimeOffset at) = assignment;
        if (AssigneeId != placement.AssigneeId)
        {
            AssignedAt = placement.AssigneeId is null ? null : at;
            if (assignerId is { } personId && placement.AssigneeId is { } assigneeId && assigneeId != personId && !IsHandOff(personId, placement))
                LastAssignedById = personId;
        }

        if (placement.AssigneeId is not null)
            QuestionAsker = default;

        AssigneeTeamId = placement.TeamId;
        AssigneeId = placement.AssigneeId;
        SuggestedAssigneeId = placement.SuggestedAssigneeId;
    }

    /// <summary>Takes the task from whoever has it, leaving it to nobody.</summary>
    public void LeaveTeam()
    {
        AssignedAt = null;
        AssigneeTeamId = null;
        AssigneeId = null;
        SuggestedAssigneeId = null;
        LastAssignedById = null;
        LeaveIntake();
    }

    /// <summary>Leaves the question of <paramref name="asker" /> unanswered, unless the task has no Requester or is assigned to a person.</summary>
    public void KeepQuestion(QuestionAsker asker)
    {
        if (RequesterId is not null && AssigneeId is null)
            QuestionAsker = asker;
    }

    /// <summary>Takes the task from whoever has it to the Intake of the team with <paramref name="teamId" />; answers the Start date it dropped.</summary>
    public DateMove SendToIntake(long teamId, DateTimeOffset now)
    {
        Place(new AssignedPlacement(new AssignmentPlacement(teamId), null, now));
        return EnterIntake(now);
    }

    /// <summary>Records that the task entered Intake at <paramref name="now" />, keeping its earlier age when <paramref name="shouldKeepAge" /> is set; answers the Start date it dropped, as Intake holds none.</summary>
    public DateMove EnterIntake(DateTimeOffset now, bool shouldKeepAge = false)
    {
        DateMove dropped = new(StartDate, null);
        StartDate = null;
        IntakeEnteredAt = shouldKeepAge ? IntakeEnteredAt ?? now : now;
        TriageTargetRemindedAt = null;
        return dropped;
    }

    /// <summary>Clears Intake ageing and reminder state when the task leaves Intake.</summary>
    public void LeaveIntake()
    {
        IntakeEnteredAt = null;
        TriageTargetRemindedAt = null;
    }

    /// <summary>Sets the Due date when accepting the task, keeping the first Original due date and leaving the push count untouched.</summary>
    public DueDateChange AcceptDueDate(DateOnly? dueDate)
    {
        DateOnly? from = DueDate;
        DueDate = dueDate;
        if (dueDate is { } chosen && !IsMilestone)
            OriginalDueDate ??= chosen;

        bool didPassRequested = DidPassRequested(from, dueDate);
        bool shouldTellRequester = !IsMilestone && RequesterId is not null && dueDate != RequestedDate && (dueDate != from || from is null);
        DateMove start = StartMovedBy(from, dueDate);
        StartDate = start.To;
        return new DueDateChange(from, dueDate, didPassRequested, shouldTellRequester) { Start = start, DidStopRepeat = StopRepeatWithoutDueDate() };
    }

    /// <summary>Changes or clears the Due date by hand or by a Rule, incrementing <see cref="PushCount" /> when moved later; a Milestone's plain date just moves.</summary>
    public DueDateChange ChangeDueDate(DateOnly? dueDate)
    {
        DateOnly? from = DueDate;
        if (IsMilestone)
        {
            DueDate = dueDate;
            return new DueDateChange(from, dueDate, DidPassRequested: false, ShouldTellRequester: false) { DidStopRepeat = StopRepeatWithoutDueDate() };
        }

        if (from is not null && dueDate is { } next && next > from)
            PushCount++;

        if (dueDate is { } chosen)
            OriginalDueDate ??= chosen;

        DueDate = dueDate;
        DateMove start = StartMovedBy(from, dueDate);
        StartDate = start.To;
        return new DueDateChange(from, dueDate, DidPassRequested(from, dueDate), dueDate != from && RequesterId is not null)
        {
            Start = start,
            DidStopRepeat = StopRepeatWithoutDueDate(),
        };
    }

    /// <summary>Sets or clears the Start date; a new one the task cannot hold leaves it as it was and is answered with why.</summary>
    public StartDateFault SetStartDate(DateOnly? start)
    {
        StartDateFault fault = start is { } date && date != StartDate ? CheckStartDate(date, DueDate) : StartDateFault.None;
        if (fault == StartDateFault.None)
            StartDate = start;

        return fault;
    }

    /// <summary>Puts back the assignee, team, who last assigned it, Intake place and waiting time, Requester, unanswered question and dropped Start date that <paramref name="change" /> replaced.</summary>
    public void UndoAssignmentChange(AssignmentChange change)
    {
        AssigneeId = change.AssigneeIdBefore;
        AssigneeTeamId = change.AssigneeTeamIdBefore;
        SuggestedAssigneeId = change.SuggestedAssigneeIdBefore;
        LastAssignedById = change.LastAssignedByIdBefore;
        AssignedAt = change.AssignedAtBefore;
        IntakeEnteredAt = change.IntakeEnteredAtBefore;
        TriageTargetRemindedAt = change.TriageTargetRemindedAtBefore;
        RequesterId = change.RequesterIdBefore;
        QuestionAsker = change.QuestionAskerBefore;
        if (change.DidDropStartDate)
            StartDate = change.StartDateBefore;
    }

    /// <summary>Puts back the status, close time, Intake waiting time, unanswered question and dropped Start date that <paramref name="change" /> replaced.</summary>
    public void UndoStatusChange(StatusChange change)
    {
        Status = change.StatusBefore;
        if (change.IsOpenThroughout)
            return;

        ClosedAt = change.ClosedAtBefore;
        KeepQuestion(change.QuestionAskerBefore);
        IntakeEnteredAt = change.IntakeEnteredAtBefore;
        TriageTargetRemindedAt = change.TriageTargetRemindedAtBefore;
        MilestoneLateToldFor = change.MilestoneLateToldForBefore;
        if (change.DidDropStartDate)
            StartDate = change.StartDateBefore;
    }

    /// <summary>Puts back the dates <paramref name="change" /> changed, with the Original due date, push and Repeat it took.</summary>
    public void UndoDateChange(DateChange change)
    {
        if (change.Due.IsMoved)
        {
            DueDate = change.Due.From;
            OriginalDueDate = change.OriginalDueDateBefore;
            if (change.DidCountPush && change.IsShift)
                ShiftPushCount--;
            else if (change.DidCountPush)
                PushCount--;

            if (change.StoppedRepeat is { } repeat)
                Repeat = repeat;
        }

        if (change.Start.IsMoved)
            StartDate = change.Start.From;
    }

    /// <summary>
    ///     Moves the Due date and the Original due date out by <paramref name="workingDays" /> spent waiting on reviewers or a decider, which is not a manual
    ///     push; the Requester and the leads are told when that passes the Requested date.
    /// </summary>
    public DueDateChange ExtendDueDate(int workingDays, WorkingCalendar calendar)
    {
        DateOnly? from = DueDate;
        DueDate = from is { } due ? calendar.AddWorkingDays(due, workingDays) : null;
        if (OriginalDueDate is { } original)
            OriginalDueDate = calendar.AddWorkingDays(original, workingDays);

        bool didPassRequested = DidPassRequested(from, DueDate);
        return new DueDateChange(from, DueDate, didPassRequested, didPassRequested && RequesterId is not null);
    }

    /// <summary>Puts the Due date and the Original due date back to what they were before <see cref="ExtendDueDate" /> moved them.</summary>
    public void PutDueDateBack(DateOnly? due, DateOnly? original)
    {
        DueDate = due;
        OriginalDueDate = original;
    }

    /// <summary>
    ///     Moves the Start date and Due date later by <paramref name="workingDays" />, keeping the task's length, as a push: the Original due date
    ///     stays and <see cref="ShiftPushCount" /> rises; the Requester is told, and the leads when it passes the Requested date. A Milestone's plain
    ///     date just moves, telling nobody.
    /// </summary>
    public DueDateChange ShiftDates(int workingDays, WorkingCalendar calendar)
    {
        DateOnly from = DueDate ?? throw new InvalidOperationException($"Task {Id} has no Due date to shift.");
        DateOnly to = calendar.AddWorkingDays(from, workingDays);
        if (IsMilestone)
        {
            DueDate = to;
            return new DueDateChange(from, to, DidPassRequested: false, ShouldTellRequester: false);
        }

        DateMove start = StartDate is { } begins ? new DateMove(begins, calendar.AddWorkingDays(begins, workingDays)) : default;
        OriginalDueDate ??= from;
        DueDate = to;
        StartDate = start.To ?? StartDate;
        ShiftPushCount++;
        return new DueDateChange(from, to, DidPassRequested(from, to), RequesterId is not null) { Start = start };
    }

    /// <summary>
    ///     A new open task as the task's next copy, its dates <paramref name="days" /> later and made at <paramref name="now" />: it keeps the name,
    ///     description, Requester, assignee, who last assigned it and project, and nothing of the task's comments, Reviews, Decisions, subtasks or Suggested assignee.
    ///     The copy of an Outside request is none itself and has no Requester.
    /// </summary>
    public TaskItem CopyShiftedBy(int days, DateTimeOffset now)
    {
        TaskItem copy = new()
        {
            ProjectId = ProjectId,
            Name = Name,
            Description = Description,
            Status = WorkStatus.ToDo,
            CreatedAt = now,
            RequestedDate = RequestedDate?.AddDays(days),
            DueDate = DueDate?.AddDays(days),
            StartDate = StartDate?.AddDays(days),
            RequesterId = IsOutside ? null : RequesterId,
            AssigneeId = AssigneeId,
            AssigneeTeamId = AssigneeTeamId,
            LastAssignedById = LastAssignedById,
            AssignedAt = AssigneeId is null ? null : now,
            SearchText = SearchText,
            NameSearchText = NameSearchText,
        };
        copy.OriginalDueDate = copy.DueDate;
        if (copy.IsInIntake)
            copy.EnterIntake(now);

        return copy;
    }

    public void Describe(StoredText description)
    {
        (Description, _descriptionWords) = (description.Value, description.Words);
        DescriptionVersion++;
    }

    /// <summary>Folds the name and description into <see cref="SearchText" /> and the name into <see cref="NameSearchText" />.</summary>
    public void UpdateSearchText(IMarkdownText markdown)
    {
        SearchText = SearchFolding.Index(Name, _descriptionWords ?? markdown.TextOf(Description));
        NameSearchText = SearchFolding.Index(Name);
    }

    /// <summary>The move of the Start date when the Due date goes from <paramref name="from" /> to <paramref name="to" />: cleared with the Due date, and back by the same days when the Due date lands before it.</summary>
    private DateMove StartMovedBy(DateOnly? from, DateOnly? to)
    {
        if (StartDate is not { } start)
            return default;

        if (to is not { } due)
            return new DateMove(start, null);

        return due < start && from is { } was ? new DateMove(start, start.AddDays(due.DayNumber - was.DayNumber)) : new DateMove(start, start);
    }

    private bool IsStartDateRequirementMet(DateOnly? due) => (DateStanding with { HasDueDate = due is not null }).CanHaveStartDate;

    private bool StopRepeatWithoutDueDate()
    {
        if (DueDate is not null || Repeat is null)
            return false;

        Repeat = null;
        return true;
    }

    private bool DidPassRequested(DateOnly? from, DateOnly? to) =>
        RequestedDate is { } requested && to is { } due && due > requested && (from is null || from <= requested);
}
