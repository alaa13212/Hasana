using Hasana.Domain.Reviews;

namespace Hasana.Domain.Extensions;

/// <summary>Who has the move on a stalled review or decision.</summary>
public static class StallableExtensions
{
    /// <summary>Whether it is stalled on an open task while its Author is deactivated, which gives the leads the move.</summary>
    public static bool IsLeftToLeads(this IStallable stallable, bool isTaskClosed) => stallable.IsStalled && !isTaskClosed && stallable.Author is { IsDeactivated: true };

    /// <summary>
    ///     The stall for each person who has the move, which are <paramref name="leadIds" /> in place of a deactivated Author, and was not told of it before; they are noted as told until it is
    ///     no longer stalled or its task is closed.
    /// </summary>
    public static IReadOnlyList<Stall> TakeStalls(this IStallable stallable, bool isTaskClosed, IReadOnlyList<long> leadIds)
    {
        if (!stallable.IsStalled || isTaskClosed)
        {
            stallable.StallToldIds = [];
            return [];
        }

        IReadOnlyList<long> moverIds = stallable.IsLeftToLeads(isTaskClosed) ? leadIds : [stallable.AuthorId];
        long[] untold = moverIds.Except(stallable.StallToldIds).ToArray();
        if (untold.Length == 0)
            return [];

        stallable.StallToldIds = [.. stallable.StallToldIds, .. untold];
        long stalledById = stallable.StalledById;
        return untold.Select(moverId => new Stall(stalledById, moverId)).ToList();
    }
}
