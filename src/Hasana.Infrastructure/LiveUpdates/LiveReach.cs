using Hasana.Application.LiveUpdates;
using Hasana.Domain.AccessRequests;
using Hasana.Domain.Attachments;
using Hasana.Domain.Drafts;
using Hasana.Domain.Import;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.SavedSearches;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Tasks;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.Extensions.Logging;
using Hasana.Domain.Visibility;

namespace Hasana.Infrastructure.LiveUpdates;

internal sealed class LiveReach(IChangePublisher publisher, ILogger<LiveReach> logger) : ILiveReach
{
    private static readonly TimeSpan PUBLISH_TIMEOUT = TimeSpan.FromSeconds(5);

    private readonly List<LiveItem> _uncommitted = new();

    public IReadOnlyList<PendingChange> CaptureSave(HasanaDbContext db) =>
        db.ChangeTracker.Entries()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Select(ToPendingChange)
            .ToArray();

    public async Task<IReadOnlyList<LiveItem>> ResolveSaveAsync(HasanaDbContext db, IReadOnlyList<PendingChange> changes, CancellationToken cancellationToken)
    {
        if (changes.Count == 0)
            return [];

        SaveReach reach = new();
        foreach (PendingChange change in changes)
            CollectChange(change, reach);

        if (reach.ReviewerDeliverableIds.Count > 0)
        {
            long[] deliverableIds = reach.ReviewerDeliverableIds.Distinct().ToArray();
            List<long> reviewerTaskIds = await db.Deliverables.AsNoTracking()
                .Where(deliverable => deliverableIds.Contains(deliverable.Id))
                .Select(deliverable => deliverable.Review.TaskId)
                .Distinct()
                .ToListAsync(cancellationToken);
            foreach (long taskId in reviewerTaskIds)
            {
                reach.Items.Add(new LiveItem(LiveItemKind.Task, taskId));
                reach.DescendantRoots.Add(taskId);
            }
        }

        long[] rootTaskIds = reach.DescendantRoots.Distinct().ToArray();
        List<long> descendantIds = rootTaskIds.Length == 0 ? [] : await db.TaskAncestors.AsNoTracking()
            .Where(above => rootTaskIds.Contains(above.AncestorId))
            .Select(above => above.TaskId)
            .Distinct()
            .ToListAsync(cancellationToken);
        reach.Items.UnionWith(descendantIds.Select(id => new LiveItem(LiveItemKind.Task, id)));
        reach.ResightedTaskIds.UnionWith([.. rootTaskIds, .. descendantIds]);
        await AddLinkedTasksAsync(db, reach, cancellationToken);
        reach.Items.UnionWith(await ProjectsListingAsync(db, reach.TaskIds, cancellationToken));
        reach.Items.UnionWith(await ReachOfListingsAsync(db, new ListingReach(reach.ListedProjectIds, reach.ListingPortfolioIds, reach.ShownPortfolioIds), cancellationToken));
        if (reach.TeamIds.Count > 0)
            reach.Items.UnionWith(await ReachOfTeamsAsync(db, reach.TeamIds.Distinct().ToArray(), cancellationToken));

        await AddMyWorkAsync(db, reach, cancellationToken);
        await AddWorkloadsAsync(db, reach, cancellationToken);
        await AddPortfolioWorkloadsAsync(db, reach, cancellationToken);
        return reach.Items.ToList();
    }

    public async Task<IReadOnlyList<LiveItem>> ProjectsListingAsync(HasanaDbContext db, IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken)
    {
        if (taskIds.Count == 0)
            return [];

        long[] distinctTaskIds = taskIds.Distinct().ToArray();
        List<long> ancestorIds = await db.TaskAncestors.AsNoTracking()
            .Where(above => distinctTaskIds.Contains(above.TaskId))
            .Select(above => above.AncestorId)
            .Distinct()
            .ToListAsync(cancellationToken);
        long[] allTaskIds = distinctTaskIds.Concat(ancestorIds).Distinct().ToArray();
        List<long> projectIds = await db.TaskHomes.AsNoTracking().IgnoreQueryFilters()
            .Where(home => allTaskIds.Contains(home.TaskId))
            .Select(home => home.ProjectId)
            .Distinct()
            .ToListAsync(cancellationToken);
        return projectIds.Select(id => new LiveItem(LiveItemKind.Project, id)).ToList();
    }

    public async Task<IReadOnlyList<LiveItem>> ReachOfTasksAsync(HasanaDbContext db, TaskReach tasks, CancellationToken cancellationToken)
    {
        List<long> projectIds = await db.TaskHomes.IgnoreQueryFilters().Where(home => tasks.TaskIds.Contains(home.TaskId)).Select(home => home.ProjectId).Distinct().ToListAsync(cancellationToken);
        List<long> teamIds = await db.Tasks.IgnoreQueryFilters().Where(task => tasks.TaskIds.Contains(task.Id) && task.AssigneeTeamId != null).Select(task => task.AssigneeTeamId!.Value).Distinct().ToListAsync(cancellationToken);
        LiveItem[] reached =
        [
            new LiveItem(LiveItemKind.Project, tasks.ProjectId),
            .. projectIds.Select(id => new LiveItem(LiveItemKind.Project, id)),
            .. tasks.TaskIds.Select(id => new LiveItem(LiveItemKind.Task, id)),
        ];
        return
        [
            LiveItem.ProjectList,
            .. await WorkloadsAboveAsync(db, teamIds, cancellationToken),
            .. reached,
            .. teamIds.Select(id => new LiveItem(LiveItemKind.Intake, id)),
            .. await ReachOfPeopleAsync(db, reached, cancellationToken),
        ];
    }

