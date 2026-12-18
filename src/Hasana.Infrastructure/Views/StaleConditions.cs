using Hasana.Application.Filtering;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Views;

internal sealed class StaleConditions(HasanaDbContext db) : IStaleConditions
{
    private static readonly FilterValueType[] NAMED_TYPES = [FilterValueType.Person, FilterValueType.Team, FilterValueType.Project, FilterValueType.Section, FilterValueType.Tag];

    public async Task MarkAsync(FilterGroup? filter, long? projectId, CancellationToken cancellationToken)
    {
        if (filter is null)
            return;

        List<FilterCondition> conditions = All(filter).ToList();
        Dictionary<FilterValueType, HashSet<long>> live = new();
        foreach (FilterValueType type in NAMED_TYPES)
            live[type] = await LiveIdsAsync(new Wanted(type, IdsOf(conditions, type)), projectId, cancellationToken);

        Live found = new(live, await LiveFieldsAsync(conditions, projectId, cancellationToken));
        foreach (FilterCondition condition in conditions)
            condition.IsUnavailable = IsGone(condition, found);
    }

    private static bool IsGone(FilterCondition condition, Live found)
    {
        if (condition.Field == FilterField.CustomField)
            return condition.CustomKind is not { } kind || !found.Fields.Contains(new FieldKey(condition.CustomName?.ToLowerInvariant() ?? string.Empty, kind));

        return found.Ids.TryGetValue(FilterFields.ShapeOf(condition).ValueType, out HashSet<long>? ids) && NamedIds(condition).Any(id => !ids.Contains(id));
    }

    private static IEnumerable<FilterCondition> All(FilterGroup group) => group.Conditions.Concat(group.Groups.SelectMany(All));

    private static List<long> NamedIds(FilterCondition condition) => condition.Values
        .Where(value => value != FilterValues.ME)
        .Select(value => long.TryParse(value, out long id) ? id : 0)
        .ToList();

    private static List<long> IdsOf(List<FilterCondition> conditions, FilterValueType type) => conditions
        .Where(condition => condition.Field != FilterField.CustomField && FilterFields.ShapeOf(condition).ValueType == type)
        .SelectMany(NamedIds)
        .Distinct()
        .ToList();

    private async Task<HashSet<long>> LiveIdsAsync(Wanted wanted, long? projectId, CancellationToken cancellationToken)
    {
        (FilterValueType type, List<long> ids) = wanted;
        if (ids.Count == 0)
            return [];

        IQueryable<long> existing = type switch
        {
            FilterValueType.Person => db.People.Where(person => person.DeactivatedAt == null).Select(person => person.Id),
            FilterValueType.Team => db.Teams.Select(team => team.Id),
            FilterValueType.Project => db.Projects.Select(project => project.Id),
            FilterValueType.Section => db.Sections.Select(section => section.Id),
            _ => db.ProjectTags.Where(listing => projectId == null || listing.ProjectId == projectId).Select(listing => listing.TagId),
        };
        return (await existing.Where(id => ids.Contains(id)).Distinct().ToListAsync(cancellationToken)).ToHashSet();
    }

    private async Task<HashSet<FieldKey>> LiveFieldsAsync(List<FilterCondition> conditions, long? projectId, CancellationToken cancellationToken)
    {
        List<string> names = conditions.Where(condition => condition.Field == FilterField.CustomField && condition.CustomName is not null)
            .Select(condition => condition.CustomName!.ToLowerInvariant())
            .Distinct()
            .ToList();
        if (names.Count == 0)
            return [];

        return (await db.CustomFields
            .Where(field => !field.IsOffList && (projectId == null || field.ProjectId == projectId) && names.Contains(field.Name.ToLower()))
            .Select(field => new FieldKey(field.Name.ToLower(), field.Kind))
            .Distinct()
            .ToListAsync(cancellationToken)).ToHashSet();
    }

    /// <summary>A Custom field's name, lower-cased, and kind.</summary>
    private sealed record FieldKey(string Name, CustomFieldKind Kind);

    /// <summary>What still exists: the ids of each kind of thing and the Custom fields.</summary>
    private readonly record struct Live(Dictionary<FilterValueType, HashSet<long>> Ids, HashSet<FieldKey> Fields);

    /// <summary>The ids a filter names of one kind of thing.</summary>
    private readonly record struct Wanted(FilterValueType Type, List<long> Ids);
}
