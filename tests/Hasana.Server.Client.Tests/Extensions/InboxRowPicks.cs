using System.Linq.Expressions;
using Hasana.Application.Inbox;

namespace Hasana.Server.Client.Tests.Extensions;

internal static class InboxRowPicks
{
    /// <summary>The rows sent with <paramref name="call" />, which puts them away or back.</summary>
    public static IReadOnlyList<InboxRowPick> PutAway(this FakeRemoteServer server, Expression<Func<IInboxService, Task>> call) =>
        server.Sent<IInboxService, InboxRowsForm>(call).SelectMany(form => form.Rows).ToList();
}