    public async Task<IReadOnlyList<LiveItem>> ProjectAccessAsync(HasanaDbContext db, long projectId, CancellationToken cancellationToken) =>
        [LiveItem.ProjectList, new LiveItem(LiveItemKind.Project, projectId), .. await ReachOfListingsAsync(db, new ListingReach([projectId], [], []), cancellationToken)];

    public IReadOnlyList<LiveItem> HandOver(HandOver handOver) =>
        [
            new LiveItem(LiveItemKind.Project, handOver.FromProjectId),
            new LiveItem(LiveItemKind.Project, handOver.ToProjectId),
            .. handOver.TaskIds.Select(id => new LiveItem(LiveItemKind.Task, id)),
        ];

    public async Task RecordTeamAsync(HasanaDbContext db, long teamId, CancellationToken cancellationToken)
    {
        IReadOnlyList<LiveItem> teams = await ReachOfTeamsAsync(db, [teamId], cancellationToken);
        PortfolioWorkloadReach portfolios = new(ProjectIdsOf(teams), PortfolioIdsOf(teams), [], [teamId], [], IsEvery: false);
        Record(db, [.. teams, .. await WorkloadsAboveAsync(db, [teamId], cancellationToken), .. await PortfolioWorkloadsAsync(db, portfolios, cancellationToken)]);
    }

    public async Task RecordCapacityAsync(HasanaDbContext db, long? personId, CancellationToken cancellationToken)
    {
        IQueryable<TeamMembership> memberships = db.TeamMemberships.AsNoTracking();
        if (personId is { } id)
            memberships = memberships.Where(membership => membership.PersonId == id);

        long[] teamIds = await memberships.Select(membership => membership.TeamId).Distinct().ToArrayAsync(cancellationToken);
        PortfolioWorkloadReach portfolios = new([], [], personId is { } holderId ? [holderId] : [], [], [], IsEvery: personId is null);
        Record(db, [.. await WorkloadsAboveAsync(db, teamIds, cancellationToken), .. await PortfolioWorkloadsAsync(db, portfolios, cancellationToken)]);
    }

    public void Record(HasanaDbContext db, IEnumerable<LiveItem> items)
    {
        if (db.Database.CurrentTransaction is null)
            Publish(items.Distinct().ToList());
        else
            _uncommitted.AddRange(items);
    }

    public void Clear() => _uncommitted.Clear();

    public void PublishCommitted()
    {
        List<LiveItem> items = _uncommitted.Distinct().ToList();
        _uncommitted.Clear();
        Publish(items);
    }

    /// <summary>
    ///     Adds the tasks that wait on one the save changed, or whose readers or homes it changed, and the tasks that one it closed or reopened waits on. Runs
    ///     after the tasks below those were read.
    /// </summary>
    private static async Task AddLinkedTasksAsync(HasanaDbContext db, SaveReach reach, CancellationToken cancellationToken)
    {
        long[] blockingIds = reach.TaskIds.Union(reach.ResightedTaskIds).ToArray();
        if (blockingIds.Length == 0)
            return;

        long[] closedIds = reach.ClosedAtChangedTaskIds.ToArray();
        IQueryable<Dependency> links = db.Dependencies.AsNoTracking().IgnoreQueryFilters();
        List<long> linkedIds = await links.Where(link => blockingIds.Contains(link.BlockingTaskId)).Select(link => link.BlockedTaskId)
            .Concat(links.Where(link => closedIds.Contains(link.BlockedTaskId)).Select(link => link.BlockingTaskId))
            .Distinct()
            .ToListAsync(cancellationToken);
        reach.Items.UnionWith(linkedIds.Select(id => new LiveItem(LiveItemKind.Task, id)));
        reach.TaskIds.AddRange(linkedIds);
    }

    /// <summary>The Workloads of <paramref name="teamIds" /> and of every team above one of them, which show their members.</summary>
    private static async Task<IReadOnlyList<LiveItem>> WorkloadsAboveAsync(HasanaDbContext db, IReadOnlyCollection<long> teamIds, CancellationToken cancellationToken) =>
        (await db.ReadSelfAndAboveAsync(teamIds, cancellationToken)).Select(id => new LiveItem(LiveItemKind.Workload, id)).ToList();

