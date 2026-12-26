namespace Hasana.Application.HomePages;

/// <summary>
///     What the Projects Widget shows: whether it is about any team, the first projects or all of them when asked for, how many the reader may read in all, and how many of the
///     teams' projects they may not.
/// </summary>
public sealed record WidgetProjects(bool HasTeams, IReadOnlyList<WidgetProjectRow> Rows, int TotalCount, int PrivateCount);
