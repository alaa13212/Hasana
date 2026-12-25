using Hasana.Domain.Inbox;
using Hasana.Domain.Names;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Appreciations;

/// <summary>Tells the assignee an Appreciation thanks of it, by one Inbox item for each task that never leaves Hasana: it is written here and handed to no Notice channel.</summary>
/// <remarks>What changes an item joins the open change of its task, which holds the task.</remarks>
internal interface IAppreciationNotices
{
    /// <summary>
    ///     Has the item tell of <paramref name="given" /> too, New again unless its giver made it New within a day before; tells nobody of one that thanks nobody or a deactivated
    ///     person.
    /// </summary>
    Task TellAsync(Appreciation given, CancellationToken cancellationToken);

    /// <summary>Has the item tell of <paramref name="takenBack" /> no more, otherwise as it was; it goes with the last one.</summary>
    Task WithdrawAsync(Appreciation takenBack, CancellationToken cancellationToken);

    /// <summary>Marks the item of <paramref name="thanked" /> seen, unless it is snoozed.</summary>
    Task MarkSeenAsync(ThankedPerson thanked, CancellationToken cancellationToken);

    /// <summary>Whether <see cref="MarkSeenAsync" /> would mark an item of <paramref name="thanked" /> seen.</summary>
    Task<bool> IsNewAsync(ThankedPerson thanked, CancellationToken cancellationToken);

    /// <summary>Who gave the Appreciations that those of <paramref name="items" /> about some tell of, by the id of the item.</summary>
    Task<IReadOnlyDictionary<long, NamesAndOthers>> ReadGiversAsync(IReadOnlyList<InboxItem> items, CancellationToken cancellationToken);
}