    /// <summary>
    ///     Adds the Workloads that count a changed task, by its assignee now or before, or show a changed team or the Intake of a team a changed task is
    ///     or was in, and every one when a Number field changed, as adding, renaming, listing or removing one changes what a Workload in its name sums on
    ///     any project. Runs after <see cref="AddMyWorkAsync" />, which reads the assignees and the teams of the deactivated.
    /// </summary>
    private static async Task AddWorkloadsAsync(HasanaDbContext db, SaveReach reach, CancellationToken cancellationToken)
    {
        long[] memberIds = reach.FormerAssigneeIds.Union(reach.AssigneeIds).ToArray();
        HashSet<long> teamIds = [.. reach.ReseatedTeamIds, .. reach.Items.Where(item => item.Kind == LiveItemKind.Intake).Select(item => item.Id)];
        if (reach.IsEveryWorkloadReached)
            teamIds.UnionWith(await db.Teams.AsNoTracking().Select(team => team.Id).ToListAsync(cancellationToken));

        if (memberIds.Length > 0)
        {
            teamIds.UnionWith(await db.TeamMemberships.AsNoTracking().Where(membership => memberIds.Contains(membership.PersonId))
                .Select(membership => membership.TeamId).ToListAsync(cancellationToken));
        }

        reach.Items.UnionWith(await WorkloadsAboveAsync(db, teamIds, cancellationToken));
    }

    /// <summary>
    ///     Adds the Workloads of the portfolios that list, at any depth, a project or portfolio the save reached, or a project listing an open, dated task
    ///     of a changed task's assignee now or before or of a person deactivated or reactivated; every one when a Number field changed.
    /// </summary>
    private static async Task AddPortfolioWorkloadsAsync(HasanaDbContext db, SaveReach reach, CancellationToken cancellationToken)
    {
        long[] personIds = reach.FormerAssigneeIds.Union(reach.AssigneeIds).ToArray();
        PortfolioWorkloadReach portfolios = new(ProjectIdsOf(reach.Items), PortfolioIdsOf(reach.Items), personIds, [.. reach.ReseatedTeamIds], [.. reach.DeactivationIds],
            reach.IsEveryWorkloadReached);
        reach.Items.UnionWith(await PortfolioWorkloadsAsync(db, portfolios, cancellationToken));
    }

    /// <summary>
    ///     The Workloads of the portfolios that list, at any depth, a project or portfolio of <paramref name="reached" /> or a project listing a task it holds:
    ///     an open, dated one of an active person among its people or assigned in one of its teams, or of a person among those deactivated or reactivated;
    ///     every portfolio's when it reaches every one.
    /// </summary>
    private static async Task<IReadOnlyList<LiveItem>> PortfolioWorkloadsAsync(HasanaDbContext db, PortfolioWorkloadReach reached, CancellationToken cancellationToken)
    {
        IQueryable<Portfolio> all = db.Portfolios.AsNoTracking();
        if (!await all.AnyAsync(cancellationToken))
            return [];

        if (reached.IsEvery)
            return (await all.Select(portfolio => portfolio.Id).ToListAsync(cancellationToken)).Select(id => new LiveItem(LiveItemKind.PortfolioWorkload, id)).ToList();

        IReadOnlyCollection<long> personIds = reached.PersonIds;
        IReadOnlyCollection<long> teamIds = reached.TeamIds;
        IReadOnlyCollection<long> deactivationIds = reached.DeactivationIds;
        List<long> listingIds = [];
        if (personIds.Count > 0 || teamIds.Count > 0 || deactivationIds.Count > 0)
        {
            IQueryable<TaskItem> tasks = db.Tasks.IgnoreQueryFilters();
            IQueryable<TaskItem> held = tasks.WhereHeld().Where(task => personIds.Contains(task.AssigneeId!.Value) || teamIds.Contains(task.AssigneeTeamId!.Value))
                .Concat(tasks.WhereAssignedAndDated().Where(task => deactivationIds.Contains(task.AssigneeId!.Value)));
            IQueryable<long> heldProjectIds = db.TaskListings(held).Select(listing => listing.ProjectId);
            listingIds = await db.PortfolioItems.AsNoTracking().IgnoreQueryFilters()
                .Where(item => item.ProjectId != null && heldProjectIds.Contains(item.ProjectId.Value)).Select(item => item.PortfolioId).Distinct().ToListAsync(cancellationToken);
        }

        long[] projectIds = reached.ProjectIds.ToArray();
        long[] portfolioIds = [.. reached.PortfolioIds, .. listingIds];
        if (projectIds.Length == 0 && portfolioIds.Length == 0)
            return [];

        return (await PortfoliosListingAsync(db, new ListedIn(projectIds, portfolioIds), cancellationToken)).Select(id => new LiveItem(LiveItemKind.PortfolioWorkload, id)).ToList();
    }

    /// <summary>The ids of the projects among <paramref name="items" />.</summary>
    private static long[] ProjectIdsOf(IEnumerable<LiveItem> items) => items.Where(item => item.Kind == LiveItemKind.Project).Select(item => item.Id).ToArray();

    /// <summary>The ids of the portfolios among <paramref name="items" />.</summary>
    private static long[] PortfolioIdsOf(IEnumerable<LiveItem> items) => items.Where(item => item.Kind == LiveItemKind.Portfolio).Select(item => item.Id).ToArray();

