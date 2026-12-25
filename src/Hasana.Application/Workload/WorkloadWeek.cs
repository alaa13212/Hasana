namespace Hasana.Application.Workload;

/// <summary>
///     The load one member carries in one week in the Workload's measure: of the view's projects, of others, and of tasks the reader may not
///     read; and, for a number field, how many of the week's tasks have no value for it.
/// </summary>
public sealed record WorkloadWeek(DateOnly Start, decimal InView, decimal Other, decimal Private, int Unvalued = 0)
{
    /// <summary>The whole load of the week.</summary>
    public decimal Total => InView + Other + Private;

    /// <summary>The load of the week starting on <paramref name="start" />.</summary>
    public static WorkloadWeek From(DateOnly start, WorkloadWeekReadout readout) => new(
        start,
        readout.Loads[WorkloadTaskKind.InView].Sum(),
        readout.Loads[WorkloadTaskKind.Other].Sum(),
        readout.Loads[WorkloadTaskKind.Private].Sum(),
        readout.Unvalued);
}

/// <summary>What each task of a week adds to its load, by kind, and how many of them have no value.</summary>
public readonly record struct WorkloadWeekReadout(ILookup<WorkloadTaskKind, decimal> Loads, int Unvalued);
