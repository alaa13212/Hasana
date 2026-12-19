using Hasana.Domain.Reviews;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Finds the rounds that decided a Decision request.</summary>
internal static class DecisionQueryExtensions
{
    /// <summary>
    ///     The deciding rounds on the tasks the <paramref name="scope" /> may read that the project lists, and on their subtasks at any depth.
    /// </summary>
    public static IQueryable<DecisionRound> ProjectDecisionRounds(this HasanaDbContext db, ReadScope scope, long projectId)
    {
        IQueryable<long> listedIds = db.TaskHomes.Where(home => home.ProjectId == projectId).Select(home => home.TaskId);
        IQueryable<long> readableIds = db.Tasks.Where(scope.Tasks)
            .Where(task => listedIds.Contains(task.Id) || task.Ancestors.Any(above => listedIds.Contains(above.AncestorId)))
            .Select(task => task.Id);
        return db.DecisionRounds.Where(round =>
            (round.Outcome == DecisionOutcome.OptionPicked || round.Outcome == DecisionOutcome.Answered || round.Outcome == DecisionOutcome.Declined)
            && readableIds.Contains(round.Request.TaskId));
    }
}
