using Hasana.Domain.Import;

namespace Hasana.Application.Import;

/// <summary>
///     What the Import report tells of an Asana project template: the name of its team, null where Asana named none, the names of its roles, and the id and name of the newest imported project made from
///     it, null while there is none.
/// </summary>
public sealed record ImportReportProjectTemplate(string? TeamName, IReadOnlyList<string> RoleNames, long? ProjectId, string? ProjectName)
{
    /// <summary>What <paramref name="entry" />, whose project is loaded, holds of a project template; null for an entry about anything else.</summary>
    public static ImportReportProjectTemplate? From(ImportReportEntry entry) => entry.Kind == ImportReportKind.ProjectTemplateLeftOut
        ? new ImportReportProjectTemplate(entry.TeamName, entry.RoleNames, entry.Project?.Id, entry.Project?.Name)
        : null;
}
