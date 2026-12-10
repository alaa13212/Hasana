using Hasana.Application.Refusals;

namespace Hasana.Infrastructure.Secrets;

/// <summary>Encrypts and decrypts organisation secrets kept at rest, such as a sign-in provider's client secret.</summary>
internal interface IOrganisationSecrets
{
    /// <summary>Encrypts <paramref name="secret" />; refuses with <see cref="Refusal.SecretKeyNotSet" /> when the install has no secret key.</summary>
    string Encrypt(string secret);

    /// <summary>The secret <see cref="Encrypt" /> sealed into <paramref name="encrypted" />.</summary>
    string Decrypt(string encrypted);
}
