using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Finds the rounds that decided a Decision request, the Recorded decisions a reader may read, and the projects they may read among those of superseding decisions.</summary>
internal static class DecisionQueryExtensions
{
    /// <summary>
    ///     The deciding rounds on the tasks the <paramref name="scope" /> may read that the project lists, and on their subtasks at any depth.
    /// </summary>
    public static IQueryable<DecisionRound> ProjectDecisionRounds(this HasanaDbContext db, ReadScope scope, long projectId)
    {
        IQueryable<long> listedIds = db.TaskListings().Where(listing => listing.ProjectId == projectId).Select(listing => listing.TaskId);
        IQueryable<long> readableIds = db.Tasks.Where(scope.Tasks).Where(task => listedIds.Contains(task.Id)).Select(task => task.Id);
        return db.DecisionRounds.Where(round =>
            round.Outcome != null && DecisionRound.DECIDING_OUTCOMES.Contains(round.Outcome.Value) && readableIds.Contains(round.Request.TaskId));
    }

    /// <summary>The Recorded decisions on projects the <paramref name="scope" /> may read.</summary>
    public static IQueryable<RecordedDecision> ReadableRecordedDecisions(this HasanaDbContext db, ReadScope scope)
    {
        IQueryable<long> readableIds = db.Projects.Where(scope.Projects).Select(project => project.Id);
        return db.RecordedDecisions.Where(decision => readableIds.Contains(decision.ProjectId));
    }

    /// <summary>The ids of the projects the <paramref name="scope" /> may read among those of the Recorded decisions that supersede <paramref name="requests" />, read with them.</summary>
    public static async Task<IReadOnlySet<long>> ReadableSupersedingProjectsAsync(this HasanaDbContext db, ReadScope scope, IEnumerable<DecisionRequest> requests, CancellationToken cancellationToken)
    {
        long[] projectIds = requests.SelectMany(request => request.SupersededBy).Select(link => link.Decision.ProjectId).Distinct().ToArray();
        return projectIds.Length == 0
            ? new HashSet<long>()
            : (await db.Projects.Where(scope.Projects).Where(project => projectIds.Contains(project.Id)).Select(project => project.Id).ToListAsync(cancellationToken)).ToHashSet();
    }

    /// <summary>The <paramref name="decisions" /> read with their deciders, who withdrew them and the decisions that supersede them, as a summary shows them.</summary>
    public static IQueryable<RecordedDecision> ForSummary(this IQueryable<RecordedDecision> decisions) =>
        decisions.Include(decision => decision.Deciders).ThenInclude(decider => decider.Person).Include(decision => decision.WithdrawnBy).IncludeSuperseding();
}
