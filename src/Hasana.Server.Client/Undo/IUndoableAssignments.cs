using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Undo;

/// <summary>Assigns a task with an offer to undo it.</summary>
public interface IUndoableAssignments
{
    /// <summary>Makes the assignment <paramref name="asked" /> and shows an offer to undo it, until the server says that it changed nothing.</summary>
    Task AssignAsync(TaskAssignment asked);
}