    /// <summary>The My Tasks and Workloads that show the tasks among <paramref name="reached" />, deleted or not, listed in the projects among them.</summary>
    private static async Task<IEnumerable<LiveItem>> ReachOfPeopleAsync(HasanaDbContext db, IEnumerable<LiveItem> reached, CancellationToken cancellationToken)
    {
        SaveReach reach = new();
        reach.Items.UnionWith(reached);
        await AddMyWorkAsync(db, reach, cancellationToken);
        await AddWorkloadsAsync(db, reach, cancellationToken);
        await AddPortfolioWorkloadsAsync(db, reach, cancellationToken);
        return reach.Items.Where(item => item.Kind is LiveItemKind.MyWork or LiveItemKind.Workload or LiveItemKind.PortfolioWorkload);
    }

    /// <summary>
    ///     Adds the My Tasks of everyone the changed tasks show on: their assignees, their reviewers and deciders, and those asked to
    ///     route them, beside whoever the save itself took one of those places from.
    /// </summary>
    private static async Task AddMyWorkAsync(HasanaDbContext db, SaveReach reach, CancellationToken cancellationToken)
    {
        long[] taskIds = reach.Items.Where(item => item.Kind == LiveItemKind.Task).Select(item => item.Id).ToArray();
        if (taskIds.Length > 0)
        {
            reach.AssigneeIds.UnionWith(await db.Tasks.AsNoTracking().IgnoreQueryFilters().Where(task => taskIds.Contains(task.Id) && task.AssigneeId != null)
                .Select(task => task.AssigneeId!.Value).ToListAsync(cancellationToken));
            reach.PersonIds.UnionWith(reach.AssigneeIds);
            reach.PersonIds.UnionWith(await db.Deliverables.AsNoTracking().IgnoreQueryFilters().Where(deliverable => taskIds.Contains(deliverable.Review.TaskId))
                .SelectMany(deliverable => deliverable.Reviewers.Select(reviewer => reviewer.PersonId)).ToListAsync(cancellationToken));
            List<AnswerSeat> rounds = await db.DecisionRequests.AsNoTracking().IgnoreQueryFilters().Where(request => taskIds.Contains(request.TaskId))
                .SelectMany(request => request.Rounds.Select(round => new AnswerSeat(round.DeciderId, round.TeamId))).ToListAsync(cancellationToken);
            reach.PersonIds.UnionWith(rounds.Select(round => round.DeciderId).OfType<long>());
            reach.RoutingTeamIds.UnionWith(rounds.Select(round => round.TeamId).OfType<long>());
            reach.RoutingTeamIds.UnionWith(await db.Deliverables.AsNoTracking().IgnoreQueryFilters().Where(deliverable => taskIds.Contains(deliverable.Review.TaskId) && deliverable.TeamId != null)
                .Select(deliverable => deliverable.TeamId!.Value).ToListAsync(cancellationToken));
        }

        await AddReseatedTeamsAsync(db, reach, cancellationToken);
        Dictionary<long, long[]> routers = await db.ReadRoutersAsync(reach.RoutingTeamIds, exceptPersonId: null, cancellationToken);
        reach.PersonIds.UnionWith(routers.Values.SelectMany(people => people));
        reach.Items.UnionWith(reach.PersonIds.Select(personId => new LiveItem(LiveItemKind.MyWork, personId)));
    }

    /// <summary>Adds, as routing teams, those whose seats this save changed and the teams above them, whose leads may gain or lose the routing.</summary>
    private static async Task AddReseatedTeamsAsync(HasanaDbContext db, SaveReach reach, CancellationToken cancellationToken)
    {
        if (reach.DeactivationIds.Count > 0)
        {
            reach.ReseatedTeamIds.UnionWith(await db.TeamMemberships.AsNoTracking().Where(membership => reach.DeactivationIds.Contains(membership.PersonId))
                .Select(membership => membership.TeamId).ToListAsync(cancellationToken));
        }

        if (reach.ReseatedTeamIds.Count == 0)
            return;

        reach.RoutingTeamIds.UnionWith(await db.ReadSelfAndAboveAsync(reach.ReseatedTeamIds, cancellationToken));
    }

    private static PendingChange ToPendingChange(EntityEntry entry)
    {
        if (entry is { Entity: DecisionRound, State: EntityState.Modified })
            return new PendingChange(entry.Entity, entry.State, OriginalTeamOf(entry), OriginalPersonId: entry.Property(nameof(DecisionRound.DeciderId)).OriginalValue as long?);

        if (entry is { Entity: Person, State: EntityState.Modified })
            return new PendingChange(entry.Entity, entry.State, IsDeactivationChanged: IsPropertyChanged(entry, nameof(Person.DeactivatedAt)));

        if (entry is not { Entity: TaskItem, State: EntityState.Modified })
            return new PendingChange(entry.Entity, entry.State, OriginalTeamOf(entry));

        long? originalAssigneeTeamId = entry.Property(nameof(TaskItem.AssigneeTeamId)).OriginalValue as long?;
        bool isVisibilityChanged = IsPropertyChanged(entry, nameof(TaskItem.AssigneeId))
                                   || IsPropertyChanged(entry, nameof(TaskItem.AssigneeTeamId))
                                   || IsPropertyChanged(entry, nameof(TaskItem.RequesterId));
        return new PendingChange(entry.Entity, entry.State, originalAssigneeTeamId, isVisibilityChanged, entry.Property(nameof(TaskItem.AssigneeId)).OriginalValue as long?,
            IsClosedAtChanged: IsPropertyChanged(entry, nameof(TaskItem.ClosedAt)));
    }

