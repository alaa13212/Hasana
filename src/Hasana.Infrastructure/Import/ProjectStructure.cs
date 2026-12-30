using System.Text.Json.Nodes;
using Hasana.Domain;
using Hasana.Domain.Comments;
using Hasana.Domain.Import;
using Hasana.Domain.Names;
using Hasana.Domain.Projects;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Extensions;
using Hasana.Domain.Visibility;

namespace Hasana.Infrastructure.Import;

/// <summary>A project made from a crawled one, planned as its kind allows, with its sections and custom fields, which are added together; <see cref="SectionIds" /> and <see cref="Fields" /> are read once they are saved.</summary>
internal sealed class ProjectStructure
{
    private const string PUBLIC = "public_to_workspace";

    /// <summary>The privacy settings with which Asana keeps a project to its members.</summary>
    private static readonly string[] PRIVATE_SETTINGS = ["private", "private_to_team"];

    private readonly List<Section> _sections = new();

    private readonly List<PlannedSection> _plannedSections = new();

    private readonly FieldPlan<CustomField, CustomFieldOption> _fields;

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
    public ProjectStructure(ProjectFacts facts, ProjectMapping mapping, IMarkdownText markdown)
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
        Report.AddRange(facts.RefusedLists.Select(list => new ReportedLoss(list.Loss)));
        new ProjectPlan(facts).ApplyTo(Project, Report);
        if (IsPrivate(facts.Record) && !PRIVATE_SETTINGS.Contains(facts.Record["privacy_setting"].AsText()))
            Report.Add(new ReportedLoss(ImportReportKind.ProjectPrivacyUnknown));

        (string description, bool isCut) = AsanaText.ToMarkdown(facts.Notes, facts.Mentioned).CutMarkdown(TaskItem.MAX_DESCRIPTION_LENGTH);
        Project.Describe(StoredText.Of(description, markdown));
        if (isCut)
            Report.Add(new ReportedLoss(ImportReportKind.ProjectDescriptionShortened));

        AddSections(facts.Sections);
        _fields = new FieldPlan<CustomField, CustomFieldOption>(new FieldSource(facts.Record, facts.FieldDefinitions, Enum.GetValues<CustomFieldKind>()));
        foreach (CustomField field in _fields.Fields)
            field.Project = Project;
    }

    /// <summary>Whether the project of <paramref name="record" /> arrives Private, its Asana members its members here too: always but when Asana says its whole workspace may see it.</summary>
    public static bool IsPrivate(JsonObject record) => record["privacy_setting"].AsText() != PUBLIC;

    /// <summary>Everything to add: the project, its sections and its custom fields with their options.</summary>
    public IReadOnlyList<IWorkRecord> Rows() => [Project, .. _sections, .. _fields.Fields];

    /// <summary>Reads the ids the save gave to the sections, the custom fields and their options.</summary>
    public void ReadIds()
    {
        SectionIds = _plannedSections.ToDictionary(planned => planned.Gid, planned => planned.Section.Id);
        Fields = _fields.ReadIds();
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

    private sealed record PlannedSection(string Gid, Section Section);
}
