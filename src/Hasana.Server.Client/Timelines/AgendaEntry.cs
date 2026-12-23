namespace Hasana.Server.Client.Timelines;

/// <summary>A task in one week of a Timeline's agenda, with the part of it that falls in that week, or on a day of a Calendar view or among the unscheduled ones, with none.</summary>
public sealed record AgendaEntry(TimelineTask Task, AgendaSpan? Span);
