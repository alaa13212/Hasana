namespace Hasana.Application.Invites;

/// <summary>The link an invite is accepted at, and how long it works.</summary>
public static class InviteLink
{
    /// <summary>The route of the invite page, with the link's secret as <c>Token</c>.</summary>
    public const string ROUTE = "/invite/{Token}";

    /// <summary>How long an invite works unused.</summary>
    public static readonly TimeSpan LIFETIME = TimeSpan.FromDays(7);

    /// <summary>The link's path, relative to the install's address.</summary>
    public static string PathOf(string token) => $"invite/{Uri.EscapeDataString(token)}";
}
