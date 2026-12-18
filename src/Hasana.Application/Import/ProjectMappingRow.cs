using Hasana.Application.People;
using Hasana.Domain.Import;

namespace Hasana.Application.Import;

/// <summary>
///     A crawled Asana project's row: the Asana team it belongs to, the Hasana team it goes to (null until one is chosen), where its sign-off stands, the
///     note it was sent back with, who decided, who may sign it (the leads of the team or, while it has none, of the nearest team above with one, else any
///     workspace admin) and whether the caller may.
/// </summary>
public sealed record ProjectMappingRow(long ProjectId, string ProjectName, bool IsArchived, string? AsanaTeamName, long? TeamId, string? TeamName, MappingSignOff SignOff, string? Note,
    PersonSummary? DecidedBy, DateTimeOffset? DecidedAt, IReadOnlyList<PersonSummary> Signers, bool IsSignedByAdmins, bool CanSignOff);
