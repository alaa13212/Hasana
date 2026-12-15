using Hasana.Application.Deletion;

namespace Hasana.Infrastructure.Deletion;

/// <summary>The deleted items that have a row of their own.</summary>
internal interface IDeletedList
{
    /// <summary>Every deleted task, project, attachment and comment that did not go with another deletion, newest first.</summary>
    Task<IReadOnlyList<DeletedItem>> ReadAsync(CancellationToken cancellationToken);
}
