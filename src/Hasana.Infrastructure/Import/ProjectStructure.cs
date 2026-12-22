using System.Text.Json.Nodes;
using Hasana.Domain;
using Hasana.Domain.Import;
using Hasana.Domain.Names;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Extensions;
using Hasana.Domain.Visibility;

namespace Hasana.Infrastructure.Import;

/// <summary>A project made from a crawled one, planned as its kind allows, with its sections and custom fields, which are added together; <see cref="SectionIds" /> and <see cref="Fields" /> are read once they are saved.</summary>
internal sealed class ProjectStructure
{
    private const string PRIVATE = "private";

    private const string PRIVATE_TO_TEAM = "private_to_team";

    private const string ENUM_TYPE = "enum";

    private const string NUMBER_TYPE = "number";

    private const string UNNAMED_FIELD = "Field";

    /// <summary>The room a copy number, such as " (12)", is given at the end of a field's name.</summary>
    private const int COPY_SUFFIX_LENGTH = 6;

    private readonly List<Section> _sections = new();

    private readonly List<PlannedSection> _plannedSections = new();

    private readonly List<PlannedField> _plannedFields = new();

    public Project Project { get; }

    /// <summary>What the load brings in.</summary>
    public ImportSource Source { get; }

    /// <summary>What the project does not keep as Asana held it.</summary>
    public ImportReport Report { get; }

    /// <summary>The ids of the sections by their Asana ids, once they are saved.</summary>
    public IReadOnlyDictionary<string, long> SectionIds { get; private set; } = new Dictionary<string, long>();

    /// <summary>The custom fields by their Asana ids.</summary>
    public IReadOnlyDictionary<string, FieldMap> Fields { get; private set; } = new Dictionary<string, FieldMap>();

    /// <summary>Makes the project of <paramref name="facts" /> in the team and of the kind that <paramref name="mapping" /> gives it.</summary>
    public ProjectStructure(ProjectFacts facts, ProjectMapping mapping)
    {
        Project = new Project
        {
            Name = facts.Record["name"].AsName(DisplayName.MAX_LENGTH) is { Length: > 0 } name ? name : facts.Asana.Name.AsPlainName(DisplayName.MAX_LENGTH),
            Kind = mapping.Kind,
            TeamId = mapping.TeamId ?? throw new InvalidOperationException($"The crawled project {facts.Asana.Gid} has no team."),
            Visibility = IsPrivate(facts.Record) ? ItemVisibility.Private : ItemVisibility.Public,
            CreatedAt = facts.Record["created_at"].AsMoment() ?? facts.Now,
            ShiftMode = ShiftMode.None,
            StatusCadence = StatusCadence.Off,
            StatusCadenceSetAt = facts.Now,
            ImportLoadId = facts.LoadId,
            AsanaGid = facts.Asana.Gid,
        };
        Source = new ImportSource(facts.LoadId, facts.Asana.Gid, Project.Name);
        Report = new ImportReport(Source);
        new ProjectPlan(facts).ApplyTo(Project, Report);
        AddSections(facts.Sections);
        AddFields(facts);
    }

    /// <summary>Whether Asana keeps the project of <paramref name="record" /> private to its members, who are then its members here too.</summary>
    public static bool IsPrivate(JsonObject record) => record["privacy_setting"].AsText() is PRIVATE or PRIVATE_TO_TEAM;

    /// <summary>Everything to add: the project, its sections and its custom fields with their options.</summary>
    public IReadOnlyList<IWorkRecord> Rows() => [Project, .. _sections, .. _plannedFields.Select(planned => planned.Field)];

    /// <summary>Reads the ids the save gave to the sections, the custom fields and their options.</summary>
    public void ReadIds()
    {
        SectionIds = _plannedSections.ToDictionary(planned => planned.Gid, planned => planned.Section.Id);
        Fields = _plannedFields.ToDictionary(planned => planned.Gid, planned => new FieldMap(planned.Field.Id, planned.Field.Kind,
            planned.Options.Where(option => option.Gid is not null).DistinctBy(option => option.Gid).ToDictionary(option => option.Gid!, option => option.Option.Id),
            planned.Options.DistinctBy(option => option.Option.Name.ToLowerInvariant()).ToDictionary(option => option.Option.Name.ToLowerInvariant(), option => option.Option.Id)));
    }

    private void AddSections(JsonArray? sections)
    {
        foreach (JsonObject listed in sections.RecordsOf())
        {
            string name = listed["name"].AsName(DisplayName.MAX_LENGTH);
            if (listed.GidOf() is not { } gid || name.Length == 0)
                continue;

            Section section = new() { Project = Project, Name = name, Position = _sections.Count + 1 };
            _sections.Add(section);
            _plannedSections.Add(new PlannedSection(gid, section));
        }
    }

    private void AddFields(ProjectFacts facts)
    {
        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        foreach (JsonObject setting in facts.Record["custom_field_settings"].RecordsOf())
        {
            if (setting["custom_field"] is not JsonObject listed || listed.GidOf() is not { } gid || _plannedFields.Any(planned => planned.Gid == gid))
                continue;

            JsonObject definition = facts.FieldDefinitions.GetValueOrDefault(gid) ?? listed;
            List<PlannedOption> options = OptionsOf(definition);
            string type = definition["type"].AsText() ?? definition["resource_subtype"].AsText() ?? string.Empty;
            CustomFieldKind kind = type == ENUM_TYPE && options.Count > 0 ? CustomFieldKind.Dropdown : type == NUMBER_TYPE ? CustomFieldKind.Number : CustomFieldKind.Text;
            CustomField field = new() { Project = Project, Name = UniqueName(definition["name"].AsText() ?? listed["name"].AsText(), names), Kind = kind, Position = _plannedFields.Count + 1 };
            if (kind == CustomFieldKind.Dropdown)
                field.Options.AddRange(options.Select(option => option.Option));

            _plannedFields.Add(new PlannedField(gid, field, kind == CustomFieldKind.Dropdown ? options : []));
        }
    }

    private static List<PlannedOption> OptionsOf(JsonObject definition)
    {
        List<PlannedOption> options = new();
        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        foreach (JsonObject listed in definition["enum_options"].RecordsOf())
        {
            string name = listed["name"].AsName(DisplayName.MAX_LENGTH);
            if (name.Length > 0 && names.Add(name))
                options.Add(new PlannedOption(listed.GidOf(), new CustomFieldOption { Name = name, Position = options.Count + 1 }));
        }

        return options;
    }

    private static string UniqueName(string? asanaName, HashSet<string> taken)
    {
        string name = asanaName.AsPlainName(DisplayName.MAX_LENGTH);
        string baseName = name.Length == 0 ? UNNAMED_FIELD : name;
        string candidate = baseName;
        for (int copy = 2; !taken.Add(candidate); copy++)
            candidate = $"{baseName.CutTo(DisplayName.MAX_LENGTH - COPY_SUFFIX_LENGTH)} ({copy})";

        return candidate;
    }

    private sealed record PlannedField(string Gid, CustomField Field, List<PlannedOption> Options);

    private sealed record PlannedOption(string? Gid, CustomFieldOption Option);

    private sealed record PlannedSection(string Gid, Section Section);
}
