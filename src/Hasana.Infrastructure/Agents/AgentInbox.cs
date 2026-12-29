using Hasana.Application.Agents;
using Hasana.Application.Inbox;
using Hasana.Application.Selections;
using Hasana.Domain.Inbox;

namespace Hasana.Infrastructure.Agents;

internal sealed class AgentInbox(IInboxService inbox) : IAgentInbox
{
    public async Task<AgentInboxList> ListAsync(AgentInboxPart part, string? cursor, CancellationToken cancellationToken)
    {
        int offset = AgentCursor.Read(cursor);
        IReadOnlyList<AgentInboxRow> rows = AgentInboxRow.ListOf(await ReadAsync(part, cancellationToken));
        return new AgentInboxList(
            await inbox.GetQueuesAsync(cancellationToken),
            AgentPage<AgentInboxRow>.At(rows.Skip(offset).Take(AgentPage<AgentInboxRow>.SIZE).ToList(), new AgentSlice(offset, rows.Count)));
    }

    public Task SnoozeAsync(IReadOnlyList<InboxRowPick> rows, SnoozePeriod period, CancellationToken cancellationToken) =>
        inbox.SnoozeRowsAsync(new SnoozeInboxRowsForm { Rows = PicksOf(rows), Period = period }, cancellationToken);

    public Task ArchiveAsync(IReadOnlyList<InboxRowPick> rows, CancellationToken cancellationToken) =>
        inbox.ArchiveRowsAsync(new InboxRowsForm { Rows = PicksOf(rows) }, cancellationToken);

    public Task RestoreAsync(IReadOnlyList<InboxRowPick> rows, CancellationToken cancellationToken) =>
        inbox.RestoreRowsAsync(new InboxRowsForm { Rows = PicksOf(rows) }, cancellationToken);

    /// <summary>The rows a call names, refused when they are more than one call takes.</summary>
    private static List<InboxRowPick> PicksOf(IReadOnlyList<InboxRowPick> rows)
    {
        AgentList.RequireWithinLimits(new AgentList(nameof(rows), rows.Count) { Max = SelectionLimits.MAX_COUNT });
        return [.. rows];
    }

    private Task<IReadOnlyList<InboxItemView>> ReadAsync(AgentInboxPart part, CancellationToken cancellationToken) => part switch
    {
        AgentInboxPart.AssignedToMe => inbox.GetItemsAsync(InboxQueue.AssignedToMe, cancellationToken),
        AgentInboxPart.TeamIntake => inbox.GetItemsAsync(InboxQueue.TeamIntake, cancellationToken),
        AgentInboxPart.ReviewsForMe => inbox.GetItemsAsync(InboxQueue.ReviewsForMe, cancellationToken),
        AgentInboxPart.WaitingOnOthers => inbox.GetItemsAsync(InboxQueue.WaitingOnOthers, cancellationToken),
        AgentInboxPart.Activity => inbox.GetItemsAsync(InboxQueue.Activity, cancellationToken),
        AgentInboxPart.Snoozed => inbox.GetSnoozedAsync(cancellationToken),
        AgentInboxPart.Archived => inbox.GetArchivedAsync(cancellationToken),
        _ => throw new ArgumentOutOfRangeException(nameof(part), part, "No such part of the Inbox."),
    };
}
