using Hasana.Application.Filtering;

namespace Hasana.Application.TaskCalendars;

/// <summary>The part of a calendar of tasks to read: the days it shows, and which tasks it lists.</summary>
public sealed class CalendarQuery
{
    /// <summary>The first day shown.</summary>
    public DateOnly From { get; set; }

    /// <summary>The last day shown.</summary>
    public DateOnly To { get; set; }

    /// <summary>Whether to leave out the closed tasks.</summary>
    public bool IsOpenOnly { get; set; }

    /// <summary>The filter builder's conditions; null for none.</summary>
    public FilterGroup? Where { get; set; }
}
