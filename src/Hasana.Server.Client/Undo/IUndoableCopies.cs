using Hasana.Application.Tasks;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Undo;

/// <summary>Duplicates a task with an offer to undo it.</summary>
public interface IUndoableCopies
{
    /// <summary>What duplicating <paramref name="task" /> makes of the lists that show it.</summary>
    RowChange ChangeOf(TaskDetail task);

    /// <summary>Makes the copy, answers its id and shows an offer to delete it again.</summary>
    Task<long> DuplicateAsync(TaskDetail task);
}
