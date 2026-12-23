namespace Hasana.Infrastructure.MyWork;

/// <summary>Notes which tasks have left people's My Tasks, or come to them again, once a save has changed whose they are.</summary>
internal interface IMyTaskLeavings
{
    /// <summary>Notes on each kept section place that <paramref name="change" /> may have touched whether its task is on that person's My Tasks now, without saving.</summary>
    Task NoteAsync(MyTaskHolderChange change, CancellationToken cancellationToken);
}
