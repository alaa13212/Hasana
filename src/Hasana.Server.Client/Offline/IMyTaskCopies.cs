using Hasana.Application.MyWork;

namespace Hasana.Server.Client.Offline;

/// <summary>Stores the tasks that My Tasks lists on this device, so they open from it without a connection.</summary>
public interface IMyTaskCopies
{
    /// <summary>Reads each task of <paramref name="listed" /> that is not stored, or was stored a while ago.</summary>
    Task RefreshAsync(MyTasks listed);
}
