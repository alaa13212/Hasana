using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Finds tasks stalled by people who cannot answer now.</summary>
internal static class StalledTaskQueryExtensions
{
    /// <summary>The open tasks with a review that asks a deactivated person or the assignee, or a decision that asks a deactivated person, whose Author is deactivated: every one the leads have the move on, and reviews that are not stalled.</summary>
    public static IQueryable<TaskItem> PossiblyLeftToLeads(this IQueryable<TaskItem> tasks) => tasks.Where(task => task.ClosedAt == null
        && (task.Review!.Deliverables.Any(deliverable => deliverable.Reviewers.Any(reviewer => reviewer.Person.DeactivatedAt != null || reviewer.PersonId == task.AssigneeId)
                                                        && deliverable.Rounds.Any(round => round.EndedAt == null && round.Author.DeactivatedAt != null))
            || task.DecisionRequests.Any(request => request.Rounds.Any(round => round.EndedAt == null && round.Outcome == null && round.Decider!.DeactivatedAt != null && round.Author.DeactivatedAt != null))));
}
