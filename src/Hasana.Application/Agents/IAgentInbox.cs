using Hasana.Application.Inbox;
using Hasana.Application.Refusals;
using Hasana.Domain.Inbox;

namespace Hasana.Application.Agents;

/// <summary>What an agent does in the Inbox of its person, marking nothing in it seen; on the server only.</summary>
/// <remarks>A call with more than 100 rows is refused with <see cref="AgentListTooLongException" />, before anything changes.</remarks>
public interface IAgentInbox
{
    /// <summary>The rows of a part of the Inbox as <see cref="IInboxService" /> orders their items, 50 at a time, an Inbox group in one row; refuses with <see cref="Refusal.InvalidAgentPage" />.</summary>
    Task<AgentInboxList> ListAsync(AgentInboxPart part, string? cursor, CancellationToken cancellationToken);

    /// <summary>Snoozes rows as <see cref="IInboxService.SnoozeRowsAsync" /> does.</summary>
    Task SnoozeAsync(IReadOnlyList<InboxRowPick> rows, SnoozePeriod period, CancellationToken cancellationToken);

    /// <summary>Archives rows as <see cref="IInboxService.ArchiveRowsAsync" /> does.</summary>
    Task ArchiveAsync(IReadOnlyList<InboxRowPick> rows, CancellationToken cancellationToken);

    /// <summary>Puts rows back as <see cref="IInboxService.RestoreRowsAsync" /> does.</summary>
    Task RestoreAsync(IReadOnlyList<InboxRowPick> rows, CancellationToken cancellationToken);
}
