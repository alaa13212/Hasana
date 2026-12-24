namespace Hasana.Infrastructure.MyWork;

/// <summary>Notes which tasks leave people's My Tasks and which come to them, when saves change whose they are.</summary>
internal interface IMyTaskLeavings
{
    /// <summary>Reads what <paramref name="change" /> needs of how things stand before the save it was collected from.</summary>
    Task PrepareAsync(MyTaskHolderChange change, CancellationToken cancellationToken);

    /// <summary>
    ///     Notes on each section place that <paramref name="change" /> touched whether its task is on that person's My Tasks now, and puts each task with an answer
    ///     it asks of someone new on top for them, without saving.
    /// </summary>
    Task NoteAsync(MyTaskHolderChange change, CancellationToken cancellationToken);
}