    /// <summary>The team a deliverable or decision round asked to route, or a team sat under, until this save; null for any other row.</summary>
    private static long? OriginalTeamOf(EntityEntry entry) =>
        entry.State != EntityState.Modified ? null
        : entry.Entity is Deliverable or DecisionRound ? entry.Property(nameof(Deliverable.TeamId)).OriginalValue as long?
        : entry.Entity is Team ? entry.Property(nameof(Team.ParentId)).OriginalValue as long?
        : null;

    private static bool IsPropertyChanged(EntityEntry entry, string propertyName)
    {
        PropertyEntry property = entry.Property(propertyName);
        return !Equals(property.OriginalValue, property.CurrentValue);
    }

    private static void CollectChange(PendingChange change, SaveReach reach)
    {
        if (change.Entity is Deliverable or DecisionRound && change.OriginalTeamId is { } routingTeamId)
            reach.RoutingTeamIds.Add(routingTeamId);

        if (change.Entity is DecisionRound && change.OriginalPersonId is { } oldDeciderId)
            reach.PersonIds.Add(oldDeciderId);

        switch (change.Entity)
        {
            case AsanaImport or AsanaProject or ImportLoad:
                reach.Items.Add(LiveItem.Import);
                break;
            case ProjectMapping or AsanaPortfolio or AsanaUser:
                reach.Items.Add(LiveItem.ImportMapping);
                break;
            case Project project:
                reach.Items.Add(LiveItem.ProjectList);
                reach.Items.Add(new LiveItem(LiveItemKind.Project, project.Id));
                reach.ListedProjectIds.Add(project.Id);
                break;
            case ProjectMember member:
                reach.Items.Add(LiveItem.ProjectList);
                reach.Items.Add(new LiveItem(LiveItemKind.Project, member.ProjectId));
                reach.ListedProjectIds.Add(member.ProjectId);
                break;
            case Portfolio portfolio:
                reach.Items.Add(LiveItem.PortfolioList);
                reach.Items.Add(new LiveItem(LiveItemKind.Portfolio, portfolio.Id));
                reach.ListingPortfolioIds.Add(portfolio.Id);
                break;
            case PortfolioMember member:
                reach.Items.Add(LiveItem.PortfolioList);
                reach.Items.Add(new LiveItem(LiveItemKind.Portfolio, member.PortfolioId));
                reach.ListingPortfolioIds.Add(member.PortfolioId);
                break;
            case AccessRequest { ProjectId: { } askedFor }:
                reach.ListedProjectIds.Add(askedFor);
                break;
            case AccessRequest { PortfolioId: { } askedForPortfolio }:
                reach.ShownPortfolioIds.Add(askedForPortfolio);
                break;
            case PortfolioField field:
                reach.Items.Add(new LiveItem(LiveItemKind.Portfolio, field.PortfolioId));
                break;
            case PortfolioFieldOption { PortfolioField: { } owner }:
                reach.Items.Add(new LiveItem(LiveItemKind.Portfolio, owner.PortfolioId));
                break;
            case PortfolioFieldValue { PortfolioField: { } valued }:
                reach.Items.Add(new LiveItem(LiveItemKind.Portfolio, valued.PortfolioId));
                break;
            case PortfolioItem listing:
                reach.ShownPortfolioIds.Add(listing.PortfolioId);
                if (listing.ProjectId is { } listedProjectId)
                    reach.Items.Add(new LiveItem(LiveItemKind.Project, listedProjectId));

                break;
            case ProjectActivity entry:
                reach.Items.Add(new LiveItem(LiveItemKind.Project, entry.ProjectId));
                break;
            case StatusUpdate update:
                reach.Items.Add(new LiveItem(LiveItemKind.Project, update.ProjectId));
                reach.ListedProjectIds.Add(update.ProjectId);
                break;
            case StatusUpdateComment { StatusUpdate: { } commented }:
                reach.Items.Add(new LiveItem(LiveItemKind.Project, commented.ProjectId));
                break;
            case RecordedDecision decision:
                reach.Items.Add(new LiveItem(LiveItemKind.Project, decision.ProjectId));
                foreach (RecordedDecisionTask link in decision.Tasks)
                    reach.Items.Add(new LiveItem(LiveItemKind.Task, link.TaskId));

                foreach (SupersededDecision link in decision.Supersedes.Where(link => link.Request is not null))
                    reach.Items.Add(new LiveItem(LiveItemKind.Task, link.Request!.TaskId));

                break;
            case SupersededDecision link:
                if (link.Decision is { } superseding)
                    reach.Items.Add(new LiveItem(LiveItemKind.Project, superseding.ProjectId));

                if (link.Request is { } request)
                    reach.Items.Add(new LiveItem(LiveItemKind.Task, request.TaskId));

                break;
            case RecordedDecisionTask link:
                reach.Items.Add(new LiveItem(LiveItemKind.Task, link.TaskId));
                if (link.Decision is { } linkedBy)
                    reach.Items.Add(new LiveItem(LiveItemKind.Project, linkedBy.ProjectId));

                break;
            case RecordedDecisionChange { Decision: { } changed }:
                reach.Items.Add(new LiveItem(LiveItemKind.Project, changed.ProjectId));
                break;
            case ProjectRequiredReviewer reviewer:
                reach.Items.Add(new LiveItem(LiveItemKind.Project, reviewer.ProjectId));
                break;
            case Section section:
                reach.Items.Add(new LiveItem(LiveItemKind.Project, section.ProjectId));
                break;
            case CustomField field:
                reach.Items.Add(new LiveItem(LiveItemKind.ProjectFields, field.ProjectId));
                reach.IsEveryWorkloadReached |= field.Kind == CustomFieldKind.Number;
                break;
            case CustomFieldOption { CustomField: { } owner }:
                reach.Items.Add(new LiveItem(LiveItemKind.ProjectFields, owner.ProjectId));
                break;
            case Tag tag:
                foreach (ProjectTag listing in tag.Listings)
                    reach.Items.Add(new LiveItem(LiveItemKind.ProjectTags, listing.ProjectId));

                break;
            case ProjectTag listing:
                reach.Items.Add(new LiveItem(LiveItemKind.ProjectTags, listing.ProjectId));
                foreach (ProjectTag other in listing.Tag.Listings)
                    reach.Items.Add(new LiveItem(LiveItemKind.ProjectTags, other.ProjectId));

                break;
            case TaskHome home:
                reach.Items.Add(new LiveItem(LiveItemKind.Task, home.TaskId));
                reach.Items.Add(new LiveItem(LiveItemKind.Project, home.ProjectId));
                reach.DescendantRoots.Add(home.TaskId);
                break;
            case Dependency link:
                reach.Items.Add(new LiveItem(LiveItemKind.Task, link.BlockingTaskId));
                reach.Items.Add(new LiveItem(LiveItemKind.Task, link.BlockedTaskId));
                reach.TaskIds.Add(link.BlockedTaskId);
                reach.TaskIds.Add(link.BlockingTaskId);
                break;
            case Draft draft:
                reach.Items.Add(new LiveItem(LiveItemKind.Drafts, draft.AuthorId));
                break;
            case SavedSearch saved:
                reach.Items.Add(new LiveItem(LiveItemKind.SavedSearches, saved.OwnerId));
                break;
            case InboxItem item:
                reach.Items.Add(new LiveItem(LiveItemKind.Inbox, item.RecipientId));
                break;
            case Attachment { IsDraft: true } upload:
                reach.Items.Add(new LiveItem(LiveItemKind.Drafts, upload.AddedById));
                break;
            case Attachment { ProjectId: { } keyResourceOf }:
                reach.Items.Add(new LiveItem(LiveItemKind.Project, keyResourceOf));
                break;
            case Attachment file:
                reach.Items.Add(new LiveItem(LiveItemKind.Task, file.TaskId!.Value));
                break;
            case ProjectRole role:
                reach.Items.Add(new LiveItem(LiveItemKind.Project, role.ProjectId));
                break;
            case ITaskScoped scoped:
                reach.Items.Add(new LiveItem(LiveItemKind.Task, scoped.TaskId));
                if (scoped is TaskFollower or DecisionRequest)
                    reach.DescendantRoots.Add(scoped.TaskId);

                if (scoped is DecisionRequest or DueDatePause or SubtaskSection)
                    reach.TaskIds.Add(scoped.TaskId);

                break;
            case MyTaskPlace place:
                reach.PersonIds.Add(place.PersonId);
                break;
            case MyTaskSection section:
                reach.PersonIds.Add(section.PersonId);
                break;
            case ReviewReviewer reviewer:
                reach.PersonIds.Add(reviewer.PersonId);
                if (reviewer.Deliverable is { Review: { } review })
                {
                    reach.Items.Add(new LiveItem(LiveItemKind.Task, review.TaskId));
                    reach.DescendantRoots.Add(review.TaskId);
                }
                else
                    reach.ReviewerDeliverableIds.Add(reviewer.DeliverableId);

                break;
            case TaskItem:
                CollectTask(change, reach);
                break;
            case TeamMembership membership:
                reach.TeamIds.Add(membership.TeamId);
                reach.PersonIds.Add(membership.PersonId);
                reach.ReseatedTeamIds.Add(membership.TeamId);
                break;
            case Team team when change.State != EntityState.Added:
                reach.TeamIds.Add(team.Id);
                reach.ReseatedTeamIds.Add(team.Id);
                if (change.OriginalTeamId is { } oldParentId)
                    reach.ReseatedTeamIds.Add(oldParentId);

                break;
            case Person person when change.IsDeactivationChanged:
                reach.DeactivationIds.Add(person.Id);
                break;
        }
    }

