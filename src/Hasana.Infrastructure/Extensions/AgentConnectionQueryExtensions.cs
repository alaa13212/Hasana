using Hasana.Domain.Agents;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class AgentConnectionQueryExtensions
{
    /// <summary>Ends those of <paramref name="connections" /> that stand, as <see cref="AgentConnection.End" /> does.</summary>
    public static Task EndAsync(this IQueryable<AgentConnection> connections, DateTimeOffset now, CancellationToken cancellationToken) =>
        connections.Where(connection => connection.EndedAt == null).ExecuteUpdateAsync(setters => setters
            .SetProperty(connection => connection.EndedAt, now)
            .SetProperty(connection => connection.EncryptedProviderToken, (string?)null)
            .SetProperty(connection => connection.ProviderIssuer, (string?)null), cancellationToken);
}
