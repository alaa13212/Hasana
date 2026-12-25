using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using IPNetwork = System.Net.IPNetwork;

namespace Hasana.Server.Apis.Extensions;

/// <summary>The proxies in front of Hasana whose word on a visitor's address is taken.</summary>
public static class TrustedProxyExtensions
{
    /// <summary>The configuration key of the trusted proxies, set as <c>Hasana__TrustedProxies</c>.</summary>
    public const string KEY = "Hasana:TrustedProxies";

    /// <summary>The configuration key by which the framework trusts the forwarded headers of anyone, set as <c>ASPNETCORE_FORWARDEDHEADERS_ENABLED</c>.</summary>
    public const string TRUST_ANYONE_KEY = "ForwardedHeaders_Enabled";

    /// <summary>
    ///     Takes a visitor's address from the <c>X-Forwarded-For</c> header of requests that come from the addresses or ranges <paramref name="configuration" /> names; ignores the
    ///     header when it names none. Logs no address, and throws when <paramref name="configuration" /> has the framework trust the header from anyone.
    /// </summary>
    public static IApplicationBuilder UseTrustedProxies(this IApplicationBuilder app, IConfiguration configuration)
    {
        if (string.Equals(configuration[TRUST_ANYONE_KEY], bool.TrueString, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Remove ASPNETCORE_FORWARDEDHEADERS_ENABLED, which believes any visitor about their address, and name your proxies in Hasana__TrustedProxies.");

        IPNetwork[] proxies = (configuration[KEY] ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(Parse).ToArray();
        if (proxies.Length == 0)
            return app;

        ForwardedHeadersOptions options = new() { ForwardedHeaders = ForwardedHeaders.XForwardedFor, ForwardLimit = null };
        options.KnownProxies.Clear();
        options.KnownIPNetworks.Clear();
        foreach (IPNetwork proxy in proxies)
            options.KnownIPNetworks.Add(proxy);

        return app.UseMiddleware<ForwardedHeadersMiddleware>(NullLoggerFactory.Instance, Options.Create(options));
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
