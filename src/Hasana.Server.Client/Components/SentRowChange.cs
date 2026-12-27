namespace Hasana.Server.Client.Components;

/// <summary>A change <paramref name="Row" /> of a task's row, which something else sends as <paramref name="Sending" />.</summary>
public sealed record SentRowChange(RowChange Row, Task Sending);
