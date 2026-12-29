using System.ComponentModel;
using Hasana.Application.Inbox;
using Hasana.Domain.Agents;
using Hasana.Domain.Inbox;

namespace Hasana.Application.Agents.Tools;

/// <summary>The tools for the Inbox of the agent's person: reading it, and putting rows away and back. None marks anything seen, which is left to the person.</summary>
public interface IAgentInboxTools
{
    [AgentTool("list_inbox", "List the Inbox", Access = AgentAccess.ReadOnly)]
    [Description("The Inbox of the person you act for, one part at a time: a queue (AssignedToMe, TeamIntake, ReviewsForMe, WaitingOnOthers or Activity), the newest first, or what is Snoozed, the first to come back first, or Archived, the last archived first. 50 rows at a time, with a cursor for the next page; queues always says how many rows are New in each queue. " +
                 "A row is one item, or an Inbox group (isGroup) with its count and its items, the newest first. Name a row by its itemId and isGroup in snooze_inbox, archive_inbox and restore_inbox. " +
                 "isWaitingForAnswer means it still waits for the person's own verdict, decision, Wizard round answers or answer to an Access request; isSettled means what it asked is dealt with. wantedBy is the date it is wanted by, for a task in an Intake its Requested date. " +
                 "Reading marks nothing seen, and no tool does: what is New stays New until the person looks. " +
                 AgentToolText.OUTSIDE_REQUESTS)]
    Task<AgentInboxList> ListInboxAsync(
        [Description("The part to list.")] AgentInboxPart part,
        CancellationToken cancellationToken,
        [Description("The cursor the last page gave; none for the first page.")] string? cursor = null);

    [AgentTool("snooze_inbox", "Snooze Inbox rows")]
    [Description("Puts rows of the Inbox away for ThreeHours, OneDay or OneWeek; they then come back to their queue as New. It marks nothing seen. " + AgentToolText.INBOX_ROWS)]
    Task SnoozeInboxAsync(
        [Description("The rows, at most 100.")] IReadOnlyList<InboxRowPick> rows,
        [Description("For how long.")] SnoozePeriod period,
        CancellationToken cancellationToken);

    [AgentTool("archive_inbox", "Archive Inbox rows")]
    [Description("Archives rows of the Inbox, which leaves their tasks as they are; restore_inbox puts them back. It marks nothing seen. " +
                 "Refused as InboxItemWaitsForAnswer while one of them waits for the person's own verdict, decision, Wizard round answers or answer to an Access request (isWaitingForAnswer in list_inbox): snooze that one instead, or archive it once it is answered. " +
                 AgentToolText.INBOX_ROWS)]
    Task ArchiveInboxAsync([Description("The rows, at most 100.")] IReadOnlyList<InboxRowPick> rows, CancellationToken cancellationToken);

    [AgentTool("restore_inbox", "Restore Inbox rows")]
    [Description("Puts snoozed or archived rows of the Inbox back in their queues. It marks nothing seen. " + AgentToolText.INBOX_ROWS)]
    Task RestoreInboxAsync([Description("The rows, at most 100.")] IReadOnlyList<InboxRowPick> rows, CancellationToken cancellationToken);
}
