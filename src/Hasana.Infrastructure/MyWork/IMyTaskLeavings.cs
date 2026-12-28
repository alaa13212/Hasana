namespace Hasana.Infrastructure.MyWork;

/// <summary>Notes which tasks leave people's My Tasks and which come to them, when saves change whose they are.</summary>
internal interface IMyTaskLeavings
{
    /// <summary>Collects what the save about to be made changes, and reads what that needs of how things stand before it.</summary>
    Task PrepareAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Notes on each section place that the collected changes touched whether its task is on that person's My Tasks now, and puts each task with an answer
    ///     they ask of someone new on top for them, without saving. Answers whether that changed a place.
    /// </summary>
    Task<bool> NoteAsync(CancellationToken cancellationToken);

    /// <summary>Forgets what was collected, for a save that failed.</summary>
    void Forget();
}
