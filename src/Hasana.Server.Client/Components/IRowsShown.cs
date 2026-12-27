using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Components;

/// <summary>Something kept that may show rows of tasks.</summary>
public interface IRowsShown
{
    /// <summary>Makes <paramref name="change" /> to the rows it shows, until sending it fails.</summary>
    void Follow(SentRowChange change);

    /// <summary>Whether it shows <paramref name="change" /> or did before that was undone.</summary>
    bool Holds(SentChange change);

    /// <summary>The row of the task with <paramref name="taskId" /> as it shows; null when it shows none.</summary>
    TaskRow? FindRow(long taskId);
}
