using Hasana.Domain.Extensions;
using Hasana.Server.Client.Timelines;

namespace Hasana.Server.Client.CalendarViews;

/// <summary>A task in one week of a Calendar view: the days it covers there and the lane it stands in.</summary>
/// <param name="Lane">Its place under the days' numbers, counted from 0; two tasks that share a day never share one.</param>
public sealed record CalendarRun(TimelineTask Task, AgendaSpan Span, int Lane)
{
    /// <summary>Whether the task started in an earlier week.</summary>
    public bool HasBegun { get; init; }

    /// <summary>Whether the task goes on in the next week.</summary>
    public bool IsGoingOn { get; init; }

    /// <summary>The style that puts the task on its days and in its lane.</summary>
    public string Place => $"{Span.Place}; --lane: {Lane.ToInvariantString()}";

    /// <summary>The classes that square off a bar's end where another week has the rest of it.</summary>
    public string Class => $"{(HasBegun ? "has-begun" : null)} {(IsGoingOn ? "is-going-on" : null)}".Trim();
}