    private static void CollectTask(PendingChange change, SaveReach reach)
    {
        TaskItem task = (TaskItem)change.Entity;
        reach.Items.Add(new LiveItem(LiveItemKind.Task, task.Id));
        reach.Items.Add(new LiveItem(LiveItemKind.Project, task.ProjectId));
        reach.TaskIds.Add(task.Id);
        if (change.IsClosedAtChanged)
            reach.ClosedAtChangedTaskIds.Add(task.Id);

        if (change.OriginalPersonId is { } oldAssigneeId)
        {
            reach.PersonIds.Add(oldAssigneeId);
            reach.FormerAssigneeIds.Add(oldAssigneeId);
        }

        if (task.AssigneeTeamId is { } teamId)
            reach.Items.Add(new LiveItem(LiveItemKind.Intake, teamId));

        if (change.OriginalTeamId is { } oldTeamId)
            reach.Items.Add(new LiveItem(LiveItemKind.Intake, oldTeamId));

        if (task.ParentId is { } parentId)
        {
            reach.Items.Add(new LiveItem(LiveItemKind.Task, parentId));
            reach.TaskIds.Add(parentId);
        }

        if (change.IsTaskVisibilityChanged)
            reach.DescendantRoots.Add(task.Id);
    }

    private async Task<IReadOnlyList<LiveItem>> ReachOfTeamsAsync(HasanaDbContext db, long[] rootTeamIds, CancellationToken cancellationToken)
    {
        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        long[] affectedTeams = tree.TeamIds.Where(id => rootTeamIds.Any(root => tree.IsSameOrBelow(id, root))).ToArray();
        if (affectedTeams.Length == 0)
            return [];

        List<long> privateProjectIds = await db.Projects.AsNoTracking()
            .Where(project => project.Visibility == ItemVisibility.Private && affectedTeams.Contains(project.TeamId))
            .Select(project => project.Id)
            .ToListAsync(cancellationToken);
        List<long> privatePortfolioIds = await db.Portfolios.AsNoTracking()
            .Where(portfolio => portfolio.Visibility == ItemVisibility.Private && affectedTeams.Contains(portfolio.TeamId))
            .Select(portfolio => portfolio.Id)
            .ToListAsync(cancellationToken);
        List<LiveItem> items = new();
        if (privateProjectIds.Count > 0)
            items.AddRange([LiveItem.ProjectList, .. privateProjectIds.Select(id => new LiveItem(LiveItemKind.Project, id))]);

        if (privatePortfolioIds.Count > 0)
            items.AddRange([LiveItem.PortfolioList, .. privatePortfolioIds.Select(id => new LiveItem(LiveItemKind.Portfolio, id))]);

        items.AddRange(await ReachOfListingsAsync(db, new ListingReach(privateProjectIds, privatePortfolioIds, []), cancellationToken));
        return items;
    }

