using Hasana.Application.Filtering;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Views;

internal sealed class StaleConditions(HasanaDbContext db) : IStaleConditions
{
    public Task MarkAsync(FilterGroup? filter, ThingBounds bounds, CancellationToken cancellationToken)
    {
        IQueryable<long> projects = db.NamedThings(FilterValueType.Project, bounds).Select(project => project.Id);
        long? inProject = bounds.ProjectId;
        IQueryable<CustomField> fields = db.CustomFields.Where(field => !field.IsOffList && (inProject == null || field.ProjectId == inProject) && projects.Contains(field.ProjectId));
        return MarkAsync(filter, new Holders(
            type => db.NamedThings(type, bounds).Select(thing => thing.Id),
            fields.Select(field => new HeldField { Name = field.Name, Kind = field.Kind }))
        {
            Followed = inProject == null ? null : ids => fields.AsNoTracking().Include(field => field.Options).Where(field => ids.Contains(field.Id)).ToListAsync(cancellationToken),
        }, cancellationToken);
    }

    public Task MarkInTemplateAsync(IEnumerable<FilterGroup> filters, TemplateBounds bounds, CancellationToken cancellationToken)
    {
        (ReadScope scope, long templateId) = bounds;
        return MarkAsync(new FilterGroup { Groups = filters.ToList() }, new Holders(
            type => type switch
            {
                FilterValueType.Section => db.ProjectTemplateSections.Where(section => section.ProjectTemplateId == templateId).Select(section => section.Id),
                FilterValueType.Tag => db.ProjectTemplateTags.Where(tag => tag.ProjectTemplateId == templateId).Select(tag => tag.TagId),
                FilterValueType.Task => db.Tasks.Where(_ => false).Select(task => task.Id),
                FilterValueType.Project => db.NamedThings(type, new ThingBounds(scope, null)).Select(thing => thing.Id)
                    .Concat(db.ProjectTemplates.Where(template => template.Id == templateId).Select(_ => ProjectTemplate.NEW_PROJECT_ID)),
                FilterValueType.Form => db.NamedThings(type, new ThingBounds(scope, null)).Select(thing => thing.Id)
                    .Concat(db.ProjectTemplateParts.Where(part => part.ProjectTemplateId == templateId && part.Kind == ProjectTemplatePartKind.Form).Select(part => ProjectTemplatePart.FIRST_FORM_ID + part.Id)),
                _ => db.NamedThings(type, new ThingBounds(scope, null)).Select(thing => thing.Id),
            },
            db.ProjectTemplateFields.Where(field => field.ProjectTemplateId == templateId).Select(field => new HeldField { Name = field.Name, Kind = field.Kind }))
        {
            RoleIds = db.ProjectTemplateRoles.Where(role => role.ProjectTemplateId == templateId).Select(role => role.Id),
            Followed = async ids => (await db.ProjectTemplateFields.AsNoTracking().Include(field => field.Options).Where(field => field.ProjectTemplateId == templateId && ids.Contains(field.Id)).ToListAsync(cancellationToken))
                .Select(field => field.ToCustomField()).ToList(),
        }, cancellationToken);
    }

    private static async Task MarkAsync(FilterGroup? filter, Holders holders, CancellationToken cancellationToken)
    {
        if (filter is null)
            return;

        List<FilterCondition> conditions = filter.AllConditions().ToList();
        Dictionary<FilterValueType, HashSet<long>> live = new();
        foreach (FilterValueType type in FilterFields.NamedTypes)
            live[type] = await LiveIdsAsync(holders.IdsOf(type), filter.NamedIds(type), cancellationToken);

        List<long> namedRoleIds = conditions.SelectMany(condition => condition.NamedRoleIds()).Distinct().ToList();
        Live found = new(live, await LiveFieldsAsync(conditions, holders.Fields, cancellationToken), holders.RoleIds is { } roles ? await LiveIdsAsync(roles, namedRoleIds, cancellationToken) : []);
        List<CustomField> followed = await FollowedFieldsAsync(conditions, holders.Followed);
        foreach (FilterCondition condition in conditions)
        {
            condition.GoneOptions = null;
            if (holders.Followed is not null && condition is { Field: FilterField.CustomField, FieldId: { } fieldId })
                Follow(condition, followed.Find(field => field.Id == fieldId));
            else
                condition.IsUnavailable = IsGone(condition, found);
        }
    }

