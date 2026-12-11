using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Browser;

/// <summary>A board of cards in columns that the browser lets people drag, by mouse or touch.</summary>
public interface IBrowserBoard
{
    /// <summary>
    ///     Lets the cards in the columns of <paramref name="board" /> be dragged between them until the returned handle is
    ///     disposed, passing each drop to <paramref name="onDropped" /> and leaving the cards where the page drew them.
    /// </summary>
    Task<IAsyncDisposable> EnableDraggingAsync(ElementReference board, Func<BoardDrop, Task> onDropped);
}
