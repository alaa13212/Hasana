namespace Hasana.Server.Client.Undo;

/// <summary>Changes a task's dates with an offer to undo the change.</summary>
public interface IUndoableDates
{
    /// <summary>Saves <paramref name="change" /> at once, holding its notices, and shows an offer to undo what it changes, until the server says that it changed nothing.</summary>
    Task ChangeAsync(DatesChange change);
}
