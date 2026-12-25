namespace Hasana.Infrastructure.MyWork;

/// <summary>Moves tasks on the caller's My Tasks.</summary>
internal interface IMyTaskMoves
{
    /// <summary>Makes <paramref name="move" /> in one change, unless some of its tasks are not on the caller's My Tasks, whose ids it answers.</summary>
    Task<IReadOnlyList<long>> MoveTogetherAsync(MyTasksMove move, CancellationToken cancellationToken);
}
