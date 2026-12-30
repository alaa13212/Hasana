namespace Hasana.Server.Client.Navigation;

/// <summary>Where a page shows the pane of a task, a new one included.</summary>
public interface INewTaskPlace
{
    /// <summary>Opens the pane of a new task in place of any task that is open.</summary>
    Task BeginTaskAsync();

    /// <summary>Opens the pane of a new task that is named <paramref name="name" /> at first, in place of any task that is open.</summary>
    Task BeginTaskAsync(string name);

    /// <summary>The id of the project that the task with <paramref name="taskId" /> opens in here; null for none.</summary>
    long? ProjectOf(long taskId);
}
