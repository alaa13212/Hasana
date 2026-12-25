namespace Hasana.Server.Client.Navigation;

/// <summary>Where a page shows the pane of a new task.</summary>
public interface INewTaskPlace
{
    /// <summary>Opens the pane of a new task in place of any task that is open.</summary>
    Task BeginTaskAsync();
}
