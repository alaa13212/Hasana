namespace Hasana.Application.Projects;

/// <summary>
///     How many tasks a project lists, whatever a filter hides: all of them, those open and those completed. A Backlog's <paramref name="Completed" /> holds only what it
///     completed within its completion window of <paramref name="WindowDays" />, null in a Delivery project.
/// </summary>
public sealed record TaskTotals(int All, int Open, int Completed, int? WindowDays);
