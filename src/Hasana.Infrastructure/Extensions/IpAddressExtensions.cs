using System.Net;
using System.Net.Sockets;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Helpers for IP addresses.</summary>
internal static class IpAddressExtensions
{
    private static readonly IPNetwork[] SPECIAL_IPV4 = Networks(
        "0.0.0.0/8", "10.0.0.0/8", "100.64.0.0/10", "127.0.0.0/8", "169.254.0.0/16", "172.16.0.0/12", "192.0.0.0/24", "192.0.2.0/24",
        "192.88.99.0/24", "192.168.0.0/16", "198.18.0.0/15", "198.51.100.0/24", "203.0.113.0/24", "224.0.0.0/4", "240.0.0.0/4");

    private static readonly IPNetwork GLOBAL_IPV6 = IPNetwork.Parse("2000::/3");

    private static readonly IPNetwork[] SPECIAL_IPV6 = Networks("2001::/23", "2001:db8::/32", "2002::/16", "3fff::/20");

    /// <summary>Whether <paramref name="address" /> is one of a host on the public internet.</summary>
    public static bool IsPublic(this IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
            return address.MapToIPv4().IsPublic();

        return address.AddressFamily == AddressFamily.InterNetwork
            ? !SPECIAL_IPV4.Any(network => network.Contains(address))
            : GLOBAL_IPV6.Contains(address) && !SPECIAL_IPV6.Any(network => network.Contains(address));
    }

    private static IPNetwork[] Networks(params string[] networks) => networks.Select(network => IPNetwork.Parse(network)).ToArray();
}