    /// <summary>
    ///     The portfolios listing <c>ProjectIds</c>, whose pages show those projects, the projects <c>PortfolioIds</c> list, whose Overviews show those portfolios,
    ///     every portfolio above those portfolios and <c>ShownPortfolioIds</c> at any depth, whose pages roll them up, and the projects listing a task that waits
    ///     on one <c>ProjectIds</c> list, whose Timelines show it to those who may read it.
    /// </summary>
    private async Task<IReadOnlyList<LiveItem>> ReachOfListingsAsync(HasanaDbContext db, ListingReach listings, CancellationToken cancellationToken)
    {
        if (listings.ProjectIds.Count == 0 && listings.PortfolioIds.Count == 0 && listings.ShownPortfolioIds.Count == 0)
            return [];

        long[] portfolioIds = listings.PortfolioIds.ToArray();
        List<long> pageIds = await PortfoliosListingAsync(db, new ListedIn(listings.ProjectIds.ToArray(), [.. portfolioIds, .. listings.ShownPortfolioIds]), cancellationToken);
        List<long> listedIds = portfolioIds.Length == 0 ? [] : await db.PortfolioItems.AsNoTracking().IgnoreQueryFilters()
            .Where(item => item.ProjectId != null && portfolioIds.Contains(item.PortfolioId)).Select(item => item.ProjectId!.Value).ToListAsync(cancellationToken);
        return
        [
            .. pageIds.Select(id => new LiveItem(LiveItemKind.Portfolio, id)),
            .. listedIds.Select(id => new LiveItem(LiveItemKind.Project, id)),
            .. await ProjectsWaitingOnAsync(db, listings.ProjectIds.ToArray(), cancellationToken),
        ];
    }

