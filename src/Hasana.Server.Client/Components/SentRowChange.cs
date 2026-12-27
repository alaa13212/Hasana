using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Components;

/// <summary>A change <paramref name="Row" /> of a task's row, which something else sends as <paramref name="Sending" />.</summary>
public sealed record SentRowChange(RowChange Row, Task Sending)
{
    /// <summary>The row before the change; null when it was not known.</summary>
    public TaskRow? Before { get; init; }
}
