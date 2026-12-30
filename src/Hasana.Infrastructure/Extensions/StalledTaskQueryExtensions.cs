using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Finds tasks stalled by deactivated people.</summary>
internal static class StalledTaskQueryExtensions
{
    /// <summary>The open tasks with a review or decision that asks a deactivated person and whose Author is deactivated too: every one the leads have the move on, and reviews others can still approve.</summary>
    public static IQueryable<TaskItem> PossiblyLeftToLeads(this IQueryable<TaskItem> tasks) => tasks.Where(task => task.ClosedAt == null
        && (task.Review!.Deliverables.Any(deliverable => deliverable.Reviewers.Any(reviewer => reviewer.Person.DeactivatedAt != null)
                                                        && deliverable.Rounds.Any(round => round.EndedAt == null && round.Author.DeactivatedAt != null))
            || task.DecisionRequests.Any(request => request.Rounds.Any(round => round.EndedAt == null && round.Outcome == null && round.Decider!.DeactivatedAt != null && round.Author.DeactivatedAt != null))));
}
