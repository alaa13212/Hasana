using Hasana.Application.Tasks;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Undo;

/// <summary>Duplicates a task with an offer to undo it.</summary>
public interface IUndoableCopies
{
    /// <summary>What duplicating <paramref name="task" /> makes of the lists that show it.</summary>
    RowChange ChangeOf(TaskDetail task);

    /// <summary>Shows an offer to delete the copy again, makes it and answers its id.</summary>
    Task<long> DuplicateAsync(TaskDetail task);
}
