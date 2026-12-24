using Hasana.Application.Extensions;
using Hasana.Domain.Extensions;
using Hasana.Domain.Reports;

namespace Hasana.Application.Reports;

/// <summary>How long the tasks completed in a period took.</summary>
public sealed record CycleFigures
{
    /// <summary>The fewest completed tasks a slowest tenth is told of.</summary>
    public const int LEAST_FOR_SLOWEST_TENTH = 10;

    /// <summary>The fewest completed tasks a typical time says much about.</summary>
    public const int LEAST_FOR_TYPICAL = 5;

    private const double SLOWEST_TENTH = 0.9;

    /// <summary>How many tasks were completed and counted.</summary>
    public int Completed { get; init; }

    /// <summary>The median Cycle time; null when no task was completed.</summary>
    public TimeSpan? Typical { get; init; }

    /// <summary>What one in ten tasks took more than; null below <see cref="LEAST_FOR_SLOWEST_TENTH" /> tasks.</summary>
    public TimeSpan? SlowestTenth { get; init; }

    /// <summary>The longest Cycle time; null when no task was completed.</summary>
    public TimeSpan? Longest { get; init; }

    /// <summary>The share of all the Cycle time together that was Review wait; null when there was none.</summary>
    public double? ReviewShare { get; init; }

    /// <summary>The median Intake wait of the tasks that waited in an Intake; null when none did.</summary>
    public TimeSpan? TypicalIntakeWait { get; init; }

    /// <summary>Whether so few tasks were completed that the typical time says little.</summary>
    public bool IsFromFew => Completed < LEAST_FOR_TYPICAL;

    /// <summary>The figures of <paramref name="times" />, those of a task that a team had only in its Intake counting in the Intake wait alone.</summary>
    public static CycleFigures From(IReadOnlyCollection<CycleTime> times)
    {
        List<CycleTime> tasks = times.Where(task => !task.IsIntakeOnly).ToList();
        double[] hours = tasks.Select(task => task.Whole.TotalHours).ToArray();
        double all = hours.Sum();
        return new CycleFigures
        {
            Completed = tasks.Count,
            Typical = hours.Median().HoursToTime(),
            SlowestTenth = hours.Length < LEAST_FOR_SLOWEST_TENTH ? null : hours.Quantile(SLOWEST_TENTH).HoursToTime(),
            Longest = tasks.Count == 0 ? null : tasks.Max(task => task.Whole),
            ReviewShare = all > 0 ? tasks.Sum(task => task.ReviewWait.TotalHours) / all : null,
            TypicalIntakeWait = times.Where(task => task.IntakeWait > TimeSpan.Zero).Select(task => task.IntakeWait.TotalHours).Median().HoursToTime(),
        };
    }
}
