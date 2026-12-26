using Hasana.Application.MyWork;

namespace Hasana.Server.Client.Offline;

/// <summary>Stores the tasks that My Tasks lists on this device, so they open from it without a connection.</summary>
public interface IMyTaskCopies
{
    /// <summary>Whether the last refresh left tasks out, as the page was hidden.</summary>
    bool IsUnfinished { get; }

    /// <summary>Reads each task of <paramref name="listed" /> that is not stored, or was stored a while ago, while the page is not hidden.</summary>
    Task RefreshAsync(MyTasks listed);
}
