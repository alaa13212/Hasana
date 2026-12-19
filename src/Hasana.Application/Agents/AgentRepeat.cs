using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Agents;

/// <summary>
///     How a task repeats. An agent sets it with <c>Kind</c> and, for <c>AfterCompletion</c>, <c>Monthly</c>, <c>MonthlyWeekday</c> and <c>Custom</c>, an
///     <c>Interval</c>; <c>Weekdays</c> serve <c>Weekly</c> and a custom <c>Week</c> <c>Unit</c>. No <c>Kind</c> stops the Repeat. <c>ScheduledDate</c> is only read.
/// </summary>
public sealed record AgentRepeat(RepeatKind? Kind = null, RepeatUnit Unit = RepeatUnit.Day, int Interval = 1, IReadOnlyList<DayOfWeek>? Weekdays = null, DateOnly? ScheduledDate = null)
{
    /// <summary>The Repeat of <paramref name="view" />; null for a task that does not repeat.</summary>
    public static AgentRepeat? From(RepeatView? view) => view is null ? null : new AgentRepeat(view.Pattern.Kind, view.Pattern.Unit, view.Pattern.Interval, view.Pattern.Weekdays, view.ScheduledDate);

    /// <summary>The form that sets, or with no kind stops, the Repeat of the task <paramref name="taskId" />.</summary>
    public RepeatForm ToForm(long taskId) => new() { TaskId = taskId, Kind = Kind, Unit = Unit, Interval = Interval, Weekdays = Weekdays ?? [] };
}
