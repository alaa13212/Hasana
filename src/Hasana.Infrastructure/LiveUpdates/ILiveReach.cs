using Hasana.Application.LiveUpdates;
using Hasana.Domain.Rules;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Tasks;

namespace Hasana.Infrastructure.LiveUpdates;

/// <summary>Finds which live-update items a change reaches and publishes them once its transaction commits.</summary>
internal interface ILiveReach
{
    /// <summary>Captures the pending entity changes in <paramref name="db" /> before a save.</summary>
    void CaptureSave(HasanaDbContext db);

    /// <summary>Records the live-update items reached by the captured changes once the save has populated database-generated keys.</summary>
    Task RecordSaveAsync(HasanaDbContext db, CancellationToken cancellationToken);

    /// <summary>Resolves the changes gathered during an open transaction before it commits.</summary>
    Task ResolvePendingAsync(HasanaDbContext db, CancellationToken cancellationToken);

    /// <summary>Forgets the captured changes, for a save that failed.</summary>
    void ForgetSave();

    /// <summary>The items reached when access to <paramref name="projectId" /> changes: the project list, the project, the portfolios listing it, the goals it is connected to, the calendars and My Tasks that show a task it lists and, when it has an Offered form, the Intake of the team that owns it.</summary>
    Task<IReadOnlyList<LiveItem>> ProjectAccessAsync(HasanaDbContext db, long projectId, CancellationToken cancellationToken);

    /// <summary>The items reached when a task and its descendants are handed over to another owning project, the goals counting a Milestone among them and the calendars and My Tasks that show them included.</summary>
    Task<IReadOnlyList<LiveItem>> ReachOfHandOverAsync(HasanaDbContext db, HandOver handOver, CancellationToken cancellationToken);

    /// <summary>
    ///     Records what a membership or tree change on <paramref name="teamId" /> reaches: the lists, private project, portfolio and goal items, the portfolios, goals
    ///     and Overviews that list or show those, the calendars and My Tasks that show a task of those projects, the Workloads and calendars of the team and of those above it, and those of the portfolios showing those portfolios or work
    ///     assigned in the team.
    /// </summary>
    Task RecordTeamAsync(HasanaDbContext db, long teamId, CancellationToken cancellationToken);

    /// <summary>Records the Workloads a change of Weekly capacity reaches: those showing <paramref name="personId" />, or every one when it is null.</summary>
    Task RecordCapacityAsync(HasanaDbContext db, long? personId, CancellationToken cancellationToken);

    /// <summary>Records <paramref name="items" /> for the open transaction on <paramref name="db" />, or publishes them now when none is open.</summary>
    void Record(HasanaDbContext db, IEnumerable<LiveItem> items);

    /// <summary>
    ///     The tasks, every project that lists or owns them, the Intake of every team they are assigned to, the Workloads and calendars of that team and those above it
    ///     and those of the portfolios showing them or their assignees, and the goals counting a Milestone among them, as live-update items, deleted ones included.
    /// </summary>
    Task<IReadOnlyList<LiveItem>> ReachOfTasksAsync(HasanaDbContext db, TaskReach tasks, CancellationToken cancellationToken);

    /// <summary>
    ///     The items reached when the projects, portfolios and tasks of <paramref name="imported" /> go: the import, the lists, each project and portfolio, the goals
    ///     they are connected to, the Intakes, Workloads, calendars and My Tasks that show the tasks, and the Inboxes with items about them; only the import when nothing goes.
    /// </summary>
    Task<IReadOnlyList<LiveItem>> ReachOfImportedAsync(HasanaDbContext db, ImportedReach imported, CancellationToken cancellationToken);

    /// <summary>Every project that lists one of the tasks with <paramref name="taskIds" /> or a task above it, as live-update items, deleted ones included.</summary>
    Task<IReadOnlyList<LiveItem>> ProjectsListingAsync(HasanaDbContext db, IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken);

    /// <summary>The runs of the Rules that <paramref name="runs" /> are of, deleted tasks' included, as live-update items.</summary>
    Task<IReadOnlyList<LiveItem>> RuleRunsAsync(IQueryable<RuleRun> runs, CancellationToken cancellationToken);

    /// <summary>Drops any items buffered for an uncommitted transaction.</summary>
    void Clear();

    /// <summary>Publishes the items buffered for the transaction that just committed, and clears the buffer.</summary>
    void PublishCommitted();
}
