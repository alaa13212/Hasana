using Hasana.Domain.People;

namespace Hasana.Application.Settings;

/// <summary>Who has no authenticator code while a workspace admin decides whether to require them.</summary>
/// <param name="HeldBackCount">How many active people are held back until they add a code once codes are required.</param>
/// <param name="IsOwnMissing">Whether the admin asking has a password account without a code, and so cannot require them yet.</param>
public sealed record MissingAuthenticatorCodes(int HeldBackCount, bool IsOwnMissing)
{
    /// <summary>What <paramref name="admin" /> sees when requiring codes holds back <paramref name="heldBackCount" /> people.</summary>
    public static MissingAuthenticatorCodes From(Person admin, int heldBackCount) => new(heldBackCount, admin.IsWithoutAuthenticatorCode);
}
