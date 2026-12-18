namespace Hasana.Infrastructure.Import;

/// <summary>Who may sign off a row: the leads of its team, or while it has none any workspace admin.</summary>
internal readonly record struct MappingSigner(IReadOnlyList<long> PersonIds, bool IsAdmins);
