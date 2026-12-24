using Hasana.Application.Filtering;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Views;

internal sealed class StaleConditions(HasanaDbContext db) : IStaleConditions
{
    public Task MarkAsync(FilterGroup? filter, long? projectId, CancellationToken cancellationToken) =>
        MarkAsync(filter, new Holders(
            type => db.NamedThings(type, new ThingBounds(null, projectId)).Select(thing => thing.Id),
            db.CustomFields.Where(field => !field.IsOffList && (projectId == null || field.ProjectId == projectId)).Select(field => new HeldField { Name = field.Name, Kind = field.Kind })), cancellationToken);

    public Task MarkInTemplateAsync(IEnumerable<FilterGroup> filters, long templateId, CancellationToken cancellationToken) =>
        MarkAsync(new FilterGroup { Groups = filters.ToList() }, new Holders(
            type => type switch
            {
                FilterValueType.Section => db.ProjectTemplateSections.Where(section => section.ProjectTemplateId == templateId).Select(section => section.Id),
                FilterValueType.Tag => db.ProjectTemplateTags.Where(tag => tag.ProjectTemplateId == templateId).Select(tag => tag.TagId),
                FilterValueType.Task => db.Tasks.Where(_ => false).Select(task => task.Id),
                _ => db.NamedThings(type, new ThingBounds(null, null)).Select(thing => thing.Id),
            },
            db.ProjectTemplateFields.Where(field => field.ProjectTemplateId == templateId).Select(field => new HeldField { Name = field.Name, Kind = field.Kind })), cancellationToken);

    private static async Task MarkAsync(FilterGroup? filter, Holders holders, CancellationToken cancellationToken)
    {
        if (filter is null)
            return;

        List<FilterCondition> conditions = filter.AllConditions().ToList();
        Dictionary<FilterValueType, HashSet<long>> live = new();
        foreach (FilterValueType type in FilterFields.NamedTypes)
            live[type] = await LiveIdsAsync(holders.IdsOf(type), filter.NamedIds(type), cancellationToken);

        Live found = new(live, await LiveFieldsAsync(conditions, holders.Fields, cancellationToken));
        foreach (FilterCondition condition in conditions)
            condition.IsUnavailable = IsGone(condition, found);
    }

    private static bool IsGone(FilterCondition condition, Live found)
    {
        if (condition.Field == FilterField.CustomField)
            return condition.CustomKind is not { } kind || !found.Fields.Contains(new FieldKey(condition.CustomName?.ToLowerInvariant() ?? string.Empty, kind));

        return found.Ids.TryGetValue(FilterFields.ShapeOf(condition).ValueType, out HashSet<long>? ids) && condition.NamedIds().Any(id => !ids.Contains(id));
    }

    private static async Task<HashSet<long>> LiveIdsAsync(IQueryable<long> existing, List<long> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
            return [];

        return (await existing.Where(id => ids.Contains(id)).Distinct().ToListAsync(cancellationToken)).ToHashSet();
    }

    private static async Task<HashSet<FieldKey>> LiveFieldsAsync(List<FilterCondition> conditions, IQueryable<HeldField> fields, CancellationToken cancellationToken)
    {
        List<string> names = conditions.Where(condition => condition.Field == FilterField.CustomField && condition.CustomName is not null)
            .Select(condition => condition.CustomName!.ToLowerInvariant())
            .Distinct()
            .ToList();
        if (names.Count == 0)
            return [];

        return (await fields
            .Where(field => names.Contains(field.Name.ToLower()))
            .Select(field => new FieldKey(field.Name.ToLower(), field.Kind))
            .Distinct()
            .ToListAsync(cancellationToken)).ToHashSet();
    }

    /// <summary>A Custom field's name, lower-cased, and kind.</summary>
    private sealed record FieldKey(string Name, CustomFieldKind Kind);

    /// <summary>A Custom field as the database reads it.</summary>
    private sealed class HeldField
    {
        public string Name { get; init; } = string.Empty;

        public CustomFieldKind Kind { get; init; }
    }

    /// <summary>What a filter may name: the ids of the things there are of a type, and the Custom fields.</summary>
    private readonly record struct Holders(Func<FilterValueType, IQueryable<long>> IdsOf, IQueryable<HeldField> Fields);

    /// <summary>What still exists: the ids of each kind of thing and the Custom fields.</summary>
    private readonly record struct Live(Dictionary<FilterValueType, HashSet<long>> Ids, HashSet<FieldKey> Fields);
}
