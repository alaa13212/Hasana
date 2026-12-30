namespace Hasana.Application.PasswordResets;

/// <summary>The link a password is reset at, and how long it works.</summary>
public static class PasswordResetLink
{
    /// <summary>The route of the password reset page, with the link's secret as <c>Token</c>.</summary>
    public const string ROUTE = "/reset-password/{Token}";

    public static readonly TimeSpan LIFETIME = TimeSpan.FromHours(1);

    /// <summary>How long after a link was emailed no other is emailed to the same person, unless it was used.</summary>
    public static readonly TimeSpan RESEND_WAIT = TimeSpan.FromMinutes(5);

    /// <summary>The link's path, relative to the install's address.</summary>
    public static string PathOf(string token) => $"reset-password/{Uri.EscapeDataString(token)}";
}
