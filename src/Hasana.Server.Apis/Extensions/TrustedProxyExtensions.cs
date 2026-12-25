using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using IPNetwork = System.Net.IPNetwork;

namespace Hasana.Server.Apis.Extensions;

/// <summary>The proxies in front of Hasana whose word on a visitor's address is taken.</summary>
public static class TrustedProxyExtensions
{
    /// <summary>The configuration key of the trusted proxies, set as <c>Hasana__TrustedProxies</c>.</summary>
    public const string KEY = "Hasana:TrustedProxies";

    /// <summary>
    ///     Takes a visitor's address from the <c>X-Forwarded-For</c> header of requests that come from the addresses or ranges <paramref name="configuration" /> names; ignores the
    ///     header when it names none.
    /// </summary>
    public static IApplicationBuilder UseTrustedProxies(this IApplicationBuilder app, IConfiguration configuration)
    {
        IPNetwork[] proxies = (configuration[KEY] ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(Parse).ToArray();
        if (proxies.Length == 0)
            return app;

        ForwardedHeadersOptions options = new() { ForwardedHeaders = ForwardedHeaders.XForwardedFor, ForwardLimit = null };
        options.KnownProxies.Clear();
        options.KnownIPNetworks.Clear();
        foreach (IPNetwork proxy in proxies)
            options.KnownIPNetworks.Add(proxy);

        return app.UseForwardedHeaders(options);
    }

    private static IPNetwork Parse(string proxy)
    {
        if (IPAddress.TryParse(proxy, out IPAddress? address))
            return new IPNetwork(address, address.GetAddressBytes().Length * 8);

        return IPNetwork.TryParse(proxy, out IPNetwork range)
            ? range
            : throw new InvalidOperationException($"Set Hasana__TrustedProxies to addresses or ranges such as 172.18.0.5 or 10.0.0.0/8, separated by commas, not {proxy}.");
    }
}
