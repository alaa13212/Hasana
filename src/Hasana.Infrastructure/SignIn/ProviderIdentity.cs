using System.Diagnostics.CodeAnalysis;
using Hasana.Domain.People;

namespace Hasana.Infrastructure.SignIn;

/// <summary>Who signed in at the provider, read from a checked ID token and the access token that came with it; email, name, the address of the picture, the access token and whether the email is verified are null when the provider did not say.</summary>
/// <param name="RefreshToken">The refresh token the provider granted the sign-in, or null when it granted none.</param>
/// <param name="Groups">The groups the token names; null when the token leaves the groups claim out.</param>
internal sealed record ProviderIdentity(string Subject, string? Email, bool? IsEmailVerified, string? Name, string? RefreshToken, IReadOnlyList<string>? Groups, DateTimeOffset IssuedAt, string? Picture, string? AccessToken)
{
    /// <summary>Whether the token gives an email the provider has verified.</summary>
    [MemberNotNullWhen(true, nameof(Email))]
    public bool HasVerifiedEmail => Email is not null && IsEmailVerified == true && EmailAddress.IsValid(Email);

    /// <summary>When the groups were read, for a token Hasana asked for at <paramref name="askedAt" />: then, or when the token was issued if that is earlier.</summary>
    public DateTimeOffset GroupsReadAt(DateTimeOffset askedAt) => IssuedAt < askedAt ? IssuedAt : askedAt;
}
