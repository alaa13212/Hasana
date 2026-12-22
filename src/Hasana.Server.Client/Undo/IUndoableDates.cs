using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Undo;

/// <summary>Changes a task's dates with an offer to undo the change.</summary>
public interface IUndoableDates
{
    /// <summary>Saves <paramref name="change" /> at once, holding its notices, and shows an offer to undo what it changed under <paramref name="taskName" />, the name of its task; shows nothing when it changed nothing.</summary>
    Task ChangeAsync(string taskName, ChangeDatesForm change);
}
