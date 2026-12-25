using Hasana.Application.Tasks;

namespace Hasana.Application.TaskCalendars;

/// <summary>What a calendar across projects shows of a task beside its row: the readable project whose page shows it and its parent's name, each null for none, and what the caller may do to it.</summary>
public sealed record CalendarTaskReadout(long? ProjectId, string? ProjectName, string? ParentName, TaskDateRights? DateRights, bool CanChange, bool IsInConflict);
