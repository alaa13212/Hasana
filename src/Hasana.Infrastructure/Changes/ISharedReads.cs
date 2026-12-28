using System.Data.Common;
using Hasana.Application.Reading;

namespace Hasana.Infrastructure.Changes;

/// <summary>
///     The facts that the steps of one change or one read share, such as who the caller is, a team or a project, each read once for all of them. They are read again after every lock, every
///     write to people, teams or memberships and every beginning or end of a transaction; within <see cref="IReadSharing.ShareAsync" />, not after a
///     lock of only rows the change locked by their ids before.
/// </summary>
internal interface ISharedReads : IReadSharing
{
    /// <summary>What <paramref name="read" /> answers; within <see cref="IReadSharing.ShareAsync" />, what it answered the first time for the same type and <paramref name="key" />.</summary>
    Task<T> OnceAsync<T>(object key, Func<Task<T>> read);

    /// <summary>As <see cref="OnceAsync{T}" />, for a person's standing or the team tree, which the open change also shares outside <see cref="IReadSharing.ShareAsync" /> once it holds a lock.</summary>
    Task<T> RightsOnceAsync<T>(object key, Func<Task<T>> read);

    /// <summary>Runs <paramref name="hold" />, which locks until the open change ends; within <see cref="IReadSharing.ShareAsync" />, once in that change for the same <paramref name="key" />.</summary>
    Task HoldOnceAsync(object key, Func<Task> hold);

    /// <summary>
    ///     Has every fact read again when <paramref name="command" />, which is about to be sent, locks or changes what people may do. Within <see cref="IReadSharing.ShareAsync" />, a lock of only
    ///     rows the open change locked by their ids before does not count.
    /// </summary>
    void Note(DbCommand command);

    /// <summary>Has every fact read again.</summary>
    void Forget();
}
