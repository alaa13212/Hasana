using Hasana.Domain.Inbox;
using Hasana.Domain.People;

namespace Hasana.Infrastructure.Inbox;

/// <summary>The notices of the open change, which reach the Inboxes and the Notice channels together when it is saved for good.</summary>
internal interface IGatheredNotices
{
    /// <summary>Gathers <paramref name="notice" /> for each of <paramref name="recipients" />; it is dropped with the change when that is rolled back.</summary>
    void Add(Notice notice, IReadOnlyList<Person> recipients);

    /// <summary>
    ///     Makes the open change go back to the earlier one <paramref name="causeId" /> names, whose items in the Inbox then take what it tells the same people of the same tasks. A change
    ///     a Rule makes goes back to the one that set it off by itself.
    /// </summary>
    void GoBackTo(Guid? causeId);

    /// <summary>
    ///     Takes back what the change the open one goes back to tells, or still holds to tell, of the task with <paramref name="taskId" /> waiting to be assigned.
    ///     An item in the Inbox that told of it then tells what asks most of what is kept behind it, and goes when there is nothing.
    /// </summary>
    Task TakeBackArrivalAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>
    ///     Puts what the open change gathered in the Inboxes and hands it to every Notice channel, each person getting only the notice of a task that asks most of them, the first of two that ask as
    ///     much, that words of theirs in its description were replaced, and every reminder; the channels also get the others of the task, behind that one. A person whom the
    ///     change it goes back to told of the task keeps that one item, which changes and is new again when they are now asked more. Answers whether there was anything to save.
    /// </summary>
    Task<bool> DeliverAsync(CancellationToken cancellationToken);
}
