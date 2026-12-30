using Hasana.Application.Projects;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Reads the entries of Project activity to show them.</summary>
internal static class ProjectActivityQueryExtensions
{
    /// <summary>The entries with the people and the Rule that <see cref="ReadViewsAsync" /> needs loaded.</summary>
    public static IQueryable<ProjectActivity> IncludeNamed(this IQueryable<ProjectActivity> entries) =>
        entries.Include(entry => entry.Actor).Include(entry => entry.FromOwner).Include(entry => entry.ToOwner).Include(entry => entry.RolePerson).Include(entry => entry.Rule);

    /// <summary>The views by id of <paramref name="entries" />, all of projects that <paramref name="scope" /> may read, as <see cref="IncludeNamed" /> loads them.</summary>
    public static async Task<IReadOnlyDictionary<long, ProjectActivityView>> ReadViewsAsync(this HasanaDbContext db, IReadOnlyCollection<ProjectActivity> entries, ReadScope scope, CancellationToken cancellationToken)
    {
        long[] described = entries.Where(entry => entry.Kind == ProjectActivityKind.DescriptionChanged).Select(entry => entry.Id).ToArray();
        Dictionary<long, long> revisions = described.Length == 0
            ? []
            : await db.ProjectDescriptionRevisions.AsNoTracking().Where(revision => described.Contains(revision.ActivityId))
                .ToDictionaryAsync(revision => revision.ActivityId, revision => revision.Id, cancellationToken);
        IReadOnlySet<long> rules = await db.ReadKnownRulesAsync(scope, entries.Select(entry => entry.RuleId), cancellationToken);
        return entries.ToDictionary(entry => entry.Id, entry => ProjectActivityView.From(entry,
            new ProjectActivityReadout(revisions.TryGetValue(entry.Id, out long revisionId) ? revisionId : null, entry.RuleId is { } ruleId && rules.Contains(ruleId))));
    }
}
