namespace Hasana.Application.SignIn;

/// <summary>The authorization policy for calls that need only a session, not an added authenticator code.</summary>
public static class SessionPolicy
{
    public const string NAME = "Session";
}
