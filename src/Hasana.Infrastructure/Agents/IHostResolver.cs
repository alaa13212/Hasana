using System.Net;

namespace Hasana.Infrastructure.Agents;

/// <summary>Finds the addresses of a host name.</summary>
internal interface IHostResolver
{
    Task<IReadOnlyList<IPAddress>> ResolveAsync(string host, CancellationToken cancellationToken);
}
