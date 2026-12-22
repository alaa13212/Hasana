using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Extensions;

public static class TaskDateServiceExtensions
{
    /// <summary>Saves <paramref name="change" /> at once, holding its notices while <paramref name="offer" /> lets the person undo what it changed.</summary>
    public static async Task ChangeWithUndoAsync(this ITaskDateService dates, ChangeDatesForm change, Action<DateChangeResult> offer)
    {
        change.IsNoticeHeld = true;
        DateChangeResult changed = await dates.ChangeDatesAsync(change, CancellationToken.None);
        if (changed.UndoToken is not null)
            offer(changed);
    }
}
