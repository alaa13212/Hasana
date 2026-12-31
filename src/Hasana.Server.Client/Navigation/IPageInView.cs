namespace Hasana.Server.Client.Navigation;

/// <summary>What the page on the screen shows that can be acted on from outside it: its project and where a new task opens.</summary>
public interface IPageInView
{
    /// <summary>The project whose page is open; null on any other page.</summary>
    IOpenProject? Project { get; }

    /// <summary>What the page creates with buttons of its own.</summary>
    IReadOnlyList<PageCreate> Creates { get; }

    /// <summary>Adds <paramref name="create" /> to what the page creates.</summary>
    void Offer(PageCreate create);

    /// <summary>Takes <paramref name="create" /> off what the page creates.</summary>
    void Withdraw(PageCreate create);

    /// <summary>Has <paramref name="project" /> be the one open.</summary>
    void Follow(IOpenProject project);

    /// <summary>Forgets <paramref name="project" />, unless another took its place.</summary>
    void Leave(IOpenProject project);

    /// <summary>Has new tasks open in <paramref name="place" />.</summary>
    void Follow(INewTaskPlace place);

    /// <summary>Stops opening new tasks in <paramref name="place" />, unless another took its place.</summary>
    void Leave(INewTaskPlace place);

    /// <summary>Opens the pane of a new task on the page, or on My Tasks from a page that shows none.</summary>
    Task BeginTaskAsync();

    /// <summary>Opens the pane of a new task that is named <paramref name="name" /> at first on the page; without the name on My Tasks from a page that shows none.</summary>
    Task BeginTaskAsync(string name);

    /// <summary>The id of the project that the task with <paramref name="taskId" /> opens in on the page; null for none.</summary>
    long? ProjectOf(long taskId);

    /// <summary>Whether a new task was begun on a page that shows no pane and still waits for one; it waits no longer afterwards.</summary>
    bool TakeBegunTask();
}
