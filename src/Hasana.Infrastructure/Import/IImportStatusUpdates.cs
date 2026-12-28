using Hasana.Domain.Goals;

namespace Hasana.Infrastructure.Import;

/// <summary>Brings the status updates of a crawled project or goal into Hasana, with their likes.</summary>
internal interface IImportStatusUpdates
{
    /// <summary>
    ///     Adds the status updates among <paramref name="facts" /> to the saved Delivery project of <paramref name="structure" />, with Asana's authors, posting times and likes and the entries of the
    ///     Import report about them; a Backlog takes none. Tells nobody and leaves the project's completion alone.
    /// </summary>
    Task AddAsync(ProjectFacts facts, ProjectStructure structure, CancellationToken cancellationToken);

    /// <summary>The people the authors and likers of <paramref name="posted" /> and those mentioned in them are, made where they are missing; an author or person mentioned whom Asana no longer lists is left out.</summary>
    Task<StatusUpdatePeople> EnsurePeopleAsync(IReadOnlyList<PostedStatusUpdate> posted, CancellationToken cancellationToken);

    /// <summary>
    ///     Adds <paramref name="updates" /> to the goal of <paramref name="arrival" />, unsaved, as <see cref="AddAsync" /> does to a project, and answers the one that closed the goal, which holds the
    ///     goal's final figure: the newest that says its result, else one the import makes, reported, with neither author nor title and not marked as imported; null for an open goal.
    /// </summary>
    GoalStatusUpdate? AddTo(ImportedGoal arrival, PostedGoalUpdates updates);

    /// <summary>Adds the entries of the Import report, unsaved, that say once what the load with the id <paramref name="loadId" /> left out of all the status updates, goals and Task templates it brought in, that it brought in no forms or rules, and that the crawl holds no templates when it was made before Hasana read them.</summary>
    Task ReportLeftOutAsync(long loadId, CancellationToken cancellationToken);
}
