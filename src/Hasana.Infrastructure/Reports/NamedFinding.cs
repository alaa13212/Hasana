namespace Hasana.Infrastructure.Reports;

/// <summary>A team, project, Tag or option of a field that the database finds an item under, and whether the caller may read it there.</summary>
internal sealed record NamedFinding(long ItemId, long Id, string Name, bool IsReadable);
