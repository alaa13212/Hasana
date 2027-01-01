using Hasana.Application.Calendar;
using Hasana.Application.Extensions;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Sections;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.AccessRequests;
using Hasana.Domain.Calendar;
using Hasana.Domain.Extensions;
using Hasana.Domain.Forms;
using Hasana.Domain.Organisations;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Views;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.AccessRequests;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Deletion;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.LiveUpdates;
using Hasana.Infrastructure.MyWork;
using Hasana.Infrastructure.Reviews;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class ProjectService(HasanaDbContext db, IWorkChanges changes, IProjectAccess access, IVisibility visibility, ILiveReach reach, ICurrentSession session, IWorkingCalendarService calendar, ITaskRows taskRows, ITaskRowFacetReader rowFacets, IReaderMoves moves, ITaskAccess taskAccess, ITaskHands hands, IProjectDependencyLines dependencyLines, IProjectSubtasks subtasks, IDeletionRights deletionRights, IProjectListHomes listHomes, IProjectListReader lists, ISharedProjectLists sharedLists, IProjectActivityLog activity, IProjectCompletion completion, IPastTargetFinishes pastTargetFinishes, INoticeProducer notices, IProjectOwners owners, IStandingEntries standing, IProjectHeadlines headlines, IStatusOwings owings, IItemMembers members, IAccessRequestSettling accessRequests, ISharedReads reads, IRemovedSections removedSections, ITaskReviewers reviewers, TimeProvider clock) : IProjectService
{
    public async Task<IReadOnlyList<ProjectSummary>> GetProjectsAsync(CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        List<Project> readable = await db.Projects.AsNoTracking().Include(project => project.Team).Include(project => project.Owner).Where(scope.Projects)
            .OrderBy(project => project.Name).ThenBy(project => project.Id).ToListAsync(cancellationToken);
        IReadOnlyDictionary<long, ProjectTally> tallies = await headlines.ReadTalliesAsync(readable.Select(project => project.Id).ToList(), cancellationToken);
        HashSet<long> pinned = await db.PinnedProjectIdsAsync(scope, cancellationToken);
        HashSet<long> yours = await CallersProjectIdsAsync(cancellationToken);
        IReadOnlySet<long> worked = await access.WorkedAmongAsync(readable.Select(project => project.TeamId).Distinct(), cancellationToken);
        WorkingCalendar days = await calendar.ReadCalendarAsync(clock, cancellationToken);
        IReadOnlyDictionary<long, ProjectStatusReadout> statuses = await owings.ReadStatusesAsync(tallies.Keys.ToList(), days, cancellationToken);
        return readable.Select(project => ProjectSummary.From(project, new ProjectDirectoryEntry(pinned.Contains(project.Id), yours.Contains(project.Id), tallies[project.Id], days.Today, statuses.GetValueOrDefault(project.Id)) { CanEdit = worked.Contains(project.TeamId) })).ToList();
    }

    public Task<IReadOnlyList<ProjectSummary>> GetActiveProjectsAsync(CancellationToken cancellationToken) => SummariesAsync(db.Projects.Where(Project.IsActive), cancellationToken);

    public async Task<IReadOnlyList<ProjectSummary>> GetWorkedProjectsAsync(CancellationToken cancellationToken)
    {
        IReadOnlySet<long> teamIds = await access.WorkedAmongAsync(await db.Teams.InUse().Select(team => team.Id).ToListAsync(cancellationToken), cancellationToken);
        return await SummariesAsync(db.Projects.Where(Project.IsActive).Where(project => teamIds.Contains(project.TeamId)), cancellationToken);
    }

    public async Task<long> CreateProjectAsync(NewProjectForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long teamId = form.TeamId!.Value;
        List<long> memberIds = form.MemberIds.Distinct().ToList();
        long id = 0;
        await changes.ChangeTogetherAsync(async () =>
        {
            await access.RequireCreateAsync(teamId, cancellationToken);
            await db.HoldActivePeopleAsync(memberIds, cancellationToken);
            Project project = new() { Name = form.Name.Trim(), Kind = form.Kind, Visibility = form.Visibility, TeamId = teamId, CreatedAt = clock.GetUtcNow(), StatusCadenceSetAt = clock.GetUtcNow(), OwnerId = session.RequirePersonId(), ShiftMode = Project.DefaultShiftModeOf(form.Kind) };
            db.ProjectMembers.AddRange(memberIds.Select(personId => new ProjectMember { Project = project, PersonId = personId }));
            await changes.AddProjectAsync(project, cancellationToken);
            activity.Record(project.Id, new ProjectActivityChange(ProjectActivityKind.Made));
            if (memberIds.Count > 0)
                await notices.ProduceAddedToProjectAsync(project.Id, memberIds, cancellationToken);

            await changes.SaveSoFarAsync(cancellationToken);
            id = project.Id;
        }, cancellationToken);
        return id;
    }

    public async Task RenameAsync(ProjectNameForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await changes.ChangeProjectAsync(form.ProjectId, async () =>
        {
            Project project = await db.Projects.SingleAsync(item => item.Id == form.ProjectId, cancellationToken);
            string name = form.Name.Trim();
            if (project.Name == name)
                return;

            activity.Record(project.Id, new ProjectActivityChange(ProjectActivityKind.Renamed) { FromLabelOrName = project.Name, ToLabelOrName = name });
            project.Name = name;
        }, cancellationToken);
    }

    public Task SetTeamAsync(ProjectTeamForm form, CancellationToken cancellationToken) =>
        changes.ChangeOnTeamAsync(new TeamHold(form.TeamId, [form.ProjectId]), async () =>
        {
            Project from = await access.RequireWorkOnProjectAsync(form.ProjectId, cancellationToken);
            if (from.TeamId == form.TeamId)
                return;

            await access.RequireCreateAsync(form.TeamId, cancellationToken);
            Project project = await db.Projects.SingleAsync(item => item.Id == form.ProjectId, cancellationToken);
            string teamName = await db.Teams.Where(team => team.Id == form.TeamId).Select(team => team.Name).SingleAsync(cancellationToken);
            activity.Record(project.Id, new ProjectActivityChange(ProjectActivityKind.TeamChanged) { FromLabelOrName = from.Team.Name, ToLabelOrName = teamName });
            if (project.OwnerId is { } ownerId && !await owners.MayOwnAsync(ownerId, form.TeamId, cancellationToken))
            {
                activity.Record(project.Id, new ProjectActivityChange(ProjectActivityKind.OwnerChanged) { FromOwnerId = ownerId });
                project.OwnerId = null;
            }

            project.TeamId = form.TeamId;
            foreach (Form ownIntake in await db.Forms.IgnoreQueryFilters().Where(item => item.ProjectId == project.Id && item.IntakeTeamId == form.TeamId).ToListAsync(cancellationToken))
                ownIntake.SendTo(new FormTarget(form.TeamId), form.TeamId);

            await SettleLossesAsync(project, form.Losses, cancellationToken);
            await changes.SaveSoFarAsync(cancellationToken);
            await standing.DropUnreadableAsync(entry => entry.ProjectId == project.Id, cancellationToken);
        }, cancellationToken);

    public async Task<IReadOnlyList<StandingLoss>> GetTeamChangeLossesAsync(long projectId, long teamId, CancellationToken cancellationToken)
    {
        await access.RequireWorkOnProjectAsync(projectId, cancellationToken);
        await access.RequireCreateAsync(teamId, cancellationToken);
        Project moved = await db.Projects.AsNoTracking().SingleAsync(project => project.Id == projectId, cancellationToken);
        moved.TeamId = teamId;
        return await standing.ReadLossesAsync(moved, cancellationToken);
    }

    public Task<ProjectDetail> GetProjectAsync(ProjectQuery query, CancellationToken cancellationToken) => reads.ReadTogetherAsync(() => ReadProjectAsync(query, cancellationToken));

    public async Task<ProjectSettings> GetProjectSettingsAsync(long projectId, CancellationToken cancellationToken)
    {
        Project project = await access.RequireReadAsync(projectId, cancellationToken);
        return ProjectSettings.From(project, new ProjectRights(await access.CanWorkAsync(project.TeamId, cancellationToken), await deletionRights.MayDeleteOwnedByAsync(project.TeamId, cancellationToken)));
    }

    public async Task<long> AddSectionAsync(NewSectionForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        Section? added = null;
        await changes.ChangeProjectAsync(form.ProjectId, async () =>
        {
            int place = await db.Sections.Where(section => section.ProjectId == form.ProjectId).NextPlaceAsync(cancellationToken);
            added = new() { ProjectId = form.ProjectId, Name = form.Name.Trim(), Position = place };
            db.Sections.Add(added);
        }, cancellationToken);
        return added!.Id;
    }

    public async Task RenameSectionAsync(RenameSectionForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await changes.ChangeProjectAsync(form.OwnerId, async () =>
            (await db.SectionsOfProject(form.OwnerId).ReadAsync(cancellationToken)).Require(form.SectionId).Rename(form.Name), cancellationToken);
    }

    public async Task MoveSectionAsync(MoveSectionForm form, CancellationToken cancellationToken) =>
        await changes.ChangeProjectAsync(form.OwnerId, async () =>
        {
            List<Section> sections = await db.SectionsOfProject(form.OwnerId).ReadAsync(cancellationToken);
            sections.Move(sections.Require(form.SectionId), form.Places);
        }, cancellationToken);

    public Task RemoveSectionAsync(RemoveSectionForm form, CancellationToken cancellationToken) =>
        changes.ChangeProjectAsync(form.OwnerId, () => removedSections.RemoveAsync(form, cancellationToken), cancellationToken);

    public Task RestoreSectionAsync(RemoveSectionForm form, CancellationToken cancellationToken) =>
        changes.ChangeProjectAsync(form.OwnerId, () => removedSections.RestoreAsync(form, cancellationToken), cancellationToken);

    public async Task<IReadOnlyList<ProjectMemberSummary>> GetMembersAsync(long projectId, CancellationToken cancellationToken)
    {
        await access.RequireReadAsync(projectId, cancellationToken);
        return await db.ProjectMembers.AsNoTracking()
            .Where(member => member.ProjectId == projectId)
            .OrderBy(member => member.Person.Name)
            .ThenBy(member => member.PersonId)
            .Select(ProjectMemberSummary.FROM_MEMBER)
            .ToListAsync(cancellationToken);
    }

    public async Task AddMemberAsync(ProjectMemberForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long personId = form.PersonId!.Value;
        await changes.ChangeProjectAsync(form.ProjectId, async () =>
        {
            await db.HoldActivePeopleAsync([personId], cancellationToken);
            await AddAsMembersAsync(form.ProjectId, [personId], cancellationToken);
        }, cancellationToken);
    }

    public async Task RemoveMemberAsync(ProjectMemberForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long personId = form.PersonId!.Value;
        await changes.ChangeProjectAsync(form.ProjectId, async () =>
        {
            IQueryable<ProjectMember> removed = db.ProjectMembers.Where(member => member.ProjectId == form.ProjectId && member.PersonId == personId);
            if (!await removed.AnyAsync(cancellationToken))
                return;

            await changes.DeleteInBulkAsync(removed,
                await reach.ProjectAccessAsync(db, form.ProjectId, cancellationToken), cancellationToken);
            await standing.DropUnreadableAsync(entry => entry.ProjectId == form.ProjectId && entry.PersonId == personId, cancellationToken);
        }, cancellationToken);
    }

    public async Task SetOwnerAsync(ProjectOwnerForm form, CancellationToken cancellationToken) =>
        await changes.ChangeProjectAsync(form.ProjectId, async () =>
        {
            Project project = await db.Projects.SingleAsync(item => item.Id == form.ProjectId, cancellationToken);
            if (project.OwnerId == form.PersonId)
                return;

            if (form.PersonId is { } personId)
            {
                await owners.RequireAsync(personId, project.TeamId, cancellationToken);
                await notices.ProduceNamedOwnerAsync(project.Id, personId, cancellationToken);
            }

            activity.Record(project.Id, new ProjectActivityChange(ProjectActivityKind.OwnerChanged) { FromOwnerId = project.OwnerId, ToOwnerId = form.PersonId });
            project.OwnerId = form.PersonId;
        }, cancellationToken);

    public async Task<IReadOnlyList<PersonSummary>> GetOwnerCandidatesAsync(long projectId, CancellationToken cancellationToken)
    {
        Project project = await access.RequireWorkOnProjectAsync(projectId, cancellationToken);
        return await owners.ReadCandidatesAsync(project.TeamId, cancellationToken);
    }

    public async Task SetVisibilityAsync(ProjectVisibilityForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await changes.ChangeProjectAsync(form.ProjectId, async () =>
        {
            Project changed = await db.Projects.AsNoTracking().SingleAsync(project => project.Id == form.ProjectId, cancellationToken);
            ItemVisibility previous = changed.Visibility;
            if (previous == form.Visibility)
                return;

            changed.Visibility = form.Visibility;
            await SettleLossesAsync(changed, form.Losses, cancellationToken);
            activity.Record(form.ProjectId, new ProjectActivityChange(ProjectActivityKind.VisibilityChanged, previous, form.Visibility));
            await changes.UpdateInBulkAsync(
                new BulkUpdate<Project>(db.Projects.Where(project => project.Id == form.ProjectId),
                    setters => setters.SetProperty(project => project.Visibility, form.Visibility),
                    await reach.ProjectAccessAsync(db, form.ProjectId, cancellationToken)), cancellationToken);
            await standing.DropUnreadableAsync(entry => entry.ProjectId == form.ProjectId, cancellationToken);
            if (form.Visibility == ItemVisibility.Public)
                await accessRequests.SettleItemAsync(AccessItem.OfProject(form.ProjectId), cancellationToken);
        }, cancellationToken);
    }

    public Task SetCompletedAsync(ProjectCompletionForm form, CancellationToken cancellationToken) =>
        changes.ChangeProjectAsync(form.ProjectId, async () =>
        {
            Project project = await db.Projects.SingleAsync(item => item.Id == form.ProjectId, cancellationToken);
            if (!form.IsCompleted)
            {
                await completion.ReopenAsync(project, cancellationToken);
                return;
            }

            if (project.Kind != ProjectKind.Delivery)
                throw new RefusedException(Refusal.StatusUpdateNeedsDeliveryProject);

            if (!project.IsCompleted && !await IsLatestUpdateCompleteAsync(project.Id, cancellationToken))
                throw new RefusedException(Refusal.ProjectCompletionNeedsCompleteUpdate);

            completion.Complete(project);
        }, cancellationToken);

    public Task SetArchivedAsync(ProjectArchiveForm form, CancellationToken cancellationToken) =>
        changes.ChangeProjectAsync(form.ProjectId, async () =>
        {
            Project project = await db.Projects.SingleAsync(item => item.Id == form.ProjectId, cancellationToken);
            if (project.IsArchived == form.IsArchived)
                return;

            if (form.IsArchived)
                project.Archive();
            else
                project.Unarchive(clock.GetUtcNow());

            activity.Record(project.Id, new ProjectActivityChange(form.IsArchived ? ProjectActivityKind.Archived : ProjectActivityKind.Unarchived));
        }, cancellationToken);

    public async Task SetShiftModeAsync(ShiftModeForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await changes.ChangeProjectAsync(form.ProjectId, async () =>
        {
            Project project = await db.Projects.SingleAsync(project => project.Id == form.ProjectId, cancellationToken);
            if (project.ShiftMode == form.ShiftMode)
                return;

            activity.Record(form.ProjectId, new ProjectActivityChange(ProjectActivityKind.ShiftModeChanged) { FromShiftMode = project.ShiftMode, ToShiftMode = form.ShiftMode });
            project.ShiftMode = form.ShiftMode;
        }, cancellationToken);
    }

    public async Task SetDatesAsync(ProjectDatesForm form, CancellationToken cancellationToken) =>
        await changes.ChangeProjectAsync(form.ProjectId, async () =>
        {
            Project project = await db.Projects.SingleAsync(item => item.Id == form.ProjectId, cancellationToken);
            project.Kind.RequireDates();
            DateOnly? start = form.Start is { } startUpdate ? startUpdate.Date : project.StartDate;
            DateOnly? targetFinish = form.TargetFinish is { } targetFinishUpdate ? targetFinishUpdate.Date : project.TargetFinish;
            start.RequireNotAfter(targetFinish);
            if (start != project.StartDate)
                activity.Record(project.Id, new ProjectActivityChange(ProjectActivityKind.StartDateMoved) { FromDate = project.StartDate, ToDate = start });

            if (targetFinish != project.TargetFinish)
                activity.Record(project.Id, new ProjectActivityChange(ProjectActivityKind.TargetFinishMoved) { FromDate = project.TargetFinish, ToDate = targetFinish });

            project.Plan(start, targetFinish);
            await pastTargetFinishes.TellIfChangedPastAsync(project, cancellationToken);
        }, cancellationToken);

    public async Task<ProjectReviewRules> GetReviewRulesAsync(long projectId, CancellationToken cancellationToken)
    {
        Project project = await access.RequireReadAsync(projectId, cancellationToken);
        List<Person> required = await db.ProjectRequiredReviewers.AsNoTracking()
            .Where(rule => rule.ProjectId == projectId)
            .Select(rule => rule.Person)
            .ToListAsync(cancellationToken);
        return ProjectReviewRules.From(project.ReviewRules, new ReviewRulesReadout(required, await reviewers.ReadUnableAsync(project.TeamId, required, cancellationToken), await access.CanLeadAsync(project.TeamId, cancellationToken)));
    }

    public async Task<IReadOnlyList<PersonSummary>> GetReviewerCandidatesAsync(long projectId, CancellationToken cancellationToken)
    {
        Project project = await access.RequireReadAsync(projectId, cancellationToken);
        return await access.CanLeadAsync(project.TeamId, cancellationToken) ? await reviewers.ReadEligibleAsync(project.TeamId, cancellationToken) : [];
    }

    public async Task SetReviewRulesAsync(ReviewRulesForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        List<long> wanted = form.RequiredReviewerIds.Distinct().ToList();
        await changes.ChangeProjectAsReaderAsync(form.ProjectId, async project =>
        {
            if (!await access.CanLeadAsync(project.TeamId, cancellationToken))
                throw new RefusedException(Refusal.ReviewRulesNotAllowed);

            await db.Entry(project).Collection(item => item.RequiredReviewers).LoadAsync(cancellationToken);
            List<long> added = wanted.Where(id => project.RequiredReviewers.All(rule => rule.PersonId != id)).ToList();
            await reviewers.RequireAbleAsync(new AskedPeople(added, [project.TeamId], Refusal.GuestCannotReview), cancellationToken);

            bool isChanged = project.ReviewRules != form.ToRules() || project.RequiredReviewers.Any(rule => !wanted.Contains(rule.PersonId)) || added.Count > 0;
            if (isChanged)
                activity.Record(project.Id, new ProjectActivityChange(ProjectActivityKind.ReviewRulesChanged));

            project.ReviewBy(form.ToRules());
            project.RequiredReviewers.RemoveAll(rule => !wanted.Contains(rule.PersonId));
            project.RequiredReviewers.AddRange(added.Select(id => new ProjectRequiredReviewer { PersonId = id }));
        }, cancellationToken);
    }

    public Task ExpandSubtasksAsync(ExpandSubtasksForm form, CancellationToken cancellationToken) =>
        changes.ChangeProjectAsync(form.ProjectId, async () =>
        {
            IQueryable<TaskHome> home = db.TaskHomes.Where(item => item.ProjectId == form.ProjectId && item.TaskId == form.TaskId);
            if (await home.Select(item => (bool?)item.IsExpanded).SingleOrDefaultAsync(cancellationToken) is not { } isExpanded)
                throw new RefusedException(Refusal.UnknownTask);

            if (isExpanded == form.IsExpanded)
                return;

            await changes.UpdateInBulkAsync(
                new BulkUpdate<TaskHome>(home, setters => setters.SetProperty(item => item.IsExpanded, form.IsExpanded), [new LiveItem(LiveItemKind.Project, form.ProjectId)]), cancellationToken);
        }, cancellationToken);

    public async Task FoldSectionAsync(FoldSectionForm form, CancellationToken cancellationToken)
    {
        await access.RequireReadAsync(form.ProjectId, cancellationToken);
        if (!await db.Sections.AnyAsync(section => section.Id == form.SectionId && section.ProjectId == form.ProjectId, cancellationToken))
            throw new RefusedException(Refusal.UnknownSection);

        int changed = form.IsFolded
            ? await db.Database.ExecuteSqlAsync($"INSERT INTO section_folds (person_id, section_id) SELECT {session.RequirePersonId()}, id FROM sections WHERE id = {form.SectionId} FOR KEY SHARE ON CONFLICT DO NOTHING", cancellationToken)
            : await FoldedByCallerIn(form.ProjectId).Where(fold => fold.SectionId == form.SectionId).ExecuteDeleteAsync(cancellationToken);
        if (changed > 0)
            reach.Record(db, [new LiveItem(LiveItemKind.Project, form.ProjectId)]);
    }

    /// <summary>
    ///     Within the open change that leaves <paramref name="changed" /> as given, makes those who would lose their Project role or required review Project members when
    ///     <paramref name="answer" /> says so; refuses with an <see cref="UnconfirmedStandingLossException" /> when it does not list them all.
    /// </summary>
    private async Task SettleLossesAsync(Project changed, StandingLossAnswer? answer, CancellationToken cancellationToken)
    {
        IReadOnlyList<StandingLoss> losses = await standing.HoldLossesAsync(changed, cancellationToken);
        if (losses.Any(loss => answer?.ListedPersonIds.Contains(loss.Person.Id) != true))
            throw new UnconfirmedStandingLossException(losses);

        if (losses.Count == 0 || answer is not { ShouldAddAsMembers: true })
            return;

        await AddAsMembersAsync(changed.Id, losses.Select(loss => loss.Person.Id).ToList(), cancellationToken);
        await changes.SaveSoFarAsync(cancellationToken);
    }

    /// <summary>Makes each person who is not one yet a Project member, and tells them.</summary>
    private async Task AddAsMembersAsync(long projectId, IReadOnlyList<long> personIds, CancellationToken cancellationToken)
    {
        List<long> added = [];
        foreach (long personId in personIds)
        {
            if (await members.AddToProjectAsync(projectId, personId, cancellationToken))
                added.Add(personId);
        }

        if (added.Count > 0)
            await notices.ProduceAddedToProjectAsync(projectId, added, cancellationToken);
    }

    private async Task<ProjectDetail> ReadProjectAsync(ProjectQuery query, CancellationToken cancellationToken)
    {
        Project project = await access.RequireReadAsync(query.ProjectId, cancellationToken);
        RefusalRules.Enforce(query);
        if (query.IsHeaderOnly)
            return await HeaderOfAsync(project, query, cancellationToken);

        ReadScope readScope = await visibility.GetScopeAsync(cancellationToken);
        ProjectListHomes listed = await listHomes.ReadAsync(new ProjectListRequest(project, query, readScope), cancellationToken);
        TaskFilter filter = listed.Filter;
        int windowDays = listed.WindowDays;
        IQueryable<TaskHome> homes = listed.Homes;

        WorkingCalendar days = await calendar.ReadCalendarAsync(clock, cancellationToken);
        DateOnly today = days.Today;
        TaskRowsReader reader = new(readScope, today);
        TaskSortOrder order = await OrderOfAsync(query, cancellationToken);
        ProjectListSource source = new(project, homes, order, today) { ShouldReadProgress = query.Layout != ViewLayout.Calendar };
        bool isSameForAll = project.Kind == ProjectKind.Delivery && query.Where is null && listed.Applied is (TaskFilter.All or TaskFilter.Incomplete);
        bool isOpenOnly = listed.Applied == TaskFilter.Incomplete;
        ProjectListRows list = isSameForAll
            ? await sharedLists.ReadAsync(new ProjectListKey(project.Id, isOpenOnly, source.Order, today) { ShouldReadProgress = source.ShouldReadProgress }, project, cancellationToken)
            : await lists.ReadAsync(source, cancellationToken);
        List<SectionView> views = await taskRows.LikeAsync(list.Rows, list.Sections, cancellationToken);
        List<FieldColumn> fields = [];
        GroupField? groupField = null;
        if (query.Layout is ViewLayout.List or ViewLayout.Board)
        {
            fields = await db.FieldsListedBy([project.Id]).OrderBy(field => field.Position).ThenBy(field => field.Id).Select(FieldColumn.FROM_FIELD).ToListAsync(cancellationToken);
            groupField = query.GroupFieldId is { } groupFieldId ? await ReadGroupFieldAsync(project.Id, groupFieldId, cancellationToken) : null;
            IEnumerable<long> shownFieldIds = groupField is null ? query.FieldIds : query.FieldIds.Append(groupField.Id);
            views = await rowFacets.AddToAsync(views, fields.Select(field => field.Id).Intersect(shownFieldIds).ToList(), cancellationToken);
            if (query.Layout == ViewLayout.Board)
            {
                IReadOnlySet<long> owedIds = await moves.FindAsync(views.SelectMany(section => section.Tasks), cancellationToken);
                views = views.Select(section => section.Holding(section.Tasks.Select(task => task.MarkedAmong(owedIds)).ToList())).ToList();
            }
        }

        bool canWork = await access.CanWorkAsync(project.TeamId, cancellationToken);
        List<TaskRow> listedRows = views.SelectMany(section => section.Tasks).ToList();
        SubtasksRequest expanding = new(project.Id, homes, isOpenOnly, reader)
        {
            ListedIds = listedRows.Select(task => task.Id).ToHashSet(),
            OwnExpandedIds = canWork ? [] : query.ExpandedTaskIds,
            OwnFoldedIds = canWork ? [] : query.FoldedTaskIds,
        };
        IReadOnlyList<ParentTask> parents = query.ShouldReadSubtasks ? await subtasks.ReadAsync(expanding, cancellationToken) : [];
        List<TaskRow> expanded = parents.Where(parent => parent.IsExpanded).SelectMany(parent => parent.Subtasks).ToList();
        DependencyLinesRequest lines = new(project.Id, [.. listedRows, .. expanded], isOpenOnly, reader);
        ProjectDependencies dependencies = query.ShouldReadDependencies ? await dependencyLines.ReadAsync(lines, cancellationToken) : ProjectDependencies.None;
        IQueryable<TaskItem> shown = db.Tasks.Where(task => homes.Any(home => home.TaskId == task.Id));
        if (query.ShouldReadSubtasks)
            shown = shown.Union(subtasks.ExpandedOf(expanding));

        return ProjectDetail.From(project, new ProjectViewFacts(canWork, await IsPinnedAsync(project.Id, cancellationToken), query, filter, windowDays, views, dependencies, today,
            await StatusOfAsync(project.Id, days, cancellationToken))
        {
            OwnWindowDays = listed.OwnWindowDays,
            CanAddOwn = canWork && query.Layout == ViewLayout.Calendar && await hands.MayAssignSelfAsync(project.TeamId, cancellationToken),
            DateRights = query.ShouldReadDateRights ? await taskAccess.ReadDateRightsAsync(shown, project.Id, cancellationToken) : [],
            Parents = parents,
            ParentNames = query.ShouldReadParentNames ? await subtasks.ReadParentNamesAsync(homes, readScope, cancellationToken) : new Dictionary<long, string>(),
            Progress = list.Progress.Sections,
            Totals = list.Progress.Totals,
            Sort = order.Sort,
            Fields = fields,
            GroupField = groupField,
            FoldedSectionIds = query.Layout == ViewLayout.List ? await FoldedByCallerIn(project.Id).Select(fold => fold.SectionId).ToListAsync(cancellationToken) : [],
        });
    }

    /// <summary>How <paramref name="query" /> orders the tasks: in the section order when it names a field the project does not list.</summary>
    private async Task<TaskSortOrder> OrderOfAsync(ProjectQuery query, CancellationToken cancellationToken)
    {
        if (query.Sort != TaskSort.Field)
            return new TaskSortOrder(query.Sort, query.IsSortDescending);

        SortField? field = await db.FieldsListedBy([query.ProjectId]).Where(field => field.Id == query.SortFieldId).Select(field => (SortField?)new SortField(field.Id, field.Kind)).SingleOrDefaultAsync(cancellationToken);
        return field is null ? new TaskSortOrder(TaskSort.Position, false) : new TaskSortOrder(TaskSort.Field, query.IsSortDescending) { Field = field };
    }

    /// <summary>The field to group by with <paramref name="fieldId" /> of the project with <paramref name="projectId" />, with its options; null when the project lists no such field.</summary>
    private async Task<GroupField?> ReadGroupFieldAsync(long projectId, long fieldId, CancellationToken cancellationToken) =>
        await db.GroupFieldsListedBy(projectId).AsNoTracking().Include(field => field.Options).SingleOrDefaultAsync(field => field.Id == fieldId, cancellationToken) is { } found ? GroupField.From(found) : null;

    private IQueryable<SectionFold> FoldedByCallerIn(long projectId)
    {
        long callerId = session.RequirePersonId();
        return db.SectionFolds.Where(fold => fold.PersonId == callerId && fold.Section.ProjectId == projectId);
    }

    /// <summary>The ids of the projects the caller owns, shares, works in the team of or has an open task in.</summary>
    private async Task<HashSet<long>> CallersProjectIdsAsync(CancellationToken cancellationToken)
    {
        long callerId = session.RequirePersonId();
        return await db.Projects
            .Where(project => project.OwnerId == callerId
                              || db.ProjectMembers.Any(member => member.ProjectId == project.Id && member.PersonId == callerId)
                              || db.TeamMemberships.Any(membership => membership.TeamId == project.TeamId && membership.PersonId == callerId)
                              || db.TaskHomes.Any(home => home.ProjectId == project.Id && home.Task.AssigneeId == callerId && home.Task.ClosedAt == null))
            .Select(project => project.Id)
            .ToHashSetAsync(cancellationToken);
    }

    private async Task<IReadOnlyList<ProjectSummary>> SummariesAsync(IQueryable<Project> projects, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        List<Project> readable = await projects.AsNoTracking().Include(project => project.Team).Where(scope.Projects).OrderBy(project => project.Name).ThenBy(project => project.Id).ToListAsync(cancellationToken);
        HashSet<long> pinned = await db.PinnedProjectIdsAsync(scope, cancellationToken);
        WorkingCalendar days = await calendar.ReadCalendarAsync(clock, cancellationToken);
        IReadOnlyDictionary<long, ProjectStatusReadout> statuses = await owings.ReadStatusesAsync(readable.Select(project => project.Id).ToList(), days, cancellationToken);
        return readable.Select(project => ProjectSummary.From(project, new ProjectListing(pinned.Contains(project.Id), days.Today, statuses.GetValueOrDefault(project.Id)))).ToList();
    }

    private async Task<bool> IsLatestUpdateCompleteAsync(long projectId, CancellationToken cancellationToken) =>
        await db.StatusUpdates.Where(update => update.ProjectId == projectId).NewestFirst()
            .Select(update => (StatusUpdateValue?)update.Value).FirstOrDefaultAsync(cancellationToken) == StatusUpdateValue.Complete;

    private async Task<ProjectStatusReadout> StatusOfAsync(long projectId, WorkingCalendar days, CancellationToken cancellationToken) =>
        (await owings.ReadStatusesAsync([projectId], days, cancellationToken)).GetValueOrDefault(projectId);

    private async Task<ProjectDetail> HeaderOfAsync(Project project, ProjectQuery query, CancellationToken cancellationToken)
    {
        WorkingCalendar days = await calendar.ReadCalendarAsync(clock, cancellationToken);
        return ProjectDetail.From(project, new ProjectViewFacts(await access.CanWorkAsync(project.TeamId, cancellationToken), await IsPinnedAsync(project.Id, cancellationToken), query,
            query.Filter ?? Project.DefaultFilterOf(project.Kind, query.Layout), query.WindowDays ?? Organisation.DEFAULT_BACKLOG_COMPLETION_WINDOW_DAYS, [], ProjectDependencies.None, days.Today,
            await StatusOfAsync(project.Id, days, cancellationToken)));
    }

    private Task<bool> IsPinnedAsync(long projectId, CancellationToken cancellationToken) =>
        db.Pins.AnyAsync(pin => pin.PersonId == session.RequirePersonId() && pin.ProjectId == projectId, cancellationToken);
}
