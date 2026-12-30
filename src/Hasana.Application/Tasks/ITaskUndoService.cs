using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Tasks;

/// <summary>Undoes a recent task change made by the caller, or closes its offer so its held notices go out.</summary>
[RemoteService]
public interface ITaskUndoService
{
    /// <summary>Undoes the caller's recent change named by <paramref name="undoToken" /> as if it never happened.</summary>
    /// <remarks>
    ///     Refuses with <see cref="Refusal.UndoExpired" />, <see cref="Refusal.UndoNotYours" />, <see cref="Refusal.UndoChangedSince" /> or
    ///     <see cref="Refusal.UndoDatesChangedSince" /> when something the change would put back has changed since, or <see cref="Refusal.TeamRetired" /> when it would give a retired team work.
    /// </remarks>
    Task UndoAsync(Guid undoToken, CancellationToken cancellationToken);

    /// <summary>
    ///     Undoes the caller's recent changes named by <paramref name="undoTokens" />, the last of them first and each as <see cref="UndoAsync" /> does, leaving as it is one that refuses;
    ///     answers how many those are. More than a Selection holds refuse with <see cref="Refusal.TooManySelected" />.
    /// </summary>
    Task<int> UndoEachAsync(IReadOnlyList<Guid> undoTokens, CancellationToken cancellationToken);

    /// <summary>Sends the notices the caller's change named by <paramref name="undoToken" /> still holds; does nothing when it holds none.</summary>
    Task CloseAsync(Guid undoToken, CancellationToken cancellationToken);

    /// <summary>Does as <see cref="CloseAsync" /> for each of <paramref name="undoTokens" />; more than a Selection holds refuse with <see cref="Refusal.TooManySelected" />.</summary>
    Task CloseEachAsync(IReadOnlyList<Guid> undoTokens, CancellationToken cancellationToken);
}
