namespace Hasana.Server.Client.Browser;

/// <summary>The rows whose clicks are listened to, until it is disposed.</summary>
public interface IRowMarks : IAsyncDisposable
{
    /// <summary>Listens to the rows with <paramref name="rowIds" /> and shows those with <paramref name="selectedIds" />, and no other, as selected.</summary>
    Task MarkAsync(IReadOnlyList<string> rowIds, IReadOnlyList<string> selectedIds);
}
