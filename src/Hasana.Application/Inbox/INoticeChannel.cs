using Hasana.Domain.Inbox;
using Hasana.Domain.People;

namespace Hasana.Application.Inbox;

/// <summary>A way notices reach people, such as the Inbox; every registered channel delivers the notices of a change, one for each person and task and every reminder.</summary>
public interface INoticeChannel
{
    /// <summary>
    ///     Delivers <paramref name="notice" /> to each of <paramref name="recipients" />, worded in their language; an in-app channel
    ///     only adds what it records, which is saved with the change that produced the notice.
    /// </summary>
    Task DeliverAsync(Notice notice, IReadOnlyList<Person> recipients, CancellationToken cancellationToken);
}
