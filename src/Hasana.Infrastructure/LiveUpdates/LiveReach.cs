using Hasana.Application.LiveUpdates;
using Hasana.Domain.Goals;
using Hasana.Domain.Inbox;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Tasks;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Hasana.Domain.Visibility;

namespace Hasana.Infrastructure.LiveUpdates;

internal sealed class LiveReach(IChangePublisher publisher, ILogger<LiveReach> logger) : ILiveReach
{
    private const int KIND_ASSIGNEE = 0;
    private const int KIND_ASSIGNEE_TEAM = 1;
    private const int KIND_ANSWERER = 2;
    private const int KIND_ROUTING_TEAM = 3;

    private static readonly TimeSpan PUBLISH_TIMEOUT = TimeSpan.FromSeconds(5);

    private readonly List<LiveItem> _uncommitted = new();

    /// <summary>What the save under way changes.</summary>
    private IReadOnlyList<PendingChange> _pending = [];

    /// <summary>What saves inside the open transaction have changed, resolved once before commit.</summary>
    private SaveReach? _uncommittedReach;

    public void CaptureSave(HasanaDbContext db) =>
        _pending = db.ChangeTracker.TrackedEntries()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Select(PendingChange.Of)
            .ToArray();

    public async Task RecordSaveAsync(HasanaDbContext db, CancellationToken cancellationToken)
    {
        if (_pending.Count == 0)
            return;

        IReadOnlyList<PendingChange> changes = _pending;
        _pending = [];
        if (db.Database.CurrentTransaction is not null)
        {
            _uncommittedReach ??= new SaveReach();
            foreach (PendingChange change in changes)
                EntityReach.Collect(change, _uncommittedReach);

            return;
        }

        SaveReach reach = new();
        foreach (PendingChange change in changes)
            EntityReach.Collect(change, reach);

        await ResolveIntoAsync(db, reach, cancellationToken);
        Record(db, reach.Items);
    }

    public async Task ResolvePendingAsync(HasanaDbContext db, CancellationToken cancellationToken)
    {
        if (_uncommittedReach is not { } reach)
            return;

        _uncommittedReach = null;
        await ResolveIntoAsync(db, reach, cancellationToken);
        _uncommitted.AddRange(reach.Items);
    }

