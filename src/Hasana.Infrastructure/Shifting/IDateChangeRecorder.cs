using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Shifting;

/// <summary>Records Date changes made within the open change and tells those they concern.</summary>
internal interface IDateChangeRecorder
{
    /// <summary>
    ///     Saves each change with the entries it wrote so it can be undone, tells those concerned unless its ticket holds notices, and has it expire when its token does.
    /// </summary>
    Task RecordAsync(IReadOnlyList<MadeDateChange> made, CancellationToken cancellationToken);

    /// <summary>Records <paramref name="change" /> of the Due date of <paramref name="task" /> as one that offers no Undo, and tells those concerned at once.</summary>
    Task RecordWithoutUndoAsync(TaskItem task, DueDateChange change, CancellationToken cancellationToken);
}
