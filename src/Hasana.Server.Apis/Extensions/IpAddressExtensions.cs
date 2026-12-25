using System.Net;
using System.Net.Sockets;

namespace Hasana.Server.Apis.Extensions;

/// <summary>Helpers for IP addresses.</summary>
internal static class IpAddressExtensions
{
    /// <summary>How many of the bytes of an IPv6 address name the connection; the others name a device behind it.</summary>
    private const int IPV6_CONNECTION_BYTES = 8;

    /// <summary>The one address that stands for every address of the internet connection <paramref name="address" /> belongs to.</summary>
    public static IPAddress OfConnection(this IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
            return address.MapToIPv4();

        if (address.AddressFamily == AddressFamily.InterNetwork)
            return address;

        byte[] bytes = address.GetAddressBytes();
        bytes.AsSpan(IPV6_CONNECTION_BYTES).Clear();
        return new IPAddress(bytes);
    }
}
