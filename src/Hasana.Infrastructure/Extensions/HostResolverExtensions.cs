using System.Net;
using System.Net.Sockets;
using Hasana.Infrastructure.Network;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Helpers for reaching only hosts on the public internet.</summary>
internal static class HostResolverExtensions
{
    /// <summary>How many redirects <see cref="GetPublicAsync" /> follows.</summary>
    public const int MAX_REDIRECTS = 5;

    /// <summary>Looks up the addresses of <paramref name="host" />; throws <see cref="AddressNotPublicException" /> unless every one is public.</summary>
    public static async Task<IPAddress[]> ResolvePublicAsync(this IHostResolver resolver, string host, CancellationToken cancellationToken)
    {
        IReadOnlyList<IPAddress> addresses = await resolver.ResolveAsync(host, cancellationToken);
        if (addresses.Count == 0 || !addresses.All(address => address.IsPublic()))
            throw new AddressNotPublicException($"The host {host} has no public address only.");

        return addresses.ToArray();
    }

    /// <summary>
    ///     The answer <paramref name="http" />, which follows no redirect itself, gets at <paramref name="address" /> or where that redirects to, its content still to be read;
    ///     throws <see cref="AddressNotPublicException" /> before asking at an address that is not https or not of a public host, and after <see cref="MAX_REDIRECTS" /> redirects.
    /// </summary>
    public static async Task<HttpResponseMessage> GetPublicAsync(this IHostResolver resolver, HttpClient http, Uri address, CancellationToken cancellationToken)
    {
        Uri asked = address;
        for (int redirects = 0; redirects <= MAX_REDIRECTS; redirects++)
        {
            await resolver.CheckPublicAsync(asked, cancellationToken);
            HttpResponseMessage response = await http.GetAsync(asked, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.StatusCode.IsRedirect() || response.Headers.Location is not { } next)
                return response;

            response.Dispose();
            asked = new Uri(asked, next);
        }

        throw new AddressNotPublicException($"The address on {address.Host} redirects too many times.");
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

    /// <summary>Throws <see cref="AddressNotPublicException" /> unless <paramref name="address" /> is an https address of a public host.</summary>
    private static async Task CheckPublicAsync(this IHostResolver resolver, Uri address, CancellationToken cancellationToken)
    {
        if (address.Scheme != Uri.UriSchemeHttps)
            throw new AddressNotPublicException($"The address on {address.Host} is not https.");

        await resolver.ResolvePublicAsync(address.DnsSafeHost, cancellationToken);
    }
}