    /// <summary>The projects listing a task that waits on one the projects with <paramref name="projectIds" /> list, deleted ones included.</summary>
    private async Task<IReadOnlyList<LiveItem>> ProjectsWaitingOnAsync(HasanaDbContext db, long[] projectIds, CancellationToken cancellationToken)
    {
        if (projectIds.Length == 0)
            return [];

        IQueryable<long> listedIds = db.TaskListings().Where(listing => projectIds.Contains(listing.ProjectId)).Select(listing => listing.TaskId);
        List<long> waitingIds = await db.Dependencies.AsNoTracking().IgnoreQueryFilters().Where(link => listedIds.Contains(link.BlockingTaskId))
            .Select(link => link.BlockedTaskId).Distinct().ToListAsync(cancellationToken);
        return await ProjectsListingAsync(db, waitingIds, cancellationToken);
    }

    /// <summary>The portfolios of <paramref name="listed" />, those listing one of its projects, and every portfolio above them at any depth.</summary>
    private static Task<List<long>> PortfoliosListingAsync(HasanaDbContext db, ListedIn listed, CancellationToken cancellationToken)
    {
        long[] projectIds = listed.ProjectIds;
        long[] portfolioIds = listed.PortfolioIds;
        return db.Database.SqlQuery<long>($"""
            WITH RECURSIVE reached(id) AS (
                SELECT portfolio_id FROM portfolio_items WHERE project_id = ANY({projectIds})
                UNION
                SELECT unnest({portfolioIds})
                UNION
                SELECT item.portfolio_id FROM portfolio_items item JOIN reached ON item.nested_portfolio_id = reached.id)
            SELECT id AS "Value" FROM reached
            """).ToListAsync(cancellationToken);
    }

    /// <summary>Publishes the items without holding up the caller.</summary>
    private void Publish(List<LiveItem> items) => _ = Task.Run(() => PublishAsync(items), CancellationToken.None);

    /// <summary>Publishes the items, logging a failure.</summary>
    private async Task PublishAsync(List<LiveItem> items)
    {
        if (items.Count == 0)
            return;

        try
        {
            using CancellationTokenSource timeout = new(PUBLISH_TIMEOUT);
            await publisher.PublishAsync(items, timeout.Token);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Live updates could not be published for {Items} after a save; other browsers keep showing the old data until they refresh. If Hasana__Redis is set, check that its Redis server is reachable", string.Join(", ", items));
        }
    }

    /// <summary>Who a decision round asks: a person, or a team still to route it.</summary>
    private sealed record AnswerSeat(long? DeciderId, long? TeamId);

    /// <summary>The projects and portfolios a walk up the portfolios starts from.</summary>
    private sealed record ListedIn(long[] ProjectIds, long[] PortfolioIds);

    /// <summary>The projects and portfolios whose listings a change reaches.</summary>
    private sealed record ListingReach(IReadOnlyCollection<long> ProjectIds, IReadOnlyCollection<long> PortfolioIds, IReadOnlyCollection<long> ShownPortfolioIds);

    /// <summary>
    ///     What reaches portfolio Workloads: projects and portfolios, the people and teams whose open, dated tasks' projects count, the people deactivated or
    ///     reactivated, whose rows come or go, and whether every one is reached.
    /// </summary>
    private sealed record PortfolioWorkloadReach(
        IReadOnlyCollection<long> ProjectIds,
        IReadOnlyCollection<long> PortfolioIds,
        IReadOnlyCollection<long> PersonIds,
        IReadOnlyCollection<long> TeamIds,
        IReadOnlyCollection<long> DeactivationIds,
        bool IsEvery);

    private sealed class SaveReach
    {
        public HashSet<LiveItem> Items { get; } = new();

        public List<long> TaskIds { get; } = new();

        public List<long> ClosedAtChangedTaskIds { get; } = new();

        public List<long> DescendantRoots { get; } = new();

        /// <summary>The tasks whose readers or homes the save changed: the descendant roots and the tasks below them.</summary>
        public HashSet<long> ResightedTaskIds { get; } = new();

        public List<long> ReviewerDeliverableIds { get; } = new();

        public List<long> TeamIds { get; } = new();

        public HashSet<long> PersonIds { get; } = new();

        public HashSet<long> AssigneeIds { get; } = new();

        public HashSet<long> FormerAssigneeIds { get; } = new();

        public HashSet<long> RoutingTeamIds { get; } = new();

        public HashSet<long> ReseatedTeamIds { get; } = new();

        public HashSet<long> DeactivationIds { get; } = new();

        /// <summary>The projects whose readers or rows changed or that posted a Status update, which reach the portfolios listing them and the portfolios above those.</summary>
        public HashSet<long> ListedProjectIds { get; } = new();

        /// <summary>The portfolios whose name, visibility or readers changed, which reach the Overviews of the projects they list.</summary>
        public HashSet<long> ListingPortfolioIds { get; } = new();

        /// <summary>The portfolios whose items changed or that an Access request asks for, which reach their pages and the pages of the portfolios above them.</summary>
        public HashSet<long> ShownPortfolioIds { get; } = new();

        /// <summary>Whether the save changed a Number field, which reaches every Workload.</summary>
        public bool IsEveryWorkloadReached { get; set; }
    }
}
