using Hasana.Application.Capacity;
using Hasana.Domain.Capacity;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Which Weekly capacity applies: a member's override, else the Organisation default, else the built-in one.</summary>
internal static class WeeklyCapacityExtensions
{
    /// <summary>The default of each of <paramref name="measures" />.</summary>
    public static async Task<List<WeeklyCapacityLine>> ReadWeeklyCapacityDefaultsAsync(this HasanaDbContext db, IReadOnlyList<WeeklyCapacityMeasure> measures, CancellationToken cancellationToken)
    {
        List<WeeklyCapacityDefault> defaults = await db.WeeklyCapacityDefaults.AsNoTracking().ToListAsync(cancellationToken);
        return measures
            .Select(measure => new WeeklyCapacityLine(measure, defaults.FirstOrDefault(stored => stored.Measure.IsSameAs(measure))?.Value ?? measure.BuiltInDefault, null))
            .ToList();
    }

    /// <summary>The Weekly capacity of <paramref name="measures" /> of each person <paramref name="personIds" /> selects, by person id.</summary>
    public static async Task<IReadOnlyList<MemberWeeklyCapacities>> ReadWeeklyCapacitiesAsync(this HasanaDbContext db, IReadOnlyList<WeeklyCapacityMeasure> measures, IQueryable<long> personIds,
        CancellationToken cancellationToken)
    {
        List<WeeklyCapacityLine> defaults = await db.ReadWeeklyCapacityDefaultsAsync(measures, cancellationToken);
        List<long> ids = await personIds.OrderBy(id => id).ToListAsync(cancellationToken);
        ILookup<long, WeeklyCapacityOverride> overrides = (await db.WeeklyCapacityOverrides.AsNoTracking()
            .Where(capacity => personIds.Contains(capacity.PersonId))
            .ToListAsync(cancellationToken)).ToLookup(capacity => capacity.PersonId);
        return ids.Select(personId => new MemberWeeklyCapacities(personId, defaults
            .Select(line => line with { Override = overrides[personId].FirstOrDefault(capacity => capacity.Measure.IsSameAs(line.Measure))?.Value })
            .ToList())).ToList();
    }
}
