using Hasana.Application.People;
using Hasana.Domain.Import;
using Hasana.Domain.Projects;

namespace Hasana.Application.Import;

/// <summary>
///     A crawled Asana project's row: the Asana team it belongs to, the Hasana team it goes to (null until one is chosen), where its sign-off stands, the
///     note it was sent back with, who decided, who may sign it (the leads of the team or, while it has none, of the nearest team above with one, else any
///     workspace admin) and whether the caller may.
/// </summary>
public sealed record ProjectMappingRow(long ProjectId, string ProjectName, bool IsArchived, string? AsanaTeamName, long? TeamId, string? TeamName, MappingSignOff SignOff, string? Note,
    PersonSummary? DecidedBy, DateTimeOffset? DecidedAt, IReadOnlyList<PersonSummary> Signers, bool IsSignedByAdmins, bool CanSignOff)
{
    /// <summary>The kind of project the project arrives as.</summary>
    public ProjectKind Kind { get; init; }

    /// <summary>The row of a project mapping, with who signs it.</summary>
    public static ProjectMappingRow From(ProjectMapping row, MappingRowSigners signers) =>
        new(row.ProjectId, row.Project.Name, row.Project.IsArchived, row.AsanaTeamName, row.TeamId, row.Team?.Name, row.SignOff, row.Note,
            row.DecidedBy is null ? null : PersonSummary.From(row.DecidedBy), row.DecidedAt, signers.Leads, signers.IsAdmins, signers.CanSignOff)
        {
            Kind = row.Kind,
        };
}
