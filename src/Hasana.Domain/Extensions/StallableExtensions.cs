using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Domain.Extensions;

/// <summary>Who has the move on a stalled review or decision.</summary>
public static class StallableExtensions
{
    /// <summary>Whether it is stalled on an open task while its Author is deactivated, which gives the leads the move.</summary>
    public static bool IsLeftToLeads(this IStallable stallable, bool isTaskClosed) => stallable.IsStalled && !isTaskClosed && stallable.Author is { IsDeactivated: true };

    /// <summary>Whether the open <paramref name="task" />, on which <paramref name="leadIds" /> have the move in place of a deactivated Author, waits for them and not for its assignee: none of them is, and nothing was sent back.</summary>
    public static bool IsWithLeads(this TaskItem task, IReadOnlyCollection<long> leadIds) =>
        leadIds.Count > 0 && !leadIds.Contains(task.AssigneeId ?? 0) && task.Status is not (WorkStatus.ChangesRequested or WorkStatus.ReviewRejected);

    /// <summary>
    ///     The stall for each person who has the move, which are <paramref name="leadIds" /> in place of a deactivated Author, and was not told of it before; they are noted as told until it goes
    ///     on without the person who stalls it, also while its round is ended or its task closed.
    /// </summary>
    public static IReadOnlyList<Stall> TakeStalls(this IStallable stallable, bool isTaskClosed, IReadOnlyList<long> leadIds)
    {
        if (isTaskClosed || stallable.IsOver)
            return [];

        stallable.ForgetEndedStall();
        if (!stallable.IsStalled)
            return [];

        IReadOnlyList<long> moverIds = stallable.IsLeftToLeads(isTaskClosed) ? leadIds : [stallable.AuthorId];
        long[] untold = moverIds.Except(stallable.StallToldIds).ToArray();
        if (untold.Length == 0)
            return [];

        stallable.StallToldIds = [.. stallable.StallToldIds, .. untold];
        Stall stall = new(stallable.StalledById, default) { IsByAssignee = stallable.IsStalledByAssignee };
        return untold.Select(moverId => stall with { MoverId = moverId }).ToList();
    }

    /// <summary>Forgets who was told of a stall when it is no longer stalled.</summary>
    public static void ForgetEndedStall(this IStallable stallable)
    {
        if (!stallable.IsStalled && stallable.StallToldIds.Length > 0)
            stallable.StallToldIds = [];
    }
}
