using System.Linq.Expressions;
using Hasana.Domain.Rules;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class RuleQueryExtensions
{
    /// <summary>The Rules nobody deleted.</summary>
    public static IQueryable<Rule> Standing(this IQueryable<Rule> rules) => rules.Where(rule => rule.RemovedAt == null);

    /// <summary>The Rules that run: switched on, in a project that is not completed.</summary>
    public static IQueryable<Rule> Running(this IQueryable<Rule> rules) => rules.Standing().Where(rule => rule.IsOn && rule.Project.CompletedAt == null);

    /// <summary>
    ///     Whether a Rule is about the task with <paramref name="taskId" />: its project lists the task itself or, for a Rule that runs on subtasks, a task above it.
    /// </summary>
    public static Expression<Func<Rule, bool>> IsForTask(this HasanaDbContext db, long taskId)
    {
        IQueryable<TaskListing> listings = db.TaskListings();
        return rule => db.TaskHomes.Any(home => home.TaskId == taskId && home.ProjectId == rule.ProjectId)
                       || rule.CanRunOnSubtasks && listings.Any(listing => listing.TaskId == taskId && listing.ProjectId == rule.ProjectId);
    }

    /// <summary>Those of the Rules with <paramref name="ruleIds" /> whose project the reader with <paramref name="scope" /> may read, deleted Rules too.</summary>
    public static async Task<IReadOnlySet<long>> ReadKnownRulesAsync(this HasanaDbContext db, ReadScope scope, IEnumerable<long?> ruleIds, CancellationToken cancellationToken)
    {
        long[] ids = ruleIds.OfType<long>().Distinct().ToArray();
        if (ids.Length == 0)
            return new HashSet<long>();

        IQueryable<long> readable = db.Projects.Where(scope.Projects).Select(project => project.Id);
        return (await db.Rules.Where(rule => ids.Contains(rule.Id) && readable.Contains(rule.ProjectId)).Select(rule => rule.Id).ToListAsync(cancellationToken)).ToHashSet();
    }
}
