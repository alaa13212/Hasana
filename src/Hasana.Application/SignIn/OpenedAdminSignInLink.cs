namespace Hasana.Application.SignIn;

/// <summary>A one-time admin sign-in link a browser opened.</summary>
public sealed record OpenedAdminSignInLink
{
    /// <summary>The path an admin sign-in link starts with, before its token.</summary>
    public const string PATH = "sign-in/link/";

    /// <summary>The link's token, after <see cref="PATH" />.</summary>
    public string Token { get; set; } = string.Empty;
}
