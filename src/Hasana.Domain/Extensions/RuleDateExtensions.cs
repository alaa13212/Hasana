using Hasana.Domain.Activity;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;

namespace Hasana.Domain.Extensions;

/// <summary>What the dates Rules start on are.</summary>
public static class RuleDateExtensions
{
    /// <summary>The dates a task has itself.</summary>
    public static readonly IReadOnlyList<RuleDate> OF_TASK = [RuleDate.Due, RuleDate.Start, RuleDate.Requested];

    /// <summary>The kinds of entry that say a date of a task was set, moved or cleared, by date.</summary>
    private static readonly IReadOnlyDictionary<RuleDate, IReadOnlyList<ActivityKind>> MOVES = new Dictionary<RuleDate, IReadOnlyList<ActivityKind>>
    {
        [RuleDate.Due] = [ActivityKind.DueDateChanged, ActivityKind.DueDateShifted, ActivityKind.DueDateShiftedByLink, ActivityKind.DueDateExtended, ActivityKind.DueDatePutBack, ActivityKind.MilestoneDateChanged],
        [RuleDate.Start] = [ActivityKind.StartDateChanged],
        [RuleDate.Requested] = [ActivityKind.RequestedDateChanged],
        [RuleDate.ReviewDue] = [],
    };

    /// <summary>The value of <paramref name="date" /> on <paramref name="task" />; null when it has none.</summary>
    public static DateOnly? Of(this RuleDate date, TaskItem task) => date switch
    {
        RuleDate.Due => task.DueDate,
        RuleDate.Start => task.StartDate,
        RuleDate.Requested => task.RequestedDate,
        RuleDate.ReviewDue => null,
        _ => throw new ArgumentOutOfRangeException(nameof(date), date, null),
    };

    /// <summary>The kinds of entry that say <paramref name="date" /> of a task was set, moved or cleared.</summary>
    public static IReadOnlyList<ActivityKind> Moves(this RuleDate date) => MOVES[date];
}
