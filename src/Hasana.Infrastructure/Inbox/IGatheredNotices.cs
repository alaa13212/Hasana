using Hasana.Domain.Inbox;
using Hasana.Domain.People;

namespace Hasana.Infrastructure.Inbox;

/// <summary>The notices of the open change, which reach the Inboxes and the Notice channels together when it is saved for good.</summary>
internal interface IGatheredNotices
{
    /// <summary>Gathers <paramref name="notice" /> for each of <paramref name="recipients" />; it is dropped with the change when that is rolled back.</summary>
    void Add(Notice notice, IReadOnlyList<Person> recipients);

    /// <summary>
    ///     Puts what the open change gathered in the Inboxes and hands it to every Notice channel, each person getting only the notice of a task that asks most of them, the first of two that ask as
    ///     much, and every reminder; the channels also get the others of the task, behind that one. Answers whether there was any.
    /// </summary>
    Task<bool> DeliverAsync(CancellationToken cancellationToken);
}
