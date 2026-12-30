using System.Text.Json.Nodes;
using Hasana.Domain.Names;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>The fields made for the custom fields Asana lists on a project or a portfolio, one of a kind they cannot have as Text, or a duration as a Number named with its unit; <see cref="ReadIds" /> maps them once they are saved.</summary>
internal sealed class FieldPlan<TField, TOption> where TField : class, IValueField<TOption>, new() where TOption : class, IFieldOption, new()
{
    private const string ENUM_TYPE = "enum";

    private const string NUMBER_TYPE = "number";

    private const string DATE_TYPE = "date";

    private const string DURATION_FORMAT = "duration";

    /// <summary>The end of the name of a Number field that holds a duration.</summary>
    private const string DURATION_UNIT = " (minutes)";

    private const string UNNAMED_FIELD = "Field";

    /// <summary>The room a copy number, such as " (12)", is given in a field's name.</summary>
    private const int COPY_SUFFIX_LENGTH = 6;

    private readonly List<PlannedField> _planned = new();

    private readonly HashSet<string> _names = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The new fields with their options, in Asana's order.</summary>
    public IEnumerable<TField> Fields => _planned.Select(planned => planned.Field);

    /// <summary>Plans the fields that <paramref name="source" /> lists.</summary>
    public FieldPlan(FieldSource source)
    {
        foreach (JsonObject setting in source.Record["custom_field_settings"].RecordsOf())
        {
            if (setting["custom_field"] is not JsonObject listed || listed.GidOf() is not { } gid || _planned.Any(planned => planned.Gid == gid))
                continue;

            JsonObject definition = source.Definitions.GetValueOrDefault(gid) ?? listed;
            List<PlannedOption> options = OptionsOf(definition);
            bool isDuration = (definition["format"].AsText() ?? listed["format"].AsText()) == DURATION_FORMAT;
            CustomFieldKind kind = (definition["type"].AsText() ?? definition["resource_subtype"].AsText()) switch
            {
                ENUM_TYPE when options.Count > 0 => CustomFieldKind.Dropdown,
                NUMBER_TYPE when isDuration && source.Kinds.Contains(CustomFieldKind.Duration) => CustomFieldKind.Duration,
                NUMBER_TYPE => CustomFieldKind.Number,
                DATE_TYPE when source.Kinds.Contains(CustomFieldKind.Date) => CustomFieldKind.Date,
                _ => CustomFieldKind.Text,
            };
            string name = UniqueName(definition["name"].AsText() ?? listed["name"].AsText(), isDuration && kind == CustomFieldKind.Number ? DURATION_UNIT : string.Empty);
            TField field = new() { Name = name, Kind = kind, Position = _planned.Count + 1 };
            if (kind == CustomFieldKind.Dropdown)
                field.Options.AddRange(options.Select(option => option.Option));

            _planned.Add(new PlannedField(gid, field, kind == CustomFieldKind.Dropdown ? options : []));
        }
    }

    /// <summary>The fields by their Asana ids, with the ids the save gave to them and to their options.</summary>
    public IReadOnlyDictionary<string, FieldMap> ReadIds() => _planned.ToDictionary(planned => planned.Gid, planned => new FieldMap(planned.Field.Id, planned.Field.Kind,
        planned.Options.Where(option => option.Gid is not null).DistinctBy(option => option.Gid).ToDictionary(option => option.Gid!, option => option.Option.Id),
        planned.Options.DistinctBy(option => option.Option.Name.ToLowerInvariant()).ToDictionary(option => option.Option.Name.ToLowerInvariant(), option => option.Option.Id)));

    private static List<PlannedOption> OptionsOf(JsonObject definition)
    {
        List<PlannedOption> options = new();
        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        foreach (JsonObject listed in definition["enum_options"].RecordsOf())
        {
            string name = listed["name"].AsName(DisplayName.MAX_LENGTH);
            if (name.Length > 0 && names.Add(name))
                options.Add(new PlannedOption(listed.GidOf(), new TOption { Name = name, Position = options.Count + 1 }));
        }

        return options;
    }

    /// <summary>A name no other field of the plan has that ends in <paramref name="unit" />, which <paramref name="asanaName" /> may end in already.</summary>
    private string UniqueName(string? asanaName, string unit)
    {
        string plainName = asanaName.AsPlainName();
        if (unit.Length > 0 && plainName.EndsWith(unit, StringComparison.OrdinalIgnoreCase))
            plainName = plainName[..^unit.Length];

        int maxLength = DisplayName.MAX_LENGTH - unit.Length;
        string name = plainName.CutTo(maxLength);
        string baseName = name.Length == 0 ? UNNAMED_FIELD : name;
        string candidate = baseName + unit;
        for (int copy = 2; !_names.Add(candidate); copy++)
            candidate = $"{baseName.CutTo(maxLength - COPY_SUFFIX_LENGTH)} ({copy}){unit}";

        return candidate;
    }

    private sealed record PlannedField(string Gid, TField Field, List<PlannedOption> Options);

    private sealed record PlannedOption(string? Gid, TOption Option);
}
