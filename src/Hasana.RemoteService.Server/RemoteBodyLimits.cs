namespace Hasana.RemoteService.Server;

/// <summary>The most bytes the body of a remote call has.</summary>
public static class RemoteBodyLimits
{
    /// <summary>For a method anyone may call without signing in.</summary>
    public const int OPEN_TO_ANYONE = 64 * 1024;

    /// <summary>For every other method.</summary>
    public const int SIGNED_IN = 25 * 1024 * 1024;
}
