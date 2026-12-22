using Hasana.Domain.Import;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Helpers for queries of the entries of an Import report.</summary>
internal static class ImportReportQueryExtensions
{
    /// <summary>The entries about the whole load first, then those of each project or portfolio by its name, each group by kind and day, those without a day last.</summary>
    public static IQueryable<ImportReportEntry> InReportOrder(this IQueryable<ImportReportEntry> entries) =>
        entries.OrderBy(entry => entry.SourceName).ThenBy(entry => entry.SourceGid).ThenBy(entry => entry.Kind).ThenBy(entry => entry.Date ?? DateOnly.MaxValue).ThenBy(entry => entry.Id);

    /// <summary>The entries that follow <paramref name="last" /> in the order of <see cref="InReportOrder" />.</summary>
    public static IQueryable<ImportReportEntry> After(this IQueryable<ImportReportEntry> entries, ImportReportEntry last)
    {
        DateOnly lastDate = last.Date ?? DateOnly.MaxValue;
        return entries.Where(entry => EF.Functions.GreaterThan(
            ValueTuple.Create(entry.SourceName, entry.SourceGid, entry.Kind, entry.Date ?? DateOnly.MaxValue, entry.Id),
            ValueTuple.Create(last.SourceName, last.SourceGid, last.Kind, lastDate, last.Id)));
    }
}
