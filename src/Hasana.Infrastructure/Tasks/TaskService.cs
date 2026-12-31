using Hasana.Application.Attachments;
using Hasana.Application.Calendar;
using Hasana.Application.Decisions;
using Hasana.Application.Extensions;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.RichText;
using Hasana.Application.Sections;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Activity;
using Hasana.Domain.Attachments;
using Hasana.Domain.Calendar;
using Hasana.Domain.Comments;
using Hasana.Domain.Extensions;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Appreciations;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Deletion;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Forms;
using Hasana.Infrastructure.GitHub;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Intake;
using Hasana.Infrastructure.Likes;
using Hasana.Infrastructure.Mentions;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.Reviews;
using Hasana.Infrastructure.RichText;
using Hasana.Infrastructure.Sections;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TaskService(
    HasanaDbContext db,
    IWorkChanges changes,
    ITaskAccess tasks,
    ITaskFacets facets,
    IActivityLog activity,
    IProjectActivityLog projectActivity,
    ITaskStatuses statuses,
    IDescriptionHistory descriptions,
    IReplacedDescriptions replacements,
    INoticeProducer notices,
    IDescriptionMentions mentions,
    ICurrentSession session,
    IChangeActor actor,
    IVisibility visibility,
    ITaskHands hands,
    IFormRequirement requirement,
    INewTasks newTasks,
    ITaskNameLabels nameLabels,
    ITriageGate triage,
    ITaskReviews reviews,
    IReviewTypes reviewTypes,
    IExpectedDeliverables expected,
    IPullRequests pullRequests,
    IRichText richText,
    ISelfSavedTexts texts,
    IMarkdownText markdownText,
    ITeamRights rights,
    IWorkingCalendarService calendar,
    ITaskRows taskRows,
    ITaskRowFacetReader rowFacets,
    ITaskRowRightsReader rowRights,
    IGivenLikes likes,
    IGivenAppreciations appreciations,
    IDeletionRights deletionRights,
    IRelatedTaskViews relatedTasks,
    IMemberLoadReader memberLoads,
    ISharedReads reads,
    TimeProvider clock) : ITaskService
{
    public Task<TaskDetail> GetTaskAsync(long taskId, CancellationToken cancellationToken) => reads.ReadTogetherAsync(async () =>
    {
        TaskItem task = await tasks.RequireReadAsync(taskId, cancellationToken);
        await db.Entry(task).Reference(item => item.Assignee).LoadAsync(cancellationToken);
        await db.Entry(task).Reference(item => item.AssigneeTeam).LoadAsync(cancellationToken);
        await db.Entry(task).Reference(item => item.Requester).LoadAsync(cancellationToken);
        await db.Entry(task).Reference(item => item.SuggestedAssignee).LoadAsync(cancellationToken);
        await db.HandOffs.Include(handOff => handOff.Person).Where(handOff => handOff.TaskId == taskId).LoadAsync(cancellationToken);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        bool isReadThroughProject = await db.Tasks.Where(scope.TasksThroughProjects).AnyAsync(item => item.Id == taskId, cancellationToken);
        WorkingCalendar workingCalendar = await calendar.ReadCalendarAsync(clock, cancellationToken);
        List<SectionView> subtasks = await ReadSubtasksAsync(taskId, new TaskRowsReader(scope, workingCalendar.Today), cancellationToken);
        IReadOnlyList<PersonSummary> followers = await facets.ReadFollowersAsync(task.Id, cancellationToken);
        IReadOnlyList<TaskHomeView> homes = await facets.ReadHomesWithSectionsAsync(task.Id, cancellationToken);
        IReadOnlyList<TaskFieldView> fields = await facets.ReadFieldsAsync(task.Id, homes, cancellationToken);
        bool canChange = await tasks.CanChangeAsync(task, cancellationToken);
        long callerId = session.RequirePersonId();
        TeamRights teamRights = await rights.GetAsync(callerId, task.AssigningTeamId, cancellationToken);
        WorkReviewView? review = await reviews.ReadAsync(task, canChange, cancellationToken);
        if (review is not null && review.Deliverables.Any(deliverable => deliverable.PullRequest is not null))
            await pullRequests.RequestRefreshAsync(task.Id, cancellationToken);

        IReadOnlyList<DecisionRequestView> decisions = await reviews.ReadDecisionsAsync(task, canChange, cancellationToken);
        DueDatePause? pause = task.IsClosed ? null : await db.OpenDueDatePauses.AsNoTracking().SingleOrDefaultAsync(item => item.TaskId == taskId, cancellationToken);
        (string description, string descriptionHtml) = await richText.ShowAsync(task.Description, canChange, cancellationToken);
        return TaskDetail.From(task, new TaskDetailReadout
        {
            Caller = new TaskChanger(callerId, canChange),
            TeamRights = teamRights,
            Description = description,
            DescriptionHtml = descriptionHtml,
            SubtaskSections = await rowFacets.AddToAsync(subtasks, fields.Select(field => field.FieldId).ToList(), cancellationToken),
            CanAssign = await hands.MayAssignAsync(task.AssigningTeamId, cancellationToken),
            Homes = homes,
            Fields = fields,
            Tags = await facets.ReadTagsAsync(task.Id, homes, cancellationToken),
            Followers = followers,
            CanAddToProject = isReadThroughProject && scope.CanWorkOnProjects,
            Dependencies = await facets.ReadDependenciesAsync(taskId, canChange, cancellationToken),
            Review = review,
            HasReviewTypeLeft = canChange && !task.IsClosed && review is not null && await reviewTypes.HasWorkTypeLeftAsync(task, review.WaitingTypeIds, cancellationToken),
            Triage = new TriageRights(await triage.MayTriageAsync(task, cancellationToken), await triage.MayClaimAsync(task, cancellationToken)),
            DecisionRequests = decisions,
            Attachments = await ReadAttachmentsAsync(task, canChange, cancellationToken),
            IsToReassign = await db.TasksToReassign.AnyAsync(item => item.Id == taskId, cancellationToken),
            IsLate = pause is null && !task.IsClosed && task.DueDate is { } due && workingCalendar.IsLate(due),
            CanDelete = await deletionRights.MayDeleteTaskAsync(task, cancellationToken),
            Pause = pause is null ? null : DuePauseView.From(new DuePauseFacts(pause.PausedAt, pause.LateDays, review, decisions, workingCalendar)),
            RelatedTasks = await relatedTasks.ReadAsync(taskId, canChange, cancellationToken),
            IsRepeatCopyInIntake = task.IsInIntake && await db.IsRepeatCopyAsync(taskId, cancellationToken),
            ReturnNote = task.IsInIntake ? (await db.ReadReturnNotesAsync([taskId], cancellationToken)).GetValueOrDefault(taskId) : null,
            CanFollow = isReadThroughProject || !await db.Tasks.Where(scope.TasksOnlyFromBelow).AnyAsync(item => item.Id == taskId, cancellationToken),
            CanDuplicate = (await rights.GetAsync(callerId, task.Project.TeamId, cancellationToken)).Has(TeamRight.WorkOnProjects),
            Likes = (await likes.ReadOfTasksAsync([taskId], cancellationToken))[taskId],
            Expected = await expected.ReadAsync(task, canChange, cancellationToken),
            CompletionRefusal = await FindCompletionRefusalAsync(task, review is not null || decisions.Count > 0, cancellationToken),
            Appreciations = await appreciations.ReadViewAsync(task, callerId, cancellationToken),
        });
    });

    public Task<IReadOnlyList<TaskRowRights>> GetRowRightsAsync(TaskRowRightsQuery query, CancellationToken cancellationToken) =>
        reads.ReadTogetherAsync(() => rowRights.ReadAsync(query.TaskIds, cancellationToken));

    public async Task<long> QuickAddAsync(QuickAddForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        return (await QuickAddEachAsync(QuickAddManyForm.Of(form, [form.Name]), cancellationToken))[0];
    }

    public Task<NewTaskReach> GetNewTaskReachAsync(long projectId, CancellationToken cancellationToken) => reads.ReadTogetherAsync(async () =>
    {
        long callerId = session.RequirePersonId();
        if (await db.Projects.Where(project => project.Id == projectId).Select(project => (long?)project.TeamId).SingleOrDefaultAsync(cancellationToken) is not { } teamId
            || !(await rights.GetAsync(callerId, teamId, cancellationToken)).Has(TeamRight.WorkOnProjects))
            return NewTaskReach.NONE;

        return await ReadReachAsync(teamId, cancellationToken);
    });

    public Task<NewTaskReach> GetNewSubtaskReachAsync(long parentId, CancellationToken cancellationToken) => reads.ReadTogetherAsync(async () =>
    {
        TaskItem parent = await tasks.FindForChangeAsync(parentId, cancellationToken);
        return await ReadReachAsync(parent.Project.TeamId, cancellationToken);
    });

    public Task<IReadOnlyList<long>> QuickAddManyAsync(QuickAddManyForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        return QuickAddEachAsync(form, cancellationToken);
    }

    public async Task<long> CreateTaskAsync(NewTaskForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long projectId = form.ProjectId!.Value;
        return (await AddToProjectAsync([new NewTask(projectId, form.Name.Trim(), new ActivityChange(ActivityKind.Created))], async added =>
        {
            long teamId = await OwningTeamOfAsync(projectId, cancellationToken);
            if (form is { IsOwnWhereAllowed: true, AssigneeId: null } && await hands.MayAssignSelfAsync(teamId, cancellationToken))
                await GiveToCallerAsync(added, form.DueDate, cancellationToken);
            else
                await GiveAsAskedAsync(added, new GivenAtStart(teamId, form.AssigneeId, form.DueDate) { IsForTeam = form.IsForTeam }, cancellationToken);
        }, cancellationToken))[0];
    }

    public async Task<long> AddSubtaskAsync(NewSubtaskForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        return (await AddEachSubtaskAsync(NewSubtasksForm.Of(form, [form.Name]), cancellationToken))[0];
    }

    public Task<IReadOnlyList<long>> AddSubtasksAsync(NewSubtasksForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        return AddEachSubtaskAsync(form, cancellationToken);
    }

    public async Task RenameTaskAsync(TaskRenameForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await changes.ChangeTaskAsync(form.TaskId, async task =>
        {
            string previous = task.Name;
            string name = form.Name.Trim();
            if (name == previous)
                return;

            task.Name = name;
            await nameLabels.TakeFromNamesAsync([task], cancellationToken);
            if (task.Name != previous)
                activity.Record(task, new ActivityChange(ActivityKind.Renamed, previous, task.Name));
        }, cancellationToken);
    }

    public async Task<SavedDescription> DescribeTaskAsync(TaskDescriptionForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await tasks.FindForChangeAsync(form.TaskId, cancellationToken);
        StoredText description = TextLimit.OF_DESCRIPTION.Store(form.Description, markdownText, cancellationToken);
        long[] held = form.IsLeaving || actor.IsAgent || actor.PersonId is null ? [form.TaskId, .. description.Value.Mentions(cancellationToken).IdsOf(MentionKind.Task)] : [form.TaskId];
        StandingText? standing = null;
        await changes.ChangeTogetherAsync(async () =>
        {
            await changes.ChangeTasksAsync(held, async () =>
            {
                TaskItem task = await tasks.FindForChangeAsync(form.TaskId, cancellationToken);
                string previous = task.Description;
                WrittenText written = WrittenText.From(form, description);
                standing = await texts.DescribeAsync(task, written, cancellationToken);
                if (!standing.DidChange)
                    return;

                DescriptionRevision? revision = await RecordDescriptionAsync(task, previous, cancellationToken);
                await replacements.TellAsync(new DescriptionReplacement(task, previous, written, revision), cancellationToken);
            }, cancellationToken);
            if (form.IsLeaving)
                await LeaveTaskDescriptionAsync(form.TaskId, cancellationToken);
        }, cancellationToken);
        return (await richText.ShowAsync(standing!.Text, canEdit: true, cancellationToken)).AsSaved(standing);
    }

    public async Task AddToTaskDescriptionAsync(TaskDescriptionAdditionForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await changes.ChangeTaskAsync(form.TaskId, async task =>
        {
            string previous = task.Description;
            if (task.TryDescribe(TextLimit.OF_DESCRIPTION.Store(previous.AppendWord(form.Markdown), markdownText, cancellationToken)))
                await RecordDescriptionAsync(task, previous, cancellationToken);
        }, cancellationToken);
    }

    public Task LeaveTaskDescriptionAsync(long taskId, CancellationToken cancellationToken) => mentions.SettleAsync(Described(taskId), cancellationToken);

    public async Task<StatusChangeResult> SetStatusAsync(TaskStatusForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        StatusChangeResult result = StatusChangeResult.NONE;
        await changes.ChangeTaskAsync(form.TaskId, async task =>
        {
            result = StatusChangeResult.NONE;
            TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
            if (form.Status == task.Status)
                return;

            ReviewedTask reviewed = new(task, state);
            (actor.Kind == ActorKind.Rule ? reviewed.CheckRuleStatus(form.Status) : reviewed.CheckManualStatus(form.Status))?.ToRefusal().Throw();
            result = await statuses.SetByHandAsync(new StatusByHand(task, state, form.Status) { IsNoticeHeld = form.IsNoticeHeld }, cancellationToken);
            if (task.Status == WorkStatus.Rejected && state.Work is { HasOpenRejection: true })
                await notices.ProduceToRequesterAsync(task, NoticeKind.ClosedAsRejected, cancellationToken);
        }, cancellationToken);
        return result;
    }

    public Task<AssignmentChangeResult> AssignTaskAsync(AssignTaskForm form, CancellationToken cancellationToken) =>
        hands.AssignAsync(form, sharedTicket: null, cancellationToken);

    public Task HandOffAsync(SendToTeamForm form, CancellationToken cancellationToken) =>
        hands.ChangeAsync(new TaskHandIntentionBase.HandOff(form), cancellationToken);

    public Task<IReadOnlyList<PersonSummary>> GetAssignableAsync(long taskId, CancellationToken cancellationToken) => reads.ReadTogetherAsync(async () =>
        await FindAssigningTaskAsync(taskId, cancellationToken) is { } task
            ? await hands.ListAssignableAsync(task.AssigningTeamId, cancellationToken)
            : []);

    public Task<IReadOnlyList<TeamChoice>> GetDestinationsAsync(long taskId, CancellationToken cancellationToken) => reads.ReadTogetherAsync<IReadOnlyList<TeamChoice>>(async () =>
    {
        TaskItem task = await tasks.RequireReadAsync(taskId, cancellationToken);
        if (!AssignmentRule.MayPassOn(task.AssigneeId, session.RequirePersonId()) && !await hands.MayAssignAsync(task.AssigningTeamId, cancellationToken))
            return [];

        IReadOnlySet<long> requiring = await requirement.FindRequiringTeamsAsync([task], cancellationToken);
        return (await hands.ListDestinationsAsync(cancellationToken)).Select(team => team.RequiringFormIn(requiring)).ToList();
    });

    public async Task<AssigneeLoads> GetAssigneeLoadsAsync(long taskId, CancellationToken cancellationToken)
    {
        TaskItem task = await tasks.RequireReadAsync(taskId, cancellationToken);
        if (!await hands.MayAssignAsync(task.AssigningTeamId, cancellationToken) && !await triage.MayTriageAsync(task, cancellationToken))
            return AssigneeLoads.NONE;

        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        WorkspaceStanding standing = await db.ReadStandingAsync(session.RequirePersonId(), cancellationToken);
        long[] workloadTeams = tree.TeamIds.Where(teamId => tree.RightsIn(teamId, standing).Has(TeamRight.SeeWorkload)).ToArray();
        if (workloadTeams.Length == 0)
            return AssigneeLoads.NONE;

        IQueryable<long> people = db.TeamMemberships.AsNoTracking()
            .Where(membership => workloadTeams.Contains(membership.TeamId)
                                 && membership.Role != TeamRole.Guest
                                 && membership.Person.DeactivatedAt == null)
            .Select(membership => membership.PersonId)
            .Distinct();
        List<long> personIds = await people.ToListAsync(cancellationToken);
        if (personIds.Count == 0)
            return AssigneeLoads.NONE;

        int memberCapacity = await memberLoads.ReadMemberCapacityAsync(cancellationToken);
        Dictionary<long, int> counts = await memberLoads.ReadOpenTasksAsync(people, cancellationToken);
        return new AssigneeLoads(memberCapacity, personIds.ToDictionary(id => id, id => counts.GetValueOrDefault(id)));
    }

    public Task<IReadOnlyList<RecentAssignee>> GetRecentAssigneesAsync(long taskId, bool isTeamOnly, CancellationToken cancellationToken) => reads.ReadTogetherAsync(async () =>
        await FindAssigningTaskAsync(taskId, cancellationToken) is { } task
            ? await hands.ListRecentAssigneesAsync(task.AssigningTeamId, isTeamOnly || task.IsClosed, cancellationToken)
            : []);

    public Task ReturnTaskAsync(ReturnTaskForm form, CancellationToken cancellationToken) =>
        hands.ChangeAsync(new TaskHandIntentionBase.Return(form), cancellationToken);

    public async Task MoveSubtaskAsync(MoveSubtaskForm form, CancellationToken cancellationToken) =>
        await changes.ChangeTaskUnderParentsAsync(form.SubtaskId, async subtask =>
        {
            if (subtask.ParentId is not { } parentId)
                throw new RefusedException(Refusal.UnknownTask);

            long? from = subtask.SectionId;
            if (await db.SectionsOfTask(parentId).MoveAsync(subtask, form, cancellationToken))
                await RecordMoveAsync(subtask, from, cancellationToken);
        }, cancellationToken);

    public async Task SetRequestedDateAsync(TaskDateForm form, CancellationToken cancellationToken) =>
        await changes.ChangeTaskAsReaderAsync(form.TaskId, async task =>
        {
            if (task.IsClosed)
                throw new RefusedException(Refusal.ClosedTaskDatesNotChanged);

            bool canChange = await tasks.CanChangeAsync(task, cancellationToken);
            if (!task.MayChangeRequestedDate(new TaskChanger(actor.PersonId, canChange)))
                throw new RefusedException(Refusal.RequestedDateNotAllowed);

            if (form.Date == task.RequestedDate)
                return;

            activity.Record(task, new ActivityChange(ActivityKind.RequestedDateChanged, task.RequestedDate.ToIsoDate(), form.Date.ToIsoDate()));
            task.RequestedDate = form.Date;
        }, cancellationToken);

    public async Task ChangeRepeatAsync(RepeatForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await changes.ChangeTaskUnderParentsAsReaderAsync(form.TaskId, async task =>
        {
            long callerId = session.RequirePersonId();
            if (!task.MayChangeRepeat(new TaskChanger(callerId, await tasks.CanChangeAsync(task, cancellationToken))))
                throw new RefusedException(Refusal.ProjectChangeNotAllowed);

            if (form.Pattern is not { } pattern)
            {
                StopRepeat(task);
                return;
            }

            if (task.IsClosed)
                throw new RefusedException(Refusal.RepeatOnClosedTask);

            if (task.DueDate is not { } due)
                throw new RefusedException(Refusal.RepeatNeedsDueDate);

            if (await IsAboveOrBelowRepeatAsync(task.Id, cancellationToken))
                throw new RefusedException(Refusal.RepeatAboveOrBelow);

            if (task.Repeat is { } current && current.IsSamePattern(pattern))
                return;

            activity.Record(task, new ActivityChange(ActivityKind.RepeatChanged, task.Repeat?.Kind.ToString(), pattern.Kind.ToString()));
            task.Repeat = task.Repeat?.ChangedTo(pattern, due) ?? Repeat.Start(pattern, due).FirstSetBy(callerId);
        }, cancellationToken);
    }

    public async Task SetMilestoneAsync(MilestoneForm form, CancellationToken cancellationToken) =>
        await changes.ChangeTaskAsync(form.TaskId, async task =>
        {
            if (form.IsMilestone == task.IsMilestone)
                return;

            if (!form.IsMilestone)
            {
                activity.Record(task, new ActivityChange(ActivityKind.MilestoneUnmarked));
                projectActivity.Record(task.ProjectId, ProjectActivityChange.OfMilestone(ProjectActivityKind.MilestoneUnmarked, task));
                if (!task.UnmarkMilestone(clock.GetUtcNow()))
                    return;

                long teamId = task.AssigneeTeamId!.Value;
                if (await requirement.IsHeldToFormByAsync(teamId, cancellationToken))
                    throw new RefusedException(Refusal.FormRequiredForMilestone);

                await notices.ProduceLandedAsync(task, teamId, cancellationToken);
                return;
            }

            if (!task.MayMarkMilestone(canChangeTask: true))
                throw new RefusedException(Refusal.MilestoneNeedsDeliveryProject);

            DateMove dropped = (await db.MarkMilestonesAsync([task], cancellationToken))[task.Id];
            activity.Record(task, new ActivityChange(ActivityKind.MilestoneMarked) { AssigneeTeamId = task.AssigneeTeamId });
            activity.RecordStartMoved(task, dropped);
            projectActivity.Record(task.ProjectId, ProjectActivityChange.OfMilestone(ProjectActivityKind.MilestoneMarked, task));
        }, cancellationToken);

    private static DescribedItem Described(long taskId) => new(DescribedKind.Task, taskId);

    /// <summary>Keeps in the history that the description of <paramref name="task" /> no longer says <paramref name="previous" />, and holds its Mentions; answers what the history keeps of the change.</summary>
    private async Task<DescriptionRevision?> RecordDescriptionAsync(TaskItem task, string previous, CancellationToken cancellationToken)
    {
        DescriptionRevision? revision = await descriptions.RecordAsync(new DescriptionEdit(task, previous, task.Description), cancellationToken);
        await mentions.HoldAsync(new DescriptionWriting(Described(task.Id), previous, task.Description), cancellationToken);
        return revision;
    }

    /// <summary>Adds a task for each name of <paramref name="form" />, whose answers passed their rules.</summary>
    private Task<IReadOnlyList<long>> QuickAddEachAsync(QuickAddManyForm form, CancellationToken cancellationToken)
    {
        List<NewTask> wanted = form.Names.Select(name => new NewTask(form.ProjectId, name.Trim(), new ActivityChange(ActivityKind.Created)) { SectionId = form.SectionId }).ToList();
        return AddToProjectAsync(wanted, async added =>
        {
            if (form.OwnDueDate is not null)
                await GiveToCallerAsync(added, form.OwnDueDate, cancellationToken);
            else
                await GiveAsAskedAsync(added, new GivenAtStart(await OwningTeamOfAsync(form.ProjectId, cancellationToken), form.AssigneeId, form.DueDate), cancellationToken);
        }, cancellationToken);
    }

    /// <summary>Dates <paramref name="added" />, at least one and all just added to one project, and assigns them, as <paramref name="given" /> asks; nothing when it asks neither.</summary>
    private async Task GiveAsAskedAsync(IReadOnlyList<TaskItem> added, GivenAtStart given, CancellationToken cancellationToken)
    {
        if (given is { AssigneeId: null, DueDate: null, IsForTeam: false })
            return;

        if (given.DueDate is not null && given.AssigneeId != session.RequirePersonId() && !await MayDateAnyAsync(given.TeamId, cancellationToken))
            throw new RefusedException(Refusal.DueDateNotAllowed);

        if (given is { AssigneeId: null, IsForTeam: false })
        {
            Date(added, given.DueDate);
            return;
        }

        AssignmentPlacement placement = await hands.PlaceNewAsAskedAsync(given.TeamId, new AssignTaskForm { PersonId = given.AssigneeId, TeamId = given.TeamId }, cancellationToken);
        Date(added, given.DueDate);
        await GiveAsync(added, placement, cancellationToken);
    }

    /// <summary>Whom and with what days the caller may give a new task of the team with <paramref name="teamId" />.</summary>
    private async Task<NewTaskReach> ReadReachAsync(long teamId, CancellationToken cancellationToken) =>
        new(await hands.ListAssignableAsync(teamId, cancellationToken), await MayDateAnyAsync(teamId, cancellationToken));

    /// <summary>Whether the caller may date the tasks of the team with <paramref name="teamId" /> that are not theirs.</summary>
    private async Task<bool> MayDateAnyAsync(long teamId, CancellationToken cancellationToken) =>
        (await rights.GetAsync(session.RequirePersonId(), teamId, cancellationToken)).Has(TeamRight.Dispatch);

    /// <summary>Adds a subtask for each name of <paramref name="form" />, whose answers passed their rules.</summary>
    private async Task<IReadOnlyList<long>> AddEachSubtaskAsync(NewSubtasksForm form, CancellationToken cancellationToken)
    {
        List<TaskItem> added = [];
        await changes.ChangeTaskUnderParentsAsync(form.ParentId, async parent =>
        {
            OrderedSections<SubtaskSection, TaskItem> sections = db.SectionsOfTask(parent.Id);
            await sections.RequireAsync(form.SectionId, cancellationToken);
            int position = await sections.NextPlaceAsync(form.SectionId, cancellationToken);
            await db.Entry(parent).Collection(task => task.Ancestors).LoadAsync(cancellationToken);
            added = form.Names.Select((name, index) => newTasks.AddSubtask(new NewSubtask(parent, name.Trim(), position + index) { SectionId = form.SectionId })).ToList();
            await changes.SaveSoFarAsync(cancellationToken);
            await nameLabels.TakeFromNamesAsync(added, cancellationToken);
            foreach (TaskItem subtask in added)
                activity.Record(parent, new ActivityChange(ActivityKind.SubtaskAdded, To: subtask.Name, TargetId: subtask.Id));

            await GiveAsAskedAsync(added, new GivenAtStart(parent.Project.TeamId, form.AssigneeId, form.DueDate), cancellationToken);
        }, cancellationToken);
        return added.Select(task => task.Id).ToList();
    }

    /// <summary>Adds the tasks <paramref name="wanted" />, at least one, to one section of their project and finishes them with <paramref name="complete" /> in the same change; answers their ids.</summary>
    private async Task<IReadOnlyList<long>> AddToProjectAsync(IReadOnlyList<NewTask> wanted, Func<IReadOnlyList<TaskItem>, Task> complete, CancellationToken cancellationToken)
    {
        IReadOnlyList<TaskItem> added = [];
        await changes.ChangeProjectAsync(wanted[0].ProjectId, async () =>
        {
            added = await newTasks.AddAllAsync(wanted, cancellationToken);
            await nameLabels.TakeFromNamesAsync(added, cancellationToken);
            await complete(added);
        }, cancellationToken);
        return added.Select(task => task.Id).ToList();
    }

    /// <summary>Assigns <paramref name="added" />, at least one and all just added to one project, to the caller, due on <paramref name="due" /> if any.</summary>
    private async Task GiveToCallerAsync(IReadOnlyList<TaskItem> added, DateOnly? due, CancellationToken cancellationToken)
    {
        AssignmentPlacement placement = await hands.PlaceNewOnCallerAsync(await OwningTeamOfAsync(added[0].ProjectId, cancellationToken), cancellationToken);
        Date(added, due);
        await GiveAsync(added, placement, cancellationToken);
    }

    /// <summary>Makes <paramref name="due" />, if any, the Due date of <paramref name="added" />, all just added.</summary>
    private static void Date(IReadOnlyList<TaskItem> added, DateOnly? due)
    {
        if (due is not { } day)
            return;

        foreach (TaskItem task in added)
            task.AcceptDueDate(day);
    }

    /// <summary>Gives <paramref name="added" />, all just added, to where <paramref name="placement" /> says.</summary>
    private async Task GiveAsync(IReadOnlyList<TaskItem> added, AssignmentPlacement placement, CancellationToken cancellationToken)
    {
        await changes.SaveSoFarAsync(cancellationToken);
        await hands.GiveNewAsync(added.Select(task => new PlacedTask(task, placement)).ToList(), cancellationToken);
    }

    private Task<long> OwningTeamOfAsync(long projectId, CancellationToken cancellationToken) =>
        db.Projects.Where(project => project.Id == projectId).Select(project => project.TeamId).SingleAsync(cancellationToken);

    /// <summary>What <see cref="SetStatusAsync" /> refuses a person who completes <paramref name="task" />, or takes it back to To do once it is closed; null for nothing.</summary>
    private async Task<Refusal?> FindCompletionRefusalAsync(TaskItem task, bool hasReviews, CancellationToken cancellationToken)
    {
        TaskReviewState state = hasReviews
            ? (await reviews.ReadStatesAsync([task], cancellationToken))[task.Id]
            : new TaskReviewState(null, [], task.Project.ShouldCompleteOnApproval);
        return new ReviewedTask(task, state).CheckManualStatus(task.Status.NextByHand())?.ToRefusal();
    }

    /// <summary>The attachments on a task the caller may read and on its comments, as the caller, who may change the task when <paramref name="canChange" />, sees them.</summary>
    private async Task<IReadOnlyList<AttachmentView>> ReadAttachmentsAsync(TaskItem task, bool canChange, CancellationToken cancellationToken)
    {
        List<Attachment> attachments = await db.Attachments.OnStandingTasks(db).AsNoTracking()
            .Include(attachment => attachment.AddedBy).Include(attachment => attachment.Comment).Include(attachment => attachment.Answers)
            .Where(attachment => attachment.TaskId == task.Id && !attachment.IsDraft && attachment.ReviewRoundId == null && attachment.DecisionRoundId == null)
            .ToListAsync(cancellationToken);
        long me = session.RequirePersonId();
        bool isAdmin = attachments.Any(attachment => attachment.Answers is not null) && (await db.ReadStandingAsync(me, cancellationToken)).IsWorkspaceAdmin;
        IReadOnlySet<long> fixedIds = await expected.ReadFixedAttachmentIdsAsync(task, cancellationToken);
        return AttachmentView.ListOf(attachments, attachment => !fixedIds.Contains(attachment.Id) && (attachment.Comment is { } comment ? comment.AuthorId == me
            : attachment.Answers is null ? canChange : attachment.AddedById == me || isAdmin));
    }

    private void StopRepeat(TaskItem task)
    {
        if (task.Repeat is null)
            return;

        activity.Record(task, new ActivityChange(ActivityKind.RepeatStopped));
        task.Repeat = null;
    }

    /// <summary>The task whose assignee the caller is choosing; null while it waits in an Intake they may not triage.</summary>
    private async Task<TaskItem?> FindAssigningTaskAsync(long taskId, CancellationToken cancellationToken)
    {
        TaskItem task = await tasks.RequireReadAsync(taskId, cancellationToken);
        return task.IsInIntake && !await triage.MayTriageAsync(task, cancellationToken) ? null : task;
    }

    /// <summary>Whether a task above or below the task with <paramref name="taskId" /> repeats.</summary>
    private Task<bool> IsAboveOrBelowRepeatAsync(long taskId, CancellationToken cancellationToken) =>
        db.Tasks.AnyAsync(other => other.Repeat != null && (db.TaskAncestors.Any(link => link.TaskId == taskId && link.AncestorId == other.Id)
                                                            || db.TaskAncestors.Any(link => link.TaskId == other.Id && link.AncestorId == taskId)), cancellationToken);

    /// <summary>The readable subtasks of a task by its sections, those in no section first.</summary>
    private async Task<List<SectionView>> ReadSubtasksAsync(long taskId, TaskRowsReader reader, CancellationToken cancellationToken)
    {
        List<TaskRowsSection> sections = await db.SubtaskSections.AsNoTracking()
            .Where(section => section.TaskId == taskId)
            .OrderBy(section => section.Position)
            .ThenBy(section => section.Id)
            .Select(section => new TaskRowsSection(section.Id, section.Name))
            .ToListAsync(cancellationToken);
        IOrderedQueryable<TaskItem> subtasks = db.Tasks.AsNoTracking()
            .Where(subtask => subtask.ParentId == taskId)
            .OrderBy(subtask => subtask.Position)
            .ThenBy(subtask => subtask.Id);
        return await taskRows.ReadAsync(new TaskRowsSource<TaskItem>(reader, subtasks, subtask => subtask, subtask => subtask.SectionId), sections, cancellationToken);
    }

    /// <summary>Records on the parent a subtask's move from the section <paramref name="from" />, or within it.</summary>
    private async Task RecordMoveAsync(TaskItem subtask, long? from, CancellationToken cancellationToken)
    {
        TaskItem parent = await tasks.RequireReadAsync(subtask.ParentId!.Value, cancellationToken);
        if (from == subtask.SectionId)
        {
            activity.Record(parent, new ActivityChange(ActivityKind.SubtaskMoved, To: subtask.Name, TargetId: subtask.Id));
            return;
        }

        string? section = subtask.SectionId is { } sectionId
            ? await db.SubtaskSections.Where(item => item.Id == sectionId).Select(item => item.Name).SingleOrDefaultAsync(cancellationToken)
              ?? throw new RefusedException(Refusal.UnknownSection)
            : null;
        activity.Record(parent, new ActivityChange(ActivityKind.SubtaskSectioned, From: subtask.Name, To: section, TargetId: subtask.Id));
    }
}
