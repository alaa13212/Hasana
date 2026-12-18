using Hasana.Application.Filtering;
using Hasana.Application.Search;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Search;

/// <summary>Names the people, teams, projects, sections and tags a filter and scope point at, as far as the searcher may read them.</summary>
internal sealed class SearchNamer(HasanaDbContext db)
{
    private static readonly FilterValueType[] NAMED_TYPES = [FilterValueType.Person, FilterValueType.Team, FilterValueType.Project, FilterValueType.Section, FilterValueType.Tag];

    /// <summary>One <see cref="SearchName" /> for each thing the filter and scope point at; its name is null when it is gone or <paramref name="scope" /> may not read it.</summary>
    public async Task<SearchNames> NameAsync(SearchNameForm form, ReadScope scope, CancellationToken cancellationToken)
    {
        List<SearchName> names = new();
        foreach (FilterValueType type in NAMED_TYPES)
        {
            List<long> ids = IdsOf(form, type);
            Dictionary<long, string> found = ids.Count == 0 ? new Dictionary<long, string>() : await FindAsync(new Wanted(type, ids), scope, cancellationToken);
            names.AddRange(ids.Select(id => new SearchName(type, id, found.GetValueOrDefault(id))));
        }

        return new SearchNames(names);
    }

    private static List<long> IdsOf(SearchNameForm form, FilterValueType type)
    {
        List<long> ids = (form.Where?.AllConditions() ?? [])
            .Where(condition => condition.Field != FilterField.CustomField && FilterFields.ShapeOf(condition).ValueType == type)
            .SelectMany(condition => condition.NamedIds())
            .ToList();
        if (form.Scope is { } place && ScopeTypeOf(place) == type)
            ids.Add(place.Id);

        return ids.Distinct().ToList();
    }

    private static FilterValueType ScopeTypeOf(SearchScope place) => place.Kind == SearchScopeKind.Project ? FilterValueType.Project : FilterValueType.Team;

    private async Task<Dictionary<long, string>> FindAsync(Wanted wanted, ReadScope scope, CancellationToken cancellationToken)
    {
        (FilterValueType type, List<long> ids) = wanted;
        IQueryable<long> readable = db.Projects.Where(scope.Projects).Select(project => project.Id);
        IQueryable<NameRow> named = type switch
        {
            FilterValueType.Person => db.People.Where(person => person.DeactivatedAt == null && ids.Contains(person.Id)).Select(person => new NameRow(person.Id, person.Name)),
            FilterValueType.Team => db.Teams.Where(team => ids.Contains(team.Id)).Select(team => new NameRow(team.Id, team.Name)),
            FilterValueType.Project => db.Projects.Where(scope.Projects).Where(project => ids.Contains(project.Id)).Select(project => new NameRow(project.Id, project.Name)),
            FilterValueType.Section => db.Sections.Where(section => ids.Contains(section.Id) && readable.Contains(section.ProjectId)).Select(section => new NameRow(section.Id, section.Name)),
            _ => db.Tags.Where(tag => ids.Contains(tag.Id) && tag.Listings.Any(listing => readable.Contains(listing.ProjectId))).Select(tag => new NameRow(tag.Id, tag.Name)),
        };
        return await named.ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken);
    }

    /// <summary>The id and name of one thing found.</summary>
    private sealed record NameRow(long Id, string Name);

    /// <summary>The ids to name, all of one type.</summary>
    private readonly record struct Wanted(FilterValueType Type, List<long> Ids);
}