    /// <summary>Calls the Custom field and options of <paramref name="condition" /> what they are called now, or marks the condition when one of them is gone.</summary>
    private static void Follow(FilterCondition condition, CustomField? field)
    {
        condition.IsUnavailable = field is null || field.Kind != condition.CustomKind;
        if (condition.IsUnavailable)
            return;

        condition.CustomName = field!.Name;
        if (field.Kind == CustomFieldKind.Dropdown && !FilterFields.IsUnary(condition.Operator))
            FollowOptions(condition, field.Options);
    }

    private static void FollowOptions(FilterCondition condition, List<CustomFieldOption> options)
    {
        List<string> names = new();
        List<string> gone = new();
        Dictionary<string, long> ids = new();
        foreach (string value in condition.Values)
        {
            long? id = condition.OptionIdOf(value);
            if (options.Find(option => option.Id == id) is { } live)
            {
                names.Add(live.Name);
                ids.TryAdd(live.Name, live.Id);
                continue;
            }

            names.Add(value);
            gone.Add(value);
            if (id is { } goneId)
                ids[value] = goneId;
        }

        (condition.Values, condition.OptionIds) = (names, ids);
        condition.IsUnavailable = gone.Count > 0;
        condition.GoneOptions = gone.Count > 0 ? gone : null;
    }

    private static bool IsGone(FilterCondition condition, Live found)
    {
        if (condition.Field == FilterField.CustomField)
            return condition.CustomKind is not { } kind || !found.Fields.Contains(new FieldKey(condition.CustomName?.ToLowerInvariant() ?? string.Empty, kind));

        return condition.NamedRoleIds().Any(id => !found.RoleIds.Contains(id))
               || found.Ids.TryGetValue(FilterFields.ShapeOf(condition).ValueType, out HashSet<long>? ids) && condition.NamedIds().Any(id => !ids.Contains(id));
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

    /// <summary>The Custom fields <paramref name="conditions" /> keep the id of, with their options, as <paramref name="read" /> answers them.</summary>
    private static async Task<List<CustomField>> FollowedFieldsAsync(List<FilterCondition> conditions, Func<long[], Task<List<CustomField>>>? read)
    {
        long[] ids = conditions.Where(condition => condition.Field == FilterField.CustomField).Select(condition => condition.FieldId).OfType<long>().Distinct().ToArray();
        return read is null || ids.Length == 0 ? [] : await read(ids);
    }

    /// <summary>A Custom field's name, lower-cased, and kind.</summary>
    // ReSharper disable once NotAccessedPositionalProperty.Local -- comparing two keys reads it.
    private sealed record FieldKey(string Name, CustomFieldKind Kind);

    /// <summary>A Custom field as the database reads it.</summary>
    private sealed class HeldField
    {
        public string Name { get; init; } = string.Empty;

        public CustomFieldKind Kind { get; init; }
    }

    /// <summary>What a condition may name and stay unmarked: the ids of the things of a type, and the Custom fields.</summary>
    private readonly record struct Holders(Func<FilterValueType, IQueryable<long>> IdsOf, IQueryable<HeldField> Fields)
    {
        /// <summary>The ids of the Template roles a condition may name; null where it may name none.</summary>
        public IQueryable<long>? RoleIds { get; init; }

        /// <summary>Reads the Custom fields with the ids a condition may keep, with their options; null where it goes by name alone.</summary>
        public Func<long[], Task<List<CustomField>>>? Followed { get; init; }
    }

    /// <summary>What the conditions name that is neither gone nor left out: the ids of each kind of thing, the Custom fields and the ids of the Template roles.</summary>
    private readonly record struct Live(Dictionary<FilterValueType, HashSet<long>> Ids, HashSet<FieldKey> Fields, HashSet<long> RoleIds);
}
