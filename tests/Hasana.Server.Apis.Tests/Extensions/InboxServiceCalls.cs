using Hasana.Application.Inbox;
using Hasana.Domain.Inbox;

namespace Hasana.Server.Apis.Tests.Extensions;

/// <summary>Puts one row of an Inbox away or back.</summary>
internal static class InboxServiceCalls
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static Task ArchiveAsync(this IInboxService inbox, long itemId, bool isGroup = false) => inbox.ArchiveRowsAsync(new InboxRowsForm { Rows = [new InboxRowPick(itemId, isGroup)] }, Ct);

    public static Task RestoreAsync(this IInboxService inbox, long itemId, bool isGroup = false) => inbox.RestoreRowsAsync(new InboxRowsForm { Rows = [new InboxRowPick(itemId, isGroup)] }, Ct);

    public static Task SnoozeAsync(this IInboxService inbox, InboxRowPick row, SnoozePeriod period) => inbox.SnoozeRowsAsync(new SnoozeInboxRowsForm { Rows = [row], Period = period }, Ct);
}
