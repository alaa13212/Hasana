namespace Hasana.Infrastructure.Tasks;

/// <summary>Internal entry points into the shared Undo lifecycle for expiry jobs and Date change callers.</summary>
internal interface ITaskUndoCoordinator
{
    /// <summary>Undoes the caller's Date change (and any assignment sharing its token), refusing with the Date change refusal codes.</summary>
    Task UndoDateChangeAsync(Guid undoToken, CancellationToken cancellationToken);

    /// <summary>Sends any notices still held under <paramref name="undoToken" /> and forgets its undo records.</summary>
    Task ExpireAsync(Guid undoToken, CancellationToken cancellationToken);
}
