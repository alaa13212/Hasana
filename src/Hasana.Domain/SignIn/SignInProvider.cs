using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Hasana.Domain.People;

namespace Hasana.Domain.SignIn;

/// <summary>The organisation's one OpenID Connect sign-in provider and whether password sign-in is off; one row at most.</summary>
public sealed class SignInProvider
{
    /// <summary>The id of the one row.</summary>
    public const int ID = 1;

    /// <summary>The longest issuer address kept.</summary>
    public const int MAX_ISSUER_LENGTH = 2000;

    public const int MAX_CLIENT_ID_LENGTH = 500;

    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    public int Id { get; set; } = ID;

    /// <summary>The issuer address, as the provider's configuration states it.</summary>
    [StringLength(MAX_ISSUER_LENGTH)] public string Issuer { get; set; } = string.Empty;

    [StringLength(MAX_CLIENT_ID_LENGTH)] public string ClientId { get; set; } = string.Empty;

    /// <summary>The client secret, encrypted at rest.</summary>
    public string EncryptedClientSecret { get; set; } = string.Empty;

    /// <summary>The normalised email domains whose verified emails may sign in.</summary>
    public string[] AllowedDomains { get; set; } = [];

    /// <summary>Whether the provider's configuration says that it gives refresh tokens.</summary>
    public bool HasListedRefreshTokens { get; set; }

    public bool IsPasswordSignInOff { get; set; }

    public DateTimeOffset ConnectedAt { get; set; }

    /// <summary>Whether people may sign in with a password while <paramref name="provider" /> is the connected one, or none is.</summary>
    public static bool IsPasswordSignInOn(SignInProvider? provider) => provider is not { IsPasswordSignInOff: true };

    /// <summary>Whether a verified email on <paramref name="email" />'s domain may sign in through this provider.</summary>
    public bool AllowsEmail(string email) => AllowedDomains.Contains(EmailDomain.Of(email));

    /// <summary>Whether <paramref name="person" /> may sign in through this provider with the email it last gave for them, or with their own while it gave none.</summary>
    public bool Allows(Person person) => AllowsEmail(person.ProviderEmail ?? person.Email);
}
