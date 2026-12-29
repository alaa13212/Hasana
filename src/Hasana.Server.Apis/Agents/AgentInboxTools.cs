using Hasana.Application.Agents;
using Hasana.Application.Agents.Tools;
using Hasana.Application.Inbox;
using Hasana.Domain.Inbox;

namespace Hasana.Server.Apis.Agents;

internal sealed class AgentInboxTools(IAgentInbox inbox) : IAgentInboxTools
{
    public Task<AgentInboxList> ListInboxAsync(AgentInboxPart part, CancellationToken cancellationToken, string? cursor) => inbox.ListAsync(part, cursor, cancellationToken);

    public Task SnoozeInboxAsync(IReadOnlyList<InboxRowPick> rows, SnoozePeriod period, CancellationToken cancellationToken) => inbox.SnoozeAsync(rows, period, cancellationToken);

    public Task ArchiveInboxAsync(IReadOnlyList<InboxRowPick> rows, CancellationToken cancellationToken) => inbox.ArchiveAsync(rows, cancellationToken);

    public Task RestoreInboxAsync(IReadOnlyList<InboxRowPick> rows, CancellationToken cancellationToken) => inbox.RestoreAsync(rows, cancellationToken);
}
