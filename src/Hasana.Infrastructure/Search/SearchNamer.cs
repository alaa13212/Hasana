using Hasana.Application.Filtering;
using Hasana.Application.Search;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Search;

internal sealed class SearchNamer(HasanaDbContext db) : ISearchNamer
{
    public async Task<SearchNames> NameAsync(SearchNameForm form, ReadScope scope, CancellationToken cancellationToken)
    {
        List<SearchName> names = new();
        foreach (FilterValueType type in FilterFields.NamedTypes)
        {
            List<long> ids = IdsOf(form, type);
            Dictionary<long, string> found = ids.Count == 0 ? new Dictionary<long, string>() : await FindAsync(new Wanted(type, ids), scope, cancellationToken);
            names.AddRange(SearchName.ListOf(type, new SearchNameReadout(ids, found)));
        }

        return new SearchNames(names);
    }

    private static List<long> IdsOf(SearchNameForm form, FilterValueType type)
    {
        List<long> ids = form.MoreFilters.Prepend(form.Where).OfType<FilterGroup>().SelectMany(filter => filter.NamedIds(type)).Distinct().ToList();
        if (form.Scope is { } place && place.ValueType == type && !ids.Contains(place.Id))
            ids.Add(place.Id);

        return ids.Union(form.Report?.NamedIds(type) ?? []).ToList();
    }

    private async Task<Dictionary<long, string>> FindAsync(Wanted wanted, ReadScope scope, CancellationToken cancellationToken)
    {
        (FilterValueType type, List<long> ids) = wanted;
        return await db.NamedThings(type, new ThingBounds(scope, null)).Where(thing => ids.Contains(thing.Id)).ToDictionaryAsync(thing => thing.Id, thing => thing.Name, cancellationToken);
    }

    /// <summary>The ids to name, all of one type.</summary>
    private readonly record struct Wanted(FilterValueType Type, List<long> Ids);
}
