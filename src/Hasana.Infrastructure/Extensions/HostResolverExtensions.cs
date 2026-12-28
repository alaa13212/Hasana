using System.Net;
using System.Net.Sockets;
using Hasana.Infrastructure.Network;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Helpers for reaching only hosts on the public internet.</summary>
internal static class HostResolverExtensions
{
    /// <summary>Looks up the addresses of <paramref name="host" />; throws <see cref="HttpRequestException" /> unless every one is public.</summary>
    public static async Task<IPAddress[]> ResolvePublicAsync(this IHostResolver resolver, string host, CancellationToken cancellationToken)
    {
        IReadOnlyList<IPAddress> addresses = await resolver.ResolveAsync(host, cancellationToken);
        if (addresses.Count == 0 || !addresses.All(address => address.IsPublic()))
            throw new HttpRequestException($"The host {host} has no public address only.");

        return addresses.ToArray();
    }

    /// <summary>A handler that follows no redirect and connects only to public addresses, checked at the moment of connecting.</summary>
    public static SocketsHttpHandler CreatePublicHandler(this IHostResolver resolver) => new()
    {
        AllowAutoRedirect = false,
        UseProxy = false,
        UseCookies = false,
        ConnectCallback = async (context, cancellationToken) =>
        {
            IPAddress[] addresses = await resolver.ResolvePublicAsync(context.DnsEndPoint.Host, cancellationToken);
            Socket socket = new(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(addresses, context.DnsEndPoint.Port, cancellationToken);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        },
    };
}
