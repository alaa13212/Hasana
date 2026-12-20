namespace Hasana.Application.Projects;

/// <summary>
///     What a Backlog shows in place of a Status update: its open tasks and those completed within the last <c>WindowDays</c> days, both
///     without subtasks and both counting tasks the caller may not read; <c>Oldest</c> is null when none is open.
/// </summary>
public sealed record BacklogHealth(int OpenTaskCount, OldestOpenTask? Oldest, int CompletedTaskCount, int WindowDays);
