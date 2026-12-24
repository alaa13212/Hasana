namespace Hasana.Server.Apis.Extensions;

/// <summary>Values of the protective headers Hasana answers with.</summary>
internal static class SecurityHeaderValues
{
    /// <summary>Keeps a browser from guessing another content type.</summary>
    public const string NO_SNIFF = "nosniff";

    /// <summary>What a picture that can hold scripts may do when a browser opens it as a page: draw itself, and nothing else.</summary>
    public const string SANDBOXED_PICTURE = "default-src 'none'; style-src 'unsafe-inline'; img-src data:; sandbox";
}
