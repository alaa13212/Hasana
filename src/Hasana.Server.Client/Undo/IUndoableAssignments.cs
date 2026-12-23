using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Undo;

/// <summary>Assigns a task with an offer to undo it.</summary>
public interface IUndoableAssignments
{
    /// <summary>Assigns as <paramref name="form" /> asks and shows an offer to undo it under <paramref name="taskName" />, the name of its task; shows nothing when it changed nothing.</summary>
    Task AssignAsync(string taskName, AssignTaskForm form);
}
