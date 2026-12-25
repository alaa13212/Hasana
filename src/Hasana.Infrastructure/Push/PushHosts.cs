using Hasana.Infrastructure.Extensions;
using Microsoft.Extensions.Configuration;

namespace Hasana.Infrastructure.Push;

/// <summary>The hosts of the push services this install sends to: those of the common browsers and the ones the install adds.</summary>
internal sealed class PushHosts
{
    public const string HOSTS_KEY = "Hasana:Push:Hosts";

    private const string ANY_BELOW = "*.";

    /// <summary>The services of Chrome and most others, Firefox, Safari and Edge.</summary>
    private static readonly string[] KNOWN = ["fcm.googleapis.com", "*.push.services.mozilla.com", "*.push.apple.com", "*.notify.windows.com"];

    private readonly IReadOnlyList<string> _hosts;

    private PushHosts(IReadOnlyList<string> hosts) => _hosts = hosts;

    public static PushHosts Read(IConfiguration configuration)
    {
        string[] added = (configuration.FindSetting(HOSTS_KEY) ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (string host in added)
        {
            if (Uri.CheckHostName(NameOf(host)) == UriHostNameType.Unknown)
                throw new InvalidOperationException($"Set {HOSTS_KEY.ToEnvironmentName()} to host names such as push.example.com or *.push.example.com, separated by commas, not {host}.");
        }

        return new PushHosts([.. KNOWN, .. added]);
    }

    /// <summary>Whether <paramref name="address" /> is an https address on the default port of one of the hosts.</summary>
    public bool Allows(string address) =>
        Uri.TryCreate(address, UriKind.Absolute, out Uri? uri) && uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort && _hosts.Any(host => Matches(host, uri.IdnHost));

    private static bool Matches(string host, string named) =>
        host.StartsWith(ANY_BELOW, StringComparison.Ordinal) ? named.EndsWith($".{NameOf(host)}", StringComparison.OrdinalIgnoreCase) : string.Equals(host, named, StringComparison.OrdinalIgnoreCase);

    private static string NameOf(string host) => host.StartsWith(ANY_BELOW, StringComparison.Ordinal) ? host[ANY_BELOW.Length..] : host;
}
