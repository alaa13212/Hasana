namespace Hasana.Server.Client.Timelines;

/// <summary>A dated task in one week of a Timeline's agenda, with the part of it that falls in that week.</summary>
public sealed record AgendaEntry(TimelineTask Task, AgendaSpan Span);
