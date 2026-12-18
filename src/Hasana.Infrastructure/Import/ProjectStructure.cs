using System.Text.Json.Nodes;
using Hasana.Domain.Names;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>A project made from a crawled one with its sections and custom fields, which are added together; <see cref="SectionIds" /> and <see cref="Fields" /> are read once they are saved.</summary>
internal sealed class ProjectStructure
{
    private const string PRIVATE = "private";

    private const string PRIVATE_TO_TEAM = "private_to_team";

    private const string ENUM_TYPE = "enum";

    private const string NUMBER_TYPE = "number";

    private readonly List<Section> _sections = new();

    private readonly List<(string Gid, Section Section)> _sectionGids = new();

    private readonly List<(string Gid, CustomField Field, List<(string? Gid, CustomFieldOption Option)> Options)> _fields = new();

    public Project Project { get; }

    /// <summary>The ids of the sections by their Asana ids, once they are saved.</summary>
    public IReadOnlyDictionary<string, long> SectionIds { get; private set; } = new Dictionary<string, long>();

    /// <summary>The custom fields by their Asana ids.</summary>
    public IReadOnlyDictionary<string, FieldMap> Fields { get; private set; } = new Dictionary<string, FieldMap>();

    /// <summary>Whether Asana keeps the project private to its members, who are then its members here too.</summary>
    public bool IsPrivateToMembers => Project.Visibility == ProjectVisibility.Private;

    public ProjectStructure(ProjectFacts facts)
    {
        Project = new Project
        {
            Name = (facts.Record["name"].AsText() ?? string.Empty).AsPlainName(DisplayName.MAX_LENGTH) is { Length: > 0 } name ? name : facts.Asana.Name.AsPlainName(DisplayName.MAX_LENGTH),
            TeamId = facts.TeamId,
            Visibility = IsPrivate(facts.Record) ? ProjectVisibility.Private : ProjectVisibility.Public,
            CreatedAt = facts.Record["created_at"].AsMoment() ?? facts.Now,
            ImportLoadId = facts.LoadId,
            AsanaGid = facts.Asana.Gid,
        };
        AddSections(facts.Sections);
        AddFields(facts);
    }

    /// <summary>Everything to add: the project, its sections and its custom fields with their options.</summary>
    public IReadOnlyList<object> Rows() => [Project, .. _sections, .. _fields.Select(entry => entry.Field)];

    /// <summary>Reads the ids the save gave to the sections, the custom fields and their options.</summary>
    public void ReadIds()
    {
        SectionIds = _sectionGids.ToDictionary(section => section.Gid, section => section.Section.Id);
        Fields = _fields.ToDictionary(entry => entry.Gid, entry => new FieldMap(entry.Field.Id, entry.Field.Kind,
            entry.Options.Where(option => option.Gid is not null).DistinctBy(option => option.Gid).ToDictionary(option => option.Gid!, option => option.Option.Id),
            entry.Options.DistinctBy(option => option.Option.Name.ToLowerInvariant()).ToDictionary(option => option.Option.Name.ToLowerInvariant(), option => option.Option.Id)));
    }

    private static bool IsPrivate(JsonObject record) => record["privacy_setting"].AsText() is PRIVATE or PRIVATE_TO_TEAM;

    private void AddSections(JsonArray? sections)
    {
        foreach (JsonObject listed in sections.RecordsOf())
        {
            string name = (listed["name"].AsText() ?? string.Empty).AsPlainName(DisplayName.MAX_LENGTH);
            if (listed.GidOf() is not { } gid || name.Length == 0)
                continue;

            Section section = new() { Project = Project, Name = name, Position = _sections.Count + 1 };
            _sections.Add(section);
            _sectionGids.Add((gid, section));
        }
    }

    private void AddFields(ProjectFacts facts)
    {
        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        foreach (JsonObject setting in facts.Record["custom_field_settings"].RecordsOf())
        {
            if (setting["custom_field"] is not JsonObject listed || listed.GidOf() is not { } gid || _fields.Any(entry => entry.Gid == gid))
                continue;

            JsonObject definition = facts.FieldDefinitions.GetValueOrDefault(gid) ?? listed;
            List<(string? Gid, CustomFieldOption Option)> options = OptionsOf(definition);
            string type = definition["type"].AsText() ?? definition["resource_subtype"].AsText() ?? string.Empty;
            CustomFieldKind kind = type == ENUM_TYPE && options.Count > 0 ? CustomFieldKind.Dropdown : type == NUMBER_TYPE ? CustomFieldKind.Number : CustomFieldKind.Text;
            CustomField field = new() { Project = Project, Name = UniqueName(definition["name"].AsText() ?? listed["name"].AsText(), names), Kind = kind, Position = _fields.Count + 1 };
            if (kind == CustomFieldKind.Dropdown)
                field.Options.AddRange(options.Select(option => option.Option));

            _fields.Add((gid, field, kind == CustomFieldKind.Dropdown ? options : []));
        }
    }

    private static List<(string? Gid, CustomFieldOption Option)> OptionsOf(JsonObject definition)
    {
        List<(string? Gid, CustomFieldOption Option)> options = new();
        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        foreach (JsonObject listed in definition["enum_options"].RecordsOf())
        {
            string name = (listed["name"].AsText() ?? string.Empty).AsPlainName(DisplayName.MAX_LENGTH);
            if (name.Length > 0 && names.Add(name))
                options.Add((listed.GidOf(), new CustomFieldOption { Name = name, Position = options.Count + 1 }));
        }

        return options;
    }

    private static string UniqueName(string? asanaName, HashSet<string> taken)
    {
        string name = (asanaName ?? string.Empty).AsPlainName(DisplayName.MAX_LENGTH);
        string baseName = name.Length == 0 ? "Field" : name;
        string candidate = baseName;
        for (int copy = 2; !taken.Add(candidate); copy++)
            candidate = $"{baseName.CutTo(DisplayName.MAX_LENGTH - 6)} ({copy})";

        return candidate;
    }
}
