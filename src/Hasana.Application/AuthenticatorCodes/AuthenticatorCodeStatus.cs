using Hasana.Domain.People;

namespace Hasana.Application.AuthenticatorCodes;

/// <param name="HasPasswordAccount">Whether the person has a password account, the only kind an authenticator code protects.</param>
/// <param name="ShouldAddCode">Whether the person is held back until they add one, because codes are required and password sign-in is on.</param>
/// <param name="IsPasswordAsked">Whether adding a code takes the current password, because the session was started with one.</param>
public sealed record AuthenticatorCodeStatus(bool HasPasswordAccount, bool HasCode, bool ShouldAddCode, bool IsPasswordAsked)
{
    /// <summary>Whether removing the code takes the code itself, which a workspace admin signed in with an admin sign-in link does without.</summary>
    public bool IsCodeAsked { get; init; } = true;

    /// <summary>The status of <paramref name="person" />, given what <paramref name="asked" /> says is asked of them.</summary>
    public static AuthenticatorCodeStatus From(Person person, AskedOfPerson asked) =>
        new(person.HasPasswordAccount, person.HasAuthenticatorCode, asked.ShouldAddCode, asked.IsPasswordAsked) { IsCodeAsked = asked.IsCodeAsked };
}

/// <summary>What a session asks of its person about their authenticator code: to add one, their password for it, and the code to remove it.</summary>
public readonly record struct AskedOfPerson(bool ShouldAddCode, bool IsPasswordAsked, bool IsCodeAsked);
