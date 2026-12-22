using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Undo;

/// <summary>Sets dependencies with an offer to undo the shifts they make.</summary>
public interface IUndoableDependencies
{
    /// <summary>
    ///     Adds or retypes the dependency <paramref name="form" /> says, holding its notices, and shows the shifts it made, with an offer to undo them, and the tasks
    ///     it left in conflict, under <paramref name="taskName" />, the name of the form's task; shows nothing when it reached none.
    /// </summary>
    Task SetAsync(string taskName, DependencyForm form);
}