    public void ForgetSave() => _pending = [];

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
            .. await ItemsAboveAsync(db, new TeamItems(LiveItemKind.Workload, teamIds), cancellationToken),
            .. await ItemsAboveAsync(db, new TeamItems(LiveItemKind.TeamCalendar, teamIds), cancellationToken),
            .. reached,
            .. teamIds.Select(id => new LiveItem(LiveItemKind.Intake, id)),
            .. await ReachOfPeopleAsync(db, reached, cancellationToken),
            .. await RuleRunsAsync(db.RuleRuns.Where(run => tasks.TaskIds.Contains(run.TaskId)), cancellationToken),
            .. await GoalsCountingAsync(db, tasks, cancellationToken),
        ];
    }

    public async Task<IReadOnlyList<LiveItem>> ReachOfImportedAsync(HasanaDbContext db, ImportedReach imported, CancellationToken cancellationToken)
    {
        List<long> projectIds = await imported.Projects.Select(project => project.Id).ToListAsync(cancellationToken);
        List<long> portfolioIds = await imported.Portfolios.Select(portfolio => portfolio.Id).ToListAsync(cancellationToken);
        IQueryable<long> goalIds = imported.Goals.Select(goal => goal.Id);
        IReadOnlyList<LiveItem> goals = await GoalsAroundImportedAsync(db, goalIds, cancellationToken);
        if (projectIds.Count == 0 && portfolioIds.Count == 0 && goals.Count == 0 && !await imported.Tasks.AnyAsync(cancellationToken))
            return [LiveItem.Import];

        IQueryable<long> taskIds = imported.Tasks.Select(task => task.Id);
        IReadOnlyList<LiveItem> ruleRuns = await RuleRunsAsync(db.RuleRuns.Where(run => taskIds.Contains(run.TaskId)), cancellationToken);
        List<long> teamIds = await imported.Tasks.Where(task => task.AssigneeTeamId != null).Select(task => task.AssigneeTeamId!.Value).Distinct().ToListAsync(cancellationToken);
        IQueryable<InboxItem> items = db.InboxItems.AsNoTracking().IgnoreQueryFilters();
        List<long> recipientIds = await items.Where(item => taskIds.Contains(item.TaskId!.Value)).Select(item => item.RecipientId)
            .Union(items.Where(item => goalIds.Contains(item.GoalId!.Value)).Select(item => item.RecipientId))
            .ToListAsync(cancellationToken);
        SaveReach reach = new();
        reach.Items.UnionWith([LiveItem.Import, LiveItem.ProjectList, LiveItem.PortfolioList, LiveItem.GoalList, .. ruleRuns]);
        reach.Items.UnionWith(projectIds.Select(id => new LiveItem(LiveItemKind.Project, id)));
        reach.Items.UnionWith(portfolioIds.Select(id => new LiveItem(LiveItemKind.Portfolio, id)));
        reach.Items.UnionWith(await GoalsConnectedToAsync(db, new ListedIn([.. projectIds], [.. portfolioIds]), cancellationToken));
        reach.Items.UnionWith(goals);
        reach.Items.UnionWith(teamIds.Select(id => new LiveItem(LiveItemKind.Intake, id)));
        reach.Items.UnionWith(recipientIds.Select(id => new LiveItem(LiveItemKind.Inbox, id)));
        AddPeople(reach, await ReadPeopleOfAsync(db, taskIds, cancellationToken));
        await AddMyWorkAsync(db, reach, cancellationToken);
        await AddWorkloadsAndCalendarsAsync(db, reach, cancellationToken);
        await AddPortfolioWorkloadsAsync(db, reach, cancellationToken);
        return reach.Items.ToList();
    }

    public async Task<IReadOnlyList<LiveItem>> ProjectAccessAsync(HasanaDbContext db, long projectId, CancellationToken cancellationToken) =>
        [
            LiveItem.ProjectList,
            new LiveItem(LiveItemKind.Project, projectId),
            .. await ReachOfListingsAsync(db, new ListingReach([projectId], [], []), cancellationToken),
            .. await IntakesOfferingAsync(db, new OfferReach([], [projectId]), cancellationToken),
            .. await CalendarsOfProjectsAsync(db, [projectId], cancellationToken),
        ];

    public async Task<IReadOnlyList<LiveItem>> ReachOfHandOverAsync(HasanaDbContext db, HandOver handOver, CancellationToken cancellationToken) =>
        [
            new LiveItem(LiveItemKind.Project, handOver.FromProjectId),
            new LiveItem(LiveItemKind.Project, handOver.ToProjectId),
            .. handOver.TaskIds.Select(id => new LiveItem(LiveItemKind.Task, id)),
            .. await GoalsCountingAsync(db, new TaskReach(handOver.FromProjectId, handOver.TaskIds), cancellationToken),
            .. await GoalsCountingAsync(db, new TaskReach(handOver.ToProjectId, handOver.TaskIds), cancellationToken),
            .. await CalendarsOfTasksAsync(db, db.Tasks.Where(task => handOver.TaskIds.Contains(task.Id)).Select(task => task.Id), cancellationToken),
        ];

    public async Task RecordTeamAsync(HasanaDbContext db, long teamId, CancellationToken cancellationToken)
    {
        IReadOnlyList<LiveItem> teams = await ReachOfTeamsAsync(db, [teamId], cancellationToken);
        PortfolioWorkloadReach portfolios = new(ProjectIdsOf(teams), PortfolioIdsOf(teams), [], [teamId], [], IsEvery: false);
        Record(db,
        [
            .. teams,
            .. await ItemsAboveAsync(db, new TeamItems(LiveItemKind.Workload, [teamId]), cancellationToken),
            .. await ItemsAboveAsync(db, new TeamItems(LiveItemKind.TeamCalendar, [teamId]), cancellationToken),
            .. await PortfolioWorkloadsAsync(db, portfolios, cancellationToken),
        ]);
    }

    public async Task RecordCapacityAsync(HasanaDbContext db, long? personId, CancellationToken cancellationToken)
    {
        IQueryable<TeamMembership> memberships = db.TeamMemberships.AsNoTracking();
        if (personId is { } id)
            memberships = memberships.Where(membership => membership.PersonId == id);

        long[] teamIds = await memberships.Select(membership => membership.TeamId).Distinct().ToArrayAsync(cancellationToken);
        PortfolioWorkloadReach portfolios = new([], [], personId is { } holderId ? [holderId] : [], [], [], IsEvery: personId is null);
        Record(db, [.. await ItemsAboveAsync(db, new TeamItems(LiveItemKind.Workload, teamIds), cancellationToken), .. await PortfolioWorkloadsAsync(db, portfolios, cancellationToken)]);
    }

    public async Task<IReadOnlyList<LiveItem>> RuleRunsAsync(IQueryable<RuleRun> runs, CancellationToken cancellationToken)
    {
        var holders = await runs.AsNoTracking().IgnoreQueryFilters().Select(run => new { run.Rule.ProjectId, run.Rule.TeamId, run.Rule.PersonId }).Distinct().ToListAsync(cancellationToken);
        return holders.Select(holder => LiveItem.RuleRunsOf(new RuleHolder(holder.ProjectId, holder.TeamId, holder.PersonId))).ToList();
    }

    public void Record(HasanaDbContext db, IEnumerable<LiveItem> items)
    {
        if (db.Database.CurrentTransaction is null)
            Publish(items.Distinct().ToList());
        else
            _uncommitted.AddRange(items);
    }

    public void Clear()
    {
        _uncommitted.Clear();
        _uncommittedReach = null;
    }

    public void PublishCommitted()
    {
        List<LiveItem> items = _uncommitted.Distinct().ToList();
        _uncommitted.Clear();
        Publish(items);
    }

    private async Task ResolveIntoAsync(HasanaDbContext db, SaveReach reach, CancellationToken cancellationToken)
    {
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
        await AddProjectsNamingAsync(db, reach, cancellationToken);
        await AddRuleRunsAsync(db, reach, cancellationToken);
        reach.Items.UnionWith(await ReachOfListingsAsync(db, new ListingReach(reach.ListedProjectIds, reach.ListingPortfolioIds, reach.ShownPortfolioIds), cancellationToken));
        reach.Items.UnionWith(await GoalsConnectedToAsync(db, new ListedIn([.. reach.MilestoneProjectIds], []), cancellationToken));
        reach.Items.UnionWith(await GoalsAroundAsync(db, reach.ConnectedGoalIds, cancellationToken));
        if (reach.TeamIds.Count > 0)
            reach.Items.UnionWith(await ReachOfTeamsAsync(db, reach.TeamIds.Distinct().ToArray(), cancellationToken));

        await AddInboxesAsync(db, reach, cancellationToken);
        await AddTagShowingsAsync(db, reach, cancellationToken);
        await AddMyWorkAsync(db, reach, cancellationToken);
        await AddWorkloadsAndCalendarsAsync(db, reach, cancellationToken);
        await AddCalendarsNamingAsync(db, reach, cancellationToken);
        await AddPortfolioWorkloadsAsync(db, reach, cancellationToken);
        await AddLoneItemsAsync(db, reach, cancellationToken);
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
        IQueryable<long> query = links.Where(link => blockingIds.Contains(link.BlockingTaskId)).Select(link => link.BlockedTaskId);
        if (closedIds.Length > 0)
            query = query.Concat(links.Where(link => closedIds.Contains(link.BlockedTaskId)).Select(link => link.BlockingTaskId));

        List<long> linkedIds = await query.Distinct().ToListAsync(cancellationToken);
        reach.Items.UnionWith(linkedIds.Select(id => new LiveItem(LiveItemKind.Task, id)));
        reach.TaskIds.AddRange(linkedIds);
    }

    /// <summary>Adds the Inboxes that hold an item about a comment on a Status update that was deleted or brought back.</summary>
    private static async Task AddInboxesAsync(HasanaDbContext db, SaveReach reach, CancellationToken cancellationToken)
    {
        if (reach.HiddenOrShownCommentIds.Count == 0)
            return;

        List<long> recipientIds = await db.InboxItems.AsNoTracking()
            .Where(item => reach.HiddenOrShownCommentIds.Contains(item.StatusUpdateCommentId!.Value))
            .Select(item => item.RecipientId)
            .Distinct()
            .ToListAsync(cancellationToken);
        reach.Items.UnionWith(recipientIds.Select(id => new LiveItem(LiveItemKind.Inbox, id)));
    }

    /// <summary>Adds the Tags of the projects that list a task carrying a changed Tag, whether or not they list the Tag, and the Inboxes that hold an item about such a task.</summary>
    private static async Task AddTagShowingsAsync(HasanaDbContext db, SaveReach reach, CancellationToken cancellationToken)
    {
        if (reach.ReshownTagIds.Count == 0)
            return;

        IQueryable<long> taskIds = db.TaskTags.Where(tagged => reach.ReshownTagIds.Contains(tagged.TagId)).Select(tagged => tagged.TaskId);
        List<long> projectIds = await db.TaskListings().Where(listing => taskIds.Contains(listing.TaskId)).Select(listing => listing.ProjectId).Distinct().ToListAsync(cancellationToken);
        List<long> recipientIds = await db.InboxItems.Where(item => taskIds.Contains(item.TaskId!.Value)).Select(item => item.RecipientId).Distinct().ToListAsync(cancellationToken);
        reach.Items.UnionWith(projectIds.Select(id => new LiveItem(LiveItemKind.ProjectTags, id)));
        reach.Items.UnionWith(recipientIds.Select(id => new LiveItem(LiveItemKind.Inbox, id)));
    }

    /// <summary>Adds the projects that list a subtask of a renamed task, which name it there.</summary>
    private static async Task AddProjectsNamingAsync(HasanaDbContext db, SaveReach reach, CancellationToken cancellationToken)
    {
        if (reach.RenamedTaskIds.Count == 0)
            return;

        List<long> projectIds = await db.TaskHomes.AsNoTracking().IgnoreQueryFilters()
            .Where(home => reach.RenamedTaskIds.Contains(home.Task.ParentId!.Value))
            .Select(home => home.ProjectId)
            .Distinct()
            .ToListAsync(cancellationToken);
        reach.Items.UnionWith(projectIds.Select(id => new LiveItem(LiveItemKind.Project, id)));
    }

    /// <summary>Adds the runs of Rules on a renamed task, which name it, and on one whose readers changed, which hide or show it.</summary>
    private async Task AddRuleRunsAsync(HasanaDbContext db, SaveReach reach, CancellationToken cancellationToken)
    {
        long[] taskIds = reach.RenamedTaskIds.Union(reach.ResightedTaskIds).ToArray();
        if (taskIds.Length > 0)
            reach.Items.UnionWith(await RuleRunsAsync(db.RuleRuns.Where(run => taskIds.Contains(run.TaskId)), cancellationToken));
    }

    /// <summary>The Intakes of the teams whose Offered forms <paramref name="offers" /> changed.</summary>
    private static async Task<IReadOnlyList<LiveItem>> IntakesOfferingAsync(HasanaDbContext db, OfferReach offers, CancellationToken cancellationToken)
    {
        IReadOnlyCollection<long> offeringIds = offers.OfferingProjectIds;
        IReadOnlyCollection<long> projectIds = offers.ProjectIds;
        if (offeringIds.Count == 0 && projectIds.Count == 0)
            return [];

        List<long> teamIds = await db.Projects.AsNoTracking().IgnoreQueryFilters()
            .Where(project => offeringIds.Contains(project.Id)
                              || (projectIds.Contains(project.Id) && db.Forms.IgnoreQueryFilters().Any(form => form.ProjectId == project.Id && form.IsOffered)))
            .Select(project => project.TeamId)
            .Distinct()
            .ToListAsync(cancellationToken);
        return teamIds.Select(id => new LiveItem(LiveItemKind.Intake, id)).ToList();
    }

    /// <summary>Adds the items reached on their own, the Intakes whose Offered forms changed, the projects listing a task whose Likes changed, every Intake or Backlog when the save reaches every one, and the tasks with a deliverable of a restyled kind.</summary>
    private async Task AddLoneItemsAsync(HasanaDbContext db, SaveReach reach, CancellationToken cancellationToken)
    {
        reach.Items.UnionWith(reach.LoneItems);
        reach.Items.UnionWith(await IntakesOfferingAsync(db, new OfferReach(reach.OfferingProjectIds, reach.FinishedOrResumedProjectIds), cancellationToken));
        reach.Items.UnionWith(await ProjectsListingAsync(db, reach.LikedTaskIds, cancellationToken));
        if (reach.IsEveryIntakeReached)
        {
            List<long> teamIds = await db.Teams.AsNoTracking().Select(team => team.Id).ToListAsync(cancellationToken);
            reach.Items.UnionWith(teamIds.Select(id => new LiveItem(LiveItemKind.Intake, id)));
        }

        if (reach.IsEveryBacklogReached)
        {
            List<long> backlogIds = await db.Projects.AsNoTracking().Where(project => project.Kind == ProjectKind.Backlog).Select(project => project.Id).ToListAsync(cancellationToken);
            reach.Items.UnionWith(backlogIds.Select(id => new LiveItem(LiveItemKind.Project, id)));
        }

        if (reach.RestyledKindIds.Count == 0)
            return;

        List<long> taskIds = await db.Deliverables.AsNoTracking().Where(deliverable => reach.RestyledKindIds.Contains(deliverable.KindId!.Value))
            .Select(deliverable => deliverable.Review.TaskId).Distinct().ToListAsync(cancellationToken);
        reach.Items.UnionWith(taskIds.Select(id => new LiveItem(LiveItemKind.Task, id)));
    }

    /// <summary>The items of the kind <paramref name="items" /> names of its teams and of every team above one of them, which show the members and tasks of those below.</summary>
    private static async Task<IReadOnlyList<LiveItem>> ItemsAboveAsync(HasanaDbContext db, TeamItems items, CancellationToken cancellationToken) =>
        (await db.ReadSelfAndAboveAsync(items.TeamIds, cancellationToken)).Select(id => new LiveItem(items.Kind, id)).ToList();

    /// <summary>Adds the calendars and My Tasks that name a project whose name or readers changed beside a task it lists, or a renamed task beside a subtask of it.</summary>
    private static async Task AddCalendarsNamingAsync(HasanaDbContext db, SaveReach reach, CancellationToken cancellationToken)
    {
        reach.Items.UnionWith(await CalendarsOfProjectsAsync(db, reach.ResightedProjectIds, cancellationToken));
        if (reach.RenamedTaskIds.Count == 0)
            return;

        IQueryable<long> subtaskIds = db.Tasks.Where(task => reach.RenamedTaskIds.Contains(task.ParentId!.Value)).Select(task => task.Id);
        reach.Items.UnionWith(await CalendarsOfTasksAsync(db, subtaskIds, cancellationToken));
    }

    /// <summary>The calendars and My Tasks that show a task the projects with <paramref name="projectIds" /> list, deleted ones included.</summary>
    private static async Task<IReadOnlyList<LiveItem>> CalendarsOfProjectsAsync(HasanaDbContext db, IReadOnlyCollection<long> projectIds, CancellationToken cancellationToken)
    {
        if (projectIds.Count == 0)
            return [];

        return await CalendarsOfTasksAsync(db, db.TaskListings().Where(listing => projectIds.Contains(listing.ProjectId)).Select(listing => listing.TaskId), cancellationToken);
    }

    /// <summary>The calendars of the Assignee teams of the tasks with <paramref name="taskIds" />, deleted or not, and of the teams above those, and the My Tasks of everyone the tasks show on.</summary>
    private static async Task<IReadOnlyList<LiveItem>> CalendarsOfTasksAsync(HasanaDbContext db, IQueryable<long> taskIds, CancellationToken cancellationToken)
    {
        List<long> teamIds = await db.Tasks.AsNoTracking().IgnoreQueryFilters().Where(task => taskIds.Contains(task.Id) && task.AssigneeTeamId != null)
            .Select(task => task.AssigneeTeamId!.Value).Distinct().ToListAsync(cancellationToken);
        TaskPeople people = await ReadPeopleOfAsync(db, taskIds, cancellationToken);
        Dictionary<long, long[]> routers = await db.ReadRoutersAsync(people.RoutingTeamIds, exceptPersonId: null, cancellationToken);
        return
        [
            .. await ItemsAboveAsync(db, new TeamItems(LiveItemKind.TeamCalendar, teamIds), cancellationToken),
            .. people.AssigneeIds.Concat(people.AnswererIds).Concat(routers.Values.SelectMany(ids => ids)).Distinct().Select(personId => new LiveItem(LiveItemKind.MyWork, personId)),
        ];
    }

    /// <summary>
    ///     Adds the Workloads and calendars that show a reached task, its assignees or a changed team. Runs after
    ///     <see cref="AddMyWorkAsync" />, which reads the assignees, their tasks' teams and the teams of the deactivated.
    /// </summary>
    private static async Task AddWorkloadsAndCalendarsAsync(HasanaDbContext db, SaveReach reach, CancellationToken cancellationToken)
    {
        HashSet<long> workloadTeams = await WorkloadTeamsAsync(db, reach, cancellationToken);
        HashSet<long> calendarTeams = SharedTeams(reach);
        calendarTeams.UnionWith(reach.TaskTeamIds);
        if (workloadTeams.SetEquals(calendarTeams))
        {
            long[] above = await db.ReadSelfAndAboveAsync(workloadTeams, cancellationToken);
            reach.Items.UnionWith(above.Select(id => new LiveItem(LiveItemKind.Workload, id)));
            reach.Items.UnionWith(above.Select(id => new LiveItem(LiveItemKind.TeamCalendar, id)));
            return;
        }

        reach.Items.UnionWith(await ItemsAboveAsync(db, new TeamItems(LiveItemKind.Workload, workloadTeams), cancellationToken));
        reach.Items.UnionWith(await ItemsAboveAsync(db, new TeamItems(LiveItemKind.TeamCalendar, calendarTeams), cancellationToken));
    }

    /// <summary>
    ///     Adds the Workloads that count a changed task, by its assignee now or before, or show a changed team or the Intake of a team a changed task is
    ///     or was in, and every one when a Number or Duration field changed, as adding, renaming, listing or removing one changes what a Workload in its name sums on
    ///     any project. Runs after <see cref="AddMyWorkAsync" />, which reads the assignees and the teams of the deactivated.
    /// </summary>
    private static async Task AddWorkloadsAsync(HasanaDbContext db, SaveReach reach, CancellationToken cancellationToken) =>
        reach.Items.UnionWith(await ItemsAboveAsync(db, new TeamItems(LiveItemKind.Workload, await WorkloadTeamsAsync(db, reach, cancellationToken)), cancellationToken));

    private static async Task<HashSet<long>> WorkloadTeamsAsync(HasanaDbContext db, SaveReach reach, CancellationToken cancellationToken)
    {
        HashSet<long> teamIds = SharedTeams(reach);
        long[] memberIds = reach.FormerAssigneeIds.Union(reach.AssigneeIds).ToArray();
        if (reach.IsEveryWorkloadReached)
            teamIds.UnionWith(await db.Teams.AsNoTracking().Select(team => team.Id).ToListAsync(cancellationToken));

        if (memberIds.Length > 0)
        {
            teamIds.UnionWith(await db.TeamMemberships.AsNoTracking().Where(membership => memberIds.Contains(membership.PersonId))
                .Select(membership => membership.TeamId).ToListAsync(cancellationToken));
        }

        return teamIds;
    }

    private static HashSet<long> SharedTeams(SaveReach reach) =>
        [.. reach.ReseatedTeamIds, .. reach.Items.Where(item => item.Kind == LiveItemKind.Intake).Select(item => item.Id)];

    /// <summary>
    ///     Adds the Workloads of the portfolios that list, at any depth, a project or portfolio the save reached, or a project listing an open, dated task
    ///     of a changed task's assignee now or before or of a person deactivated or reactivated; every one when a Number or Duration field changed.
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
        if (!reached.IsEvery && reached.ProjectIds.Count == 0 && reached.PortfolioIds.Count == 0
            && reached.PersonIds.Count == 0 && reached.TeamIds.Count == 0 && reached.DeactivationIds.Count == 0)
            return [];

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
    ///     Adds the My Tasks of everyone the changed tasks show on: their assignees, their reviewers and deciders, those asked to answer
    ///     their Wizard rounds and those asked to route them, beside whoever the save itself took one of those places from.
    /// </summary>
    private static async Task AddMyWorkAsync(HasanaDbContext db, SaveReach reach, CancellationToken cancellationToken)
    {
        long[] taskIds = reach.Items.Where(item => item.Kind == LiveItemKind.Task).Select(item => item.Id).ToArray();
        if (taskIds.Length > 0)
            AddPeople(reach, await ReadTaskPeopleAsync(db, taskIds, cancellationToken));

        await AddReseatedTeamsAsync(db, reach, cancellationToken);
        Dictionary<long, long[]> routers = await db.ReadRoutersAsync(reach.RoutingTeamIds, exceptPersonId: null, cancellationToken);
        reach.PersonIds.UnionWith(routers.Values.SelectMany(people => people));
        reach.Items.UnionWith(reach.PersonIds.Select(personId => new LiveItem(LiveItemKind.MyWork, personId)));
    }

    /// <summary>Who the tasks with <paramref name="taskIds" /> show on and their Assignee teams, deleted or not, read in one query.</summary>
    private static async Task<TaskPeople> ReadTaskPeopleAsync(HasanaDbContext db, long[] taskIds, CancellationToken cancellationToken)
    {
        List<TaskPersonRow> rows = await db.Database.SqlQuery<TaskPersonRow>($"""
            SELECT {KIND_ASSIGNEE} AS "Kind", t.assignee_id AS "Id" FROM tasks t WHERE t.id = ANY({taskIds}) AND t.assignee_id IS NOT NULL
            UNION ALL
            SELECT {KIND_ASSIGNEE_TEAM} AS "Kind", t.assignee_team_id AS "Id" FROM tasks t WHERE t.id = ANY({taskIds}) AND t.assignee_team_id IS NOT NULL
            UNION ALL
            SELECT {KIND_ANSWERER} AS "Kind", r.person_id AS "Id" FROM deliverables d JOIN work_reviews w ON d.review_id = w.id JOIN review_reviewers r ON r.deliverable_id = d.id WHERE w.task_id = ANY({taskIds})
            UNION ALL
            SELECT {KIND_ROUTING_TEAM} AS "Kind", d.team_id AS "Id" FROM deliverables d JOIN work_reviews w ON d.review_id = w.id WHERE w.task_id = ANY({taskIds}) AND d.team_id IS NOT NULL
            UNION ALL
            SELECT {KIND_ANSWERER} AS "Kind", r.decider_id AS "Id" FROM decision_requests q JOIN decision_rounds r ON q.id = r.request_id WHERE q.task_id = ANY({taskIds}) AND r.decider_id IS NOT NULL
            UNION ALL
            SELECT {KIND_ROUTING_TEAM} AS "Kind", r.team_id AS "Id" FROM decision_requests q JOIN decision_rounds r ON q.id = r.request_id WHERE q.task_id = ANY({taskIds}) AND r.team_id IS NOT NULL
            UNION ALL
            SELECT {KIND_ANSWERER} AS "Kind", a.person_id AS "Id" FROM wizard_asks a WHERE a.task_id = ANY({taskIds})
            UNION ALL
            SELECT {KIND_ANSWERER} AS "Kind", unnest(d.stall_told_ids) AS "Id" FROM deliverables d JOIN work_reviews w ON d.review_id = w.id WHERE w.task_id = ANY({taskIds})
            UNION ALL
            SELECT {KIND_ANSWERER} AS "Kind", unnest(q.stall_told_ids) AS "Id" FROM decision_requests q WHERE q.task_id = ANY({taskIds})
            """).ToListAsync(cancellationToken);
        List<long> assignees = [];
        List<long> assigneeTeams = [];
        List<long> answerers = [];
        List<long> routingTeams = [];
        foreach (TaskPersonRow row in rows)
        {
            switch (row.Kind)
            {
                case KIND_ASSIGNEE: assignees.Add(row.Id); break;
                case KIND_ASSIGNEE_TEAM: assigneeTeams.Add(row.Id); break;
                case KIND_ANSWERER: answerers.Add(row.Id); break;
                case KIND_ROUTING_TEAM: routingTeams.Add(row.Id); break;
            }
        }

        return new TaskPeople(assignees.Distinct().ToList(), answerers.Distinct().ToList(), routingTeams.Distinct().ToList(), assigneeTeams.Distinct().ToList());
    }

    /// <summary>Who the tasks with <paramref name="taskIds" /> show on, deleted or not.</summary>
    private static async Task<TaskPeople> ReadPeopleOfAsync(HasanaDbContext db, IQueryable<long> taskIds, CancellationToken cancellationToken)
    {
        List<long> assigneeIds = await db.Tasks.AsNoTracking().IgnoreQueryFilters().Where(task => taskIds.Contains(task.Id) && task.AssigneeId != null)
            .Select(task => task.AssigneeId!.Value).Distinct().ToListAsync(cancellationToken);
        IQueryable<Deliverable> deliverables = db.Deliverables.AsNoTracking().IgnoreQueryFilters().Where(deliverable => taskIds.Contains(deliverable.Review.TaskId));
        List<long> reviewerIds = await deliverables.SelectMany(deliverable => deliverable.Reviewers.Select(reviewer => reviewer.PersonId)).Distinct().ToListAsync(cancellationToken);
        List<long> reviewTeamIds = await deliverables.Where(deliverable => deliverable.TeamId != null).Select(deliverable => deliverable.TeamId!.Value).Distinct().ToListAsync(cancellationToken);
        List<AnswerSeat> rounds = await db.DecisionRequests.AsNoTracking().IgnoreQueryFilters().Where(request => taskIds.Contains(request.TaskId))
            .SelectMany(request => request.Rounds.Select(round => new AnswerSeat(round.DeciderId, round.TeamId))).ToListAsync(cancellationToken);
        List<long> askedIds = await db.WizardAsks.AsNoTracking().IgnoreQueryFilters().Where(ask => taskIds.Contains(ask.TaskId)).Select(ask => ask.PersonId).Distinct().ToListAsync(cancellationToken);
        List<long[]> toldIds = await deliverables.Where(deliverable => deliverable.StallToldIds.Length > 0).Select(deliverable => deliverable.StallToldIds)
            .Concat(db.DecisionRequests.IgnoreQueryFilters().Where(request => taskIds.Contains(request.TaskId) && request.StallToldIds.Length > 0).Select(request => request.StallToldIds)).ToListAsync(cancellationToken);
        return new TaskPeople(assigneeIds, [.. reviewerIds, .. askedIds, .. toldIds.SelectMany(told => told), .. rounds.Select(round => round.DeciderId).OfType<long>()], [.. reviewTeamIds, .. rounds.Select(round => round.TeamId).OfType<long>()], []);
    }

    /// <summary>Adds <paramref name="people" /> to those whose My Tasks and Workloads are reached.</summary>
    private static void AddPeople(SaveReach reach, TaskPeople people)
    {
        reach.AssigneeIds.UnionWith(people.AssigneeIds);
        reach.PersonIds.UnionWith([.. people.AssigneeIds, .. people.AnswererIds]);
        reach.RoutingTeamIds.UnionWith(people.RoutingTeamIds);
        reach.TaskTeamIds.UnionWith(people.AssigneeTeamIds);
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

        List<long> privateGoalIds = await db.Goals.AsNoTracking()
            .Where(goal => goal.Visibility == ItemVisibility.Private && (goal.TeamId == null || affectedTeams.Contains(goal.TeamId.Value)))
            .Select(goal => goal.Id)
            .ToListAsync(cancellationToken);
        if (privateGoalIds.Count > 0)
            items.AddRange([LiveItem.GoalList, .. privateGoalIds.Select(id => new LiveItem(LiveItemKind.Goal, id)), .. await GoalsAroundAsync(db, privateGoalIds, cancellationToken)]);

        items.AddRange(await ReachOfListingsAsync(db, new ListingReach(privateProjectIds, privatePortfolioIds, []), cancellationToken));
        items.AddRange(await CalendarsOfProjectsAsync(db, privateProjectIds, cancellationToken));
        return items;
    }

    /// <summary>
    ///     The portfolios listing <c>ProjectIds</c>, whose pages show those projects, the projects <c>PortfolioIds</c> list, whose Overviews show those portfolios,
    ///     every portfolio above those portfolios and <c>ShownPortfolioIds</c> at any depth, whose pages roll them up, the goals those projects and portfolios are connected to, and the projects listing a task that waits
    ///     on one <c>ProjectIds</c> list, whose Timelines show it to those who may read it, and the runs of Rules on a task <c>ProjectIds</c> list.
    /// </summary>
    private async Task<IReadOnlyList<LiveItem>> ReachOfListingsAsync(HasanaDbContext db, ListingReach listings, CancellationToken cancellationToken)
    {
        if (listings.ProjectIds.Count == 0 && listings.PortfolioIds.Count == 0 && listings.ShownPortfolioIds.Count == 0)
            return [];

        long[] portfolioIds = listings.PortfolioIds.ToArray();
        ListedIn listed = new(listings.ProjectIds.ToArray(), [.. portfolioIds, .. listings.ShownPortfolioIds]);
        List<long> pageIds = await PortfoliosListingAsync(db, listed, cancellationToken);
        List<long> listedIds = portfolioIds.Length == 0 ? [] : await db.PortfolioItems.AsNoTracking().IgnoreQueryFilters()
            .Where(item => item.ProjectId != null && portfolioIds.Contains(item.PortfolioId)).Select(item => item.ProjectId!.Value).ToListAsync(cancellationToken);
        return
        [
            .. pageIds.Select(id => new LiveItem(LiveItemKind.Portfolio, id)),
            .. listedIds.Select(id => new LiveItem(LiveItemKind.Project, id)),
            .. await ProjectsWaitingOnAsync(db, listed.ProjectIds, cancellationToken),
            .. await RuleRunsInAsync(db, listed.ProjectIds, cancellationToken),
            .. await GoalsConnectedToAsync(db, listed, cancellationToken),
        ];
    }

    /// <summary>The goals counting the Milestones of the project of <paramref name="tasks" />, when one of the tasks, deleted or not, is a Milestone.</summary>
    private static async Task<IReadOnlyList<LiveItem>> GoalsCountingAsync(HasanaDbContext db, TaskReach tasks, CancellationToken cancellationToken) =>
        await db.Tasks.AsNoTracking().IgnoreQueryFilters().AnyAsync(task => tasks.TaskIds.Contains(task.Id) && task.IsMilestone, cancellationToken)
            ? await GoalsConnectedToAsync(db, new ListedIn([tasks.ProjectId], []), cancellationToken)
            : [];

    /// <summary>The goals the projects and portfolios of <paramref name="listed" /> are connected to, deleted projects included, and every goal above those, whose progress may count theirs.</summary>
    private static async Task<IReadOnlyList<LiveItem>> GoalsConnectedToAsync(HasanaDbContext db, ListedIn listed, CancellationToken cancellationToken)
    {
        long[] projectIds = listed.ProjectIds;
        long[] portfolioIds = listed.PortfolioIds;
        if (projectIds.Length == 0 && portfolioIds.Length == 0)
            return [];

        long[] goalIds = await db.GoalConnections.AsNoTracking().IgnoreQueryFilters()
            .Where(connection => (connection.ProjectId != null && projectIds.Contains(connection.ProjectId.Value)) || (connection.PortfolioId != null && portfolioIds.Contains(connection.PortfolioId.Value)))
            .Select(connection => connection.GoalId).Distinct().ToArrayAsync(cancellationToken);
        return await GoalsUpFromAsync(db, goalIds, cancellationToken);
    }

    /// <summary>The goals with <paramref name="goalIds" /> and every goal above them, whose progress may count theirs, and the goals directly under them, whose pages name them.</summary>
    private static async Task<IReadOnlyList<LiveItem>> GoalsAroundAsync(HasanaDbContext db, IReadOnlyCollection<long> goalIds, CancellationToken cancellationToken)
    {
        if (goalIds.Count == 0)
            return [];

        long[] changedIds = goalIds.ToArray();
        List<long> underIds = await db.GoalConnections.AsNoTracking().IgnoreQueryFilters().Where(connection => changedIds.Contains(connection.GoalId) && connection.SubgoalId != null)
            .Select(connection => connection.SubgoalId!.Value).ToListAsync(cancellationToken);
        return [.. await GoalsUpFromAsync(db, changedIds, cancellationToken), .. underIds.Select(id => new LiveItem(LiveItemKind.Goal, id))];
    }

    /// <summary>The imported goals with <paramref name="goalIds" />, every goal above them at any depth and the goals directly under them.</summary>
    private static async Task<IReadOnlyList<LiveItem>> GoalsAroundImportedAsync(HasanaDbContext db, IQueryable<long> goalIds, CancellationToken cancellationToken)
    {
        IQueryable<GoalConnection> nested = db.GoalConnections.AsNoTracking().IgnoreQueryFilters().Where(connection => connection.SubgoalId != null);
        List<long> aroundIds = await goalIds.Concat(nested.Where(connection => goalIds.Contains(connection.GoalId)).Select(connection => connection.SubgoalId!.Value)).Distinct().ToListAsync(cancellationToken);
        long[] outsideAboveIds = await nested.Where(connection => goalIds.Contains(connection.SubgoalId!.Value) && !goalIds.Contains(connection.GoalId))
            .Select(connection => connection.GoalId).Distinct().ToArrayAsync(cancellationToken);
        return [.. aroundIds.Select(id => new LiveItem(LiveItemKind.Goal, id)), .. await GoalsUpFromAsync(db, outsideAboveIds, cancellationToken)];
    }

    /// <summary>The lists of goals, the goals with <paramref name="goalIds" /> and every goal above them at any depth, and what shows any of them.</summary>
    private static async Task<IReadOnlyList<LiveItem>> GoalsUpFromAsync(HasanaDbContext db, long[] goalIds, CancellationToken cancellationToken)
    {
        if (goalIds.Length == 0)
            return [];

        List<long> reachedIds = await db.Database.SqlQuery<long>($"""
            WITH RECURSIVE above(id) AS (
                SELECT unnest({goalIds})
                UNION
                SELECT connection.goal_id FROM goal_connections connection JOIN above ON connection.subgoal_id = above.id)
            SELECT id AS "Value" FROM above
            """).ToListAsync(cancellationToken);
        return [LiveItem.GoalList, .. reachedIds.Select(id => new LiveItem(LiveItemKind.Goal, id)), .. await ShowingGoalsAsync(db, reachedIds, cancellationToken)];
    }

    /// <summary>The projects and portfolios connected to the goals with <paramref name="goalIds" />, and the portfolios listing those at any depth, whose pages show the goals.</summary>
    private static async Task<IReadOnlyList<LiveItem>> ShowingGoalsAsync(HasanaDbContext db, List<long> goalIds, CancellationToken cancellationToken)
    {
        List<GoalConnection> connections = await db.GoalConnections.AsNoTracking().IgnoreQueryFilters()
            .Where(connection => goalIds.Contains(connection.GoalId) && connection.SubgoalId == null).ToListAsync(cancellationToken);
        if (connections.Count == 0)
            return [];

        ListedIn shown = new(connections.Select(connection => connection.ProjectId).OfType<long>().Distinct().ToArray(), connections.Select(connection => connection.PortfolioId).OfType<long>().Distinct().ToArray());
        return
        [
            .. shown.ProjectIds.Select(id => new LiveItem(LiveItemKind.Project, id)),
            .. (await PortfoliosListingAsync(db, shown, cancellationToken)).Select(id => new LiveItem(LiveItemKind.Portfolio, id)),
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

    /// <summary>The runs of Rules on a task the projects with <paramref name="projectIds" /> list.</summary>
    private async Task<IReadOnlyList<LiveItem>> RuleRunsInAsync(HasanaDbContext db, long[] projectIds, CancellationToken cancellationToken)
    {
        if (projectIds.Length == 0)
            return [];

        IQueryable<long> listedIds = db.TaskListings().Where(listing => projectIds.Contains(listing.ProjectId)).Select(listing => listing.TaskId);
        return await RuleRunsAsync(db.RuleRuns.Where(run => listedIds.Contains(run.TaskId)), cancellationToken);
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

    /// <summary>The projects whose Offered forms changed, and those that reach an Intake only when they have one.</summary>
    private sealed record OfferReach(IReadOnlyCollection<long> OfferingProjectIds, IReadOnlyCollection<long> ProjectIds);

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

    /// <summary>Who tasks show on: their assignees, their reviewers and deciders, the teams asked to route them and their Assignee teams.</summary>
    private sealed record TaskPeople(IReadOnlyList<long> AssigneeIds, IReadOnlyList<long> AnswererIds, IReadOnlyList<long> RoutingTeamIds, IReadOnlyCollection<long> AssigneeTeamIds);

    /// <summary>One person or team id returned by the combined task-people query.</summary>
    private sealed record TaskPersonRow(int Kind, long Id);

    /// <summary>The items of one kind that belong to teams, each named by its team's id.</summary>
    private sealed record TeamItems(LiveItemKind Kind, IReadOnlyCollection<long> TeamIds);
}
