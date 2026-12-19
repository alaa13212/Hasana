using Hasana.Domain.Extensions;

namespace Hasana.Domain.Reviews;

/// <summary>A link that a deliverable carries, and the host a kind limits it to.</summary>
public static class DeliverableLink
{
    public const int MAX_LENGTH = 2000;

    private const string WEB_PREFIX = "www.";

    /// <summary>How a link stands against the host a kind limits it to.</summary>
    public static LinkCheck Check(string link, string host)
    {
        if (!link.IsWebAddress())
            return LinkCheck.NotAWebAddress;

        return host.Length == 0 || IsOn(new Uri(link.Trim()).Host, host) ? LinkCheck.Accepted : LinkCheck.OtherHost;
    }

    /// <summary>The host <paramref name="text" /> names, lower case without "www." or a path; empty when it names none.</summary>
    public static string HostOf(string text)
    {
        string trimmed = text.Trim();
        string host = Uri.TryCreate(trimmed.Contains("://", StringComparison.Ordinal) ? trimmed : $"https://{trimmed}", UriKind.Absolute, out Uri? address) ? address.Host : string.Empty;
        host = host.ToLowerInvariant();
        return host.StartsWith(WEB_PREFIX, StringComparison.Ordinal) ? host[WEB_PREFIX.Length..] : host;
    }

    private static bool IsOn(string linkHost, string host)
    {
        string lower = linkHost.ToLowerInvariant();
        return lower == host || lower.EndsWith($".{host}", StringComparison.Ordinal);
    }
}

/// <summary>Whether a link is a web address, and on the host a kind asks.</summary>
public enum LinkCheck
{
    Accepted,

    NotAWebAddress,

    OtherHost,
}
