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
    ///     The stall for each person who has the move, which are <paramref name="leadIds" /> in place of a deactivated Author, and was not told before of the person who stalls it; they are noted as told until
    ///     it goes on without that person, also while its round is ended or its task closed.
    /// </summary>
    public static IReadOnlyList<Stall> TakeStalls(this IStallable stallable, bool isTaskClosed, IReadOnlyList<long> leadIds)
    {
        if (isTaskClosed || stallable.IsOver)
            return [];

        stallable.ForgetEndedStall();
        if (!stallable.IsStalled)
            return [];

        Staller staller = stallable.Stallers.OrderByDescending(staller => staller.PersonId == stallable.StallToldOfId).First();
        if (staller.PersonId != stallable.StallToldOfId)
            (stallable.StallToldOfId, stallable.StallToldIds) = (staller.PersonId, []);

        IReadOnlyList<long> moverIds = stallable.IsLeftToLeads(isTaskClosed) ? leadIds : [stallable.AuthorId];
        long[] untold = moverIds.Except(stallable.StallToldIds).ToArray();
        if (untold.Length == 0)
            return [];

        stallable.StallToldIds = [.. stallable.StallToldIds, .. untold];
        return untold.Select(moverId => new Stall(staller, moverId)).ToList();
    }

    /// <summary>Forgets who was told of a stall when it is no longer stalled.</summary>
    public static void ForgetEndedStall(this IStallable stallable)
    {
        if (!stallable.IsStalled && stallable.StallToldOfId is not null)
            (stallable.StallToldOfId, stallable.StallToldIds) = (null, []);
    }
}
