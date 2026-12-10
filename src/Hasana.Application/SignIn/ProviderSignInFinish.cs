namespace Hasana.Application.SignIn;

/// <summary>What the sign-in provider sent the browser back with, read from the callback address's query.</summary>
public sealed record ProviderSignInFinish
{
    /// <summary>The authorization code, or null when the provider sent none.</summary>
    public string? Code { get; set; }

    /// <summary>The state Hasana sent the browser to the provider with.</summary>
    public string? State { get; set; }

    /// <summary>The provider's error code, such as access_denied, or null when it sent none.</summary>
    public string? Error { get; set; }
}
